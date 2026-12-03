using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace XIVLauncher.Core;

public static class PinkPluginSetup
{
    public const string StatusFile = "pink-plugins-status.json";
    private const int SupportedAPI = 15;
    private const string PreviewGameVersion = "2026.11.25.0000.0000";
    private const string MapPlugin = "PinkDutyMap";
    private static readonly string[] Imported = ["WrathCombo", "Questionable", "vnavmesh", "Lifestream", "TextAdvance"];
    private static readonly (string Label, string[] Required)[] Features =
    [
        ("自动输出", ["WrathCombo"]),
        ("自动任务", ["Questionable", "vnavmesh", "Lifestream", "TextAdvance"]),
        ("副本地图绘制", [MapPlugin]),
    ];

    public static StatusSnapshot ReadStatus(AppPaths paths, DirectoryInfo? gamePath)
    {
        var version = ReadGameVersion(gamePath);
        var report = ReadReport(paths, version);
        var rows = new List<FeatureStatus>(Features.Length);
        foreach (var (label, required) in Features)
        {
            var missing = required.Where(name => !File.Exists(InstalledAssembly(paths, name))).ToArray();
            var status = version.Length > 0 && version != PreviewGameVersion
                ? "检测到其他游戏版本 · 待复测"
                : report != null && required.All(report.Loaded.Contains)
                    ? "游戏内已加载 · 功能待实测"
                    : missing.Length != 0
                        ? $"待安装 · {string.Join("、", missing)}"
                        : "已安装 · 等待游戏内连接";
            rows.Add(new(label, status));
        }
        return new(version, rows);
    }

    public static bool IsPreviewGameVersion(DirectoryInfo gamePath) =>
        ReadGameVersion(gamePath) == PreviewGameVersion;

