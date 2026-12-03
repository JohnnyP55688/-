using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Command;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;

namespace PinkDutyMap;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] private static IDalamudPluginInterface Interface { get; set; } = null!;
    [PluginService] private static IClientState Client { get; set; } = null!;
    [PluginService] private static IObjectTable Objects { get; set; } = null!;
    [PluginService] private static IDataManager Sheets { get; set; } = null!;
    [PluginService] private static ITextureProvider Textures { get; set; } = null!;
    [PluginService] private static ICommandManager Commands { get; set; } = null!;
    [PluginService] private static IFramework Framework { get; set; } = null!;
    [PluginService] private static IDutyState Duty { get; set; } = null!;
    [PluginService] private static IPluginLog Log { get; set; } = null!;

    private readonly WindowSystem windows = new("PinkDutyMap");
    private readonly DutyMapWindow window;
    private readonly string statusPath;
    private readonly string gameVersion;
    private long nextReport;

    public Plugin()
    {
        var configRoot = Directory.GetParent(Interface.GetPluginConfigDirectory())?.Parent?.FullName
            ?? throw new InvalidOperationException("无法确定插件配置目录。");
        statusPath = Path.Combine(configRoot, "pink-plugins-status.json");
        var executable = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName;
        var versionFile = Path.Combine(Path.GetDirectoryName(executable) ?? string.Empty, "ffxivgame.ver");
        gameVersion = File.Exists(versionFile) ? File.ReadAllText(versionFile).Trim() : string.Empty;

        window = new DutyMapWindow();
        windows.AddWindow(window);
        Interface.UiBuilder.Draw += windows.Draw;
        Interface.UiBuilder.OpenMainUi += window.Toggle;
        Commands.AddHandler("/pinkmap", new CommandInfo((_, _) => window.Toggle()) { HelpMessage = "打开XIVLauncherCN (Pink）副本地图" });
        Framework.Update += OnUpdate;
    }

    private void OnUpdate(IFramework _)
    {
        window.ObserveRoute();
        if (Environment.TickCount64 < nextReport) return;
        nextReport = Environment.TickCount64 + 3000;
        try
        {
            var names = Interface.InstalledPlugins.Where(item => item.IsLoaded)
                .Select(item => item.InternalName).Distinct(StringComparer.Ordinal).ToArray();
            var temporary = statusPath + "." + Environment.ProcessId + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(new
            {
                GameVersion = gameVersion, ObservedAt = DateTimeOffset.UtcNow, Loaded = names,
            }));
            File.Move(temporary, statusPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Debug(ex, "Unable to refresh the Pink launcher status file.");
        }
    }

    public void Dispose()
    {
        Framework.Update -= OnUpdate;
        Interface.UiBuilder.Draw -= windows.Draw;
        Interface.UiBuilder.OpenMainUi -= window.Toggle;
        Commands.RemoveHandler("/pinkmap");
        windows.RemoveAllWindows();
    }

    private sealed class DutyMapWindow() : Window("XIVLauncherCN (Pink）副本地图###PinkDutyMap")
    {
        private const int MaxPoints = 4096;
        private readonly List<Vector3> trail = [];
        private Vector3[] dutyRoute = [];
        private bool recording;
        private bool showDutyRoute = true;
        private uint mapId;
        private uint territory;
        private uint dutyId;
        private Map? currentMap;
        private ISharedImmediateTexture? texture;
        private readonly ICallGateSubscriber<string?> quest = Interface.GetIpcSubscriber<string?>("Questionable.GetCurrentQuestId");

        public override void PreDraw()
        {
            SizeConstraints = new WindowSizeConstraints
            {
                MinimumSize = new Vector2(380, 360), MaximumSize = new Vector2(950, 1020),
            };
        }

        public void ObserveRoute()
        {
            if (!IsOpen && !recording) return;
            RefreshFloor();
            if (!recording || currentMap == null || Objects.LocalPlayer is not { } player || trail.Count >= MaxPoints) return;
            if (trail.Count == 0 || Vector3.DistanceSquared(trail[^1], player.Position) >= 4)
                trail.Add(player.Position);
        }

        public override void Draw()
        {
            RefreshFloor();
            if (ImGui.Button("打开 Wrath Combo")) Commands.ProcessCommand("/wrath");
            ImGui.SameLine();
            if (ImGui.Button("打开任务助手")) Commands.ProcessCommand("/qst");
            if (quest.HasFunction)
            {
                try
                {
                    if (quest.InvokeFunc() is { Length: > 0 } id) ImGui.TextUnformatted("当前任务 ID · " + id);
                }
                catch { }
            }
            if (currentMap is not { } map || texture == null)
            {
                ImGui.TextWrapped("进入副本后显示当前楼层的地图和位置。");
                return;
            }
            if (ImGui.Button(recording ? "停止记录" : "开始记录"))
            {
                recording = !recording;
                if (recording) trail.Clear();
            }
            if (dutyRoute.Length > 1)
            {
                ImGui.SameLine();
                ImGui.Checkbox("显示本机 AutoDuty 路线", ref showDutyRoute);
            }
            if (!texture.TryGetWrap(out var image, out _) || image == null)
            {
                ImGui.TextWrapped("正在读取游戏地图纹理。");
                return;
            }
            var avail = ImGui.GetContentRegionAvail();
            var size = Math.Max(72, Math.Min(avail.X, avail.Y));
            var min = ImGui.GetCursorScreenPos();
            var max = min + new Vector2(size);
            var draw = ImGui.GetWindowDrawList();
            draw.AddImage(image.Handle, min, max, Vector2.Zero, Vector2.One);
            draw.PushClipRect(min, max, true);
            if (showDutyRoute) DrawLine(draw, dutyRoute, map, min, size, 0xff73d8ff);
            DrawLine(draw, trail, map, min, size, 0xffd38dff);
            if (Objects.LocalPlayer is { } player)
            {
                var point = OnMap(player.Position, map, min, size);
                draw.AddCircleFilled(point, 5.5f, 0xffffffff);
                draw.AddCircle(point, 7, 0xff792caa, 24, 2);
            }
            draw.PopClipRect();
            ImGui.Dummy(new Vector2(size));
        }

        private void RefreshFloor()
        {
            var nextTerritory = Client.TerritoryType;
            var nextMap = Client.MapId;
            var nextDuty = Duty.ContentFinderCondition.RowId;
            if (territory == nextTerritory && mapId == nextMap && dutyId == nextDuty) return;
            dutyId = nextDuty;
            territory = nextTerritory;
            mapId = nextMap;
            recording = false;
            trail.Clear();
            dutyRoute = [];
            texture = null;
            currentMap = null;
            if (nextMap == 0 || nextDuty == 0 ||
                Sheets.GetExcelSheet<Map>().GetRowOrDefault(nextMap) is not { } map) return;
            var id = map.Id.ExtractText();
            if (string.IsNullOrWhiteSpace(id)) return;
            currentMap = map;
            texture = Textures.GetFromGame($"ui/map/{id}/{id.Replace("/", string.Empty)}_m.tex");
            if (Sheets.GetExcelSheet<TerritoryType>().GetRowOrDefault(territory)?.Map.RowId == mapId)
                dutyRoute = ReadDutyRoute(territory);
        }

        private static Vector2 OnMap(Vector3 position, Map map, Vector2 min, float size) =>
            min + (new Vector2(position.X + map.OffsetX, position.Z + map.OffsetY) * (map.SizeFactor / 100f)
                + new Vector2(1024)) * (size / 2048f);

        private static void DrawLine(ImDrawListPtr draw, IReadOnlyList<Vector3> points, Map map, Vector2 min, float size, uint color)
        {
            for (var index = 1; index < points.Count; index++)
                draw.AddLine(OnMap(points[index - 1], map, min, size), OnMap(points[index], map, min, size), color, 2);
        }

        private static Vector3[] ReadDutyRoute(uint territory)
        {
            var data = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var paths = Path.Combine(data, "XIVLauncherCN", "pluginConfigs", "AutoDuty", "paths");
            try
            {
                if (!Directory.Exists(paths)) return [];
                var file = Directory.EnumerateFiles(paths, $"({territory})*.json").OrderBy(Path.GetFileName, StringComparer.Ordinal).FirstOrDefault();
                if (file == null || new FileInfo(file).Length > 4_000_000) return [];
                using var document = JsonDocument.Parse(File.ReadAllText(file));
                var points = new List<Vector3>();
                foreach (var step in document.RootElement.GetProperty("Actions").EnumerateArray())
                {
                    if (step.TryGetProperty("Tag", out var tag) && tag.GetString() is "Comment" or "Unsynced") continue;
                    if (!step.TryGetProperty("Position", out var position)) continue;
                    var point = new Vector3(position.GetProperty("X").GetSingle(), position.GetProperty("Y").GetSingle(), position.GetProperty("Z").GetSingle());
                    if (point != Vector3.Zero && (points.Count == 0 || point != points[^1])) points.Add(point);
                    if (points.Count == MaxPoints) break;
                }
                return points.ToArray();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException)
            {
                return [];
            }
        }
    }
}
