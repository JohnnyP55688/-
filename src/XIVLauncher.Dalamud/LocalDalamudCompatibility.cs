using System.Security.Cryptography;
using System.Text.Json;
using Serilog;

namespace XIVLauncher.Dalamud;

internal static class LocalDalamudCompatibility
{
    internal const string Version = "15.0.4.2";
    internal const string RuntimeVersion = "10.0.1";
    internal const string ManifestHash = "61582F29A360490E8FAEFAC6B8B3FA47";
    private const string CacheName = "otter-15.0.4.2-61582F29-assets121";
    private const string ManifestName = "hashes.json";

    internal static (DirectoryInfo Core, DirectoryInfo Assets)? TryPrepare(DirectoryInfo addonDirectory)
    {
        var cache = new DirectoryInfo(Path.Combine(addonDirectory.FullName, CacheName));
        var ready = GetPaths(cache);
        if (IsReady(ready.Core, ready.Assets)) return ready;

        var legacy = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncherCN");
        var installedCore = new DirectoryInfo(Path.Combine(legacy, "addon", "Hooks", Version));
        var installedAssets = new DirectoryInfo(Path.Combine(legacy, "dalamudAssets", "121"));
        if (!IsReady(installedCore, installedAssets)) return null;

        var staging = new DirectoryInfo(cache.FullName + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            var (core, assets) = GetPaths(staging);
            CopyRelease(installedCore, core);
            foreach (var file in installedAssets.EnumerateFiles("*", new EnumerationOptions
                     { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
            {
                CopyFile(file.FullName, assets.FullName, Path.GetRelativePath(installedAssets.FullName, file.FullName));
            }

            if (!IsReady(core, assets))
                throw new InvalidDataException("本机 Dalamud 核心或资源在复制过程中发生变化。");

            if (Directory.Exists(cache.FullName))
            {
                if (IsReady(ready.Core, ready.Assets)) return ready;
                Directory.Move(cache.FullName, cache.FullName + "." + Guid.NewGuid().ToString("N") + ".backup");
            }

            try
            {
                Directory.Move(staging.FullName, cache.FullName);
            }
            catch (IOException) when (IsReady(ready.Core, ready.Assets))
            {
                // Another launcher finished preparing the same verified build.
            }

            return ready;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning(ex, "[DUPDATE] 无法准备本机兼容核心，将使用常规发行源。");
            return null;
        }
        finally
        {
            try
            {
                if (Directory.Exists(staging.FullName)) staging.Delete(recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warning(ex, "[DUPDATE] 无法清理本机兼容核心的临时目录。");
            }
        }
    }

    private static bool IsReady(DirectoryInfo core, DirectoryInfo assets)
    {
        if (!File.Exists(Path.Combine(assets.FullName, "UIRes", "NotoSansCJKsc-Medium.otf"))) return false;
        return DalamudUpdater.CheckDalamudIntegrity(core, ManifestHash);
    }

    private static (DirectoryInfo Core, DirectoryInfo Assets) GetPaths(DirectoryInfo root) =>
        (new DirectoryInfo(Path.Combine(root.FullName, "core")), new DirectoryInfo(Path.Combine(root.FullName, "assets")));

    private static void CopyRelease(DirectoryInfo source, DirectoryInfo destination)
    {
        var manifestPath = Path.Combine(source.FullName, ManifestName);
        var manifest = File.ReadAllBytes(manifestPath);
        if (Convert.ToHexString(MD5.HashData(manifest)) != ManifestHash)
            throw new InvalidDataException("本机兼容核心清单已发生变化。");

        using var manifestReader = new StreamReader(new MemoryStream(manifest, writable: false));
        var hashes = JsonSerializer.Deserialize<Dictionary<string, string>>(manifestReader.ReadToEnd())
            ?? throw new InvalidDataException("本机兼容核心清单为空。");
        foreach (var file in hashes.Keys)
            CopyFile(Path.Combine(source.FullName, file), destination.FullName, file);
        File.WriteAllBytes(Path.Combine(destination.FullName, ManifestName), manifest);
    }

    private static void CopyFile(string source, string folder, string relative)
    {
        var target = Path.Combine(folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(source, target);
    }
}