    public static string Install(AppPaths paths)
    {
        var gameProcesses = Process.GetProcessesByName("ffxiv_dx11");
        foreach (var process in gameProcesses) process.Dispose();
        if (gameProcesses.Length != 0) return "请退出游戏后再安装首日组件。";

        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var existingLauncher = Path.Combine(roaming, "XIVLauncherCN");
        if (string.Equals(Path.GetFullPath(paths.RoamingPath).TrimEnd(Path.DirectorySeparatorChar),
                existingLauncher, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("XIVLauncherCN (Pink）需要独立配置目录。");

        var packagedMap = Path.Combine(paths.BaseDirectory, "PinkPlugins", MapPlugin);
        if (!File.Exists(Path.Combine(packagedMap, MapPlugin + ".dll")))
            throw new InvalidOperationException("安装包缺少副本地图组件。");

        var sources = new Dictionary<string, string> { [MapPlugin] = packagedMap };
        var oldPlugins = Path.Combine(existingLauncher, "installedPlugins");
        foreach (var name in Imported)
        {
            if (FindCompatibleInstall(Path.Combine(oldPlugins, name), name) is { } source)
                sources[name] = source;
        }

        Directory.CreateDirectory(paths.RoamingPath);
        var configFile = Path.Combine(paths.RoamingPath, "dalamudConfig.json");
        var original = File.Exists(configFile) ? File.ReadAllText(configFile) : null;
        var config = original == null ? new JsonObject() : JsonNode.Parse(original)?.AsObject()
            ?? throw new InvalidOperationException("无法读取XIVLauncherCN (Pink）的 Dalamud 设置。");
        var settings = config["DevPluginSettings"] as JsonObject ?? new JsonObject();
        if (config["DevPluginSettings"] == null) config["DevPluginSettings"] = settings;

        var locations = config["DevPluginLoadLocations"] switch
        {
            JsonArray array => array,
            JsonObject wrapper when wrapper["$values"] is JsonArray array => array,
            null => new JsonArray(),
            _ => throw new InvalidOperationException("XIVLauncherCN (Pink）的插件目录格式无法识别。"),
        };
        if (config["DevPluginLoadLocations"] == null) config["DevPluginLoadLocations"] = locations;

        foreach (var (name, source) in sources)
        {
            var dll = InstalledAssembly(paths, name);
            CopyPackage(source, Path.GetDirectoryName(dll)!);
            if (!locations.OfType<JsonObject>().Any(item =>
                    string.Equals((string?)item["Path"], dll, StringComparison.OrdinalIgnoreCase)))
                locations.Add(new JsonObject { ["Path"] = dll, ["IsEnabled"] = true });
            if (settings[dll] is not JsonObject)
                settings[dll] = new JsonObject
                {
                    ["StartOnBoot"] = true,
                    ["NotifyForErrors"] = true,
                    ["AutomaticReloading"] = false,
                    ["WorkingPluginId"] = Guid.NewGuid().ToString(),
                };
        }

        var temporary = configFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(temporary, config.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        if (original != null)
        {
            if (File.ReadAllText(configFile) != original)
                throw new IOException("检测到设置被其他程序修改，请退出游戏后重试。");
            File.Replace(temporary, configFile, configFile + "." + Guid.NewGuid().ToString("N") + ".bak");
        }
        else
        {
            File.Move(temporary, configFile);
        }

        var unavailable = Imported.Where(name => !sources.ContainsKey(name) && !File.Exists(InstalledAssembly(paths, name))).ToArray();
        return unavailable.Length == 0
            ? "首日组件已装到XIVLauncherCN (Pink）。进游戏可输入 /pinkmap 打开地图。"
            : $"地图组件已安装。未找到可导入的版本：{string.Join("、", unavailable)}。";
    }

    private static string InstalledAssembly(AppPaths paths, string name) =>
        Path.Combine(paths.RoamingPath, "PinkPlugins", name, name + ".dll");

    private static string? FindCompatibleInstall(string root, string name)
    {
        if (!Directory.Exists(root)) return null;
        var matches = new List<(Version Version, string Folder)>();
        foreach (var directory in Directory.EnumerateDirectories(root))
        {
            try
            {
                var manifestFile = Path.Combine(directory, name + ".json");
                if (!File.Exists(manifestFile) || !File.Exists(Path.Combine(directory, name + ".dll"))) continue;
                var manifest = JsonNode.Parse(File.ReadAllText(manifestFile));
                if ((string?)manifest?["InternalName"] == name && (int?)manifest?["DalamudApiLevel"] == SupportedAPI
                    && Version.TryParse((string?)manifest?["AssemblyVersion"], out var version))
                    matches.Add((version, directory));
            }
            catch (JsonException)
            {
                // A partial install must not prevent using an intact version.
            }
        }
        return matches.OrderByDescending(item => item.Version).Select(item => item.Folder).FirstOrDefault();
    }

    private static void CopyPackage(string source, string target)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
        };
        foreach (var file in Directory.EnumerateFiles(source, "*", options))
        {
            var destination = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, overwrite: true);
        }
    }

    private static string ReadGameVersion(DirectoryInfo? gamePath)
    {
        if (gamePath == null) return string.Empty;
        try
        {
            return File.ReadAllText(Path.Combine(gamePath.FullName, "game", "ffxivgame.ver")).Trim();
        }
        catch (IOException) { return string.Empty; }
        catch (UnauthorizedAccessException) { return string.Empty; }
    }

    private static RuntimeReport? ReadReport(AppPaths paths, string version)
    {
        try
        {
            var file = Path.Combine(paths.RoamingPath, StatusFile);
            if (version.Length == 0 || !File.Exists(file) || new FileInfo(file).Length > 32_768) return null;
            var report = JsonSerializer.Deserialize<RuntimeReport>(File.ReadAllText(file));
            return report?.Loaded != null && report.GameVersion == version
                && (DateTimeOffset.UtcNow - report.ObservedAt).TotalSeconds is >= 0 and < 12
                    ? report : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public sealed record FeatureStatus(string Name, string Status);
    public sealed record StatusSnapshot(string GameVersion, IReadOnlyList<FeatureStatus> Features);
    private sealed record RuntimeReport(string GameVersion, DateTimeOffset ObservedAt, string[] Loaded);
}
