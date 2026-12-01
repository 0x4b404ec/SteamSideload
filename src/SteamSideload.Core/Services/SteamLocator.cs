using System.Text.RegularExpressions;

using Microsoft.Win32;

using SteamSideload.Core.Models;

namespace SteamSideload.Core.Services;

public interface ISteamLocator
{
    SteamEnvironment Detect();
}

/// <summary>
/// 通过注册表与 <c>libraryfolders.vdf</c> 探测 Steam 安装目录与全部库。
/// 全程不抛异常：探测不到就返回空值，由界面提示用户手填。
/// </summary>
public sealed class SteamLocator : ISteamLocator
{
    private const string SteamRegistryKey = @"SOFTWARE\WOW6432Node\Valve\Steam";
    private const string SteamRegistryKey32 = @"SOFTWARE\Valve\Steam";

    private static readonly Regex PathPattern =
        new("\"path\"\\s+\"(?<path>[^\"]*)\"", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public SteamEnvironment Detect()
    {
        var installPath = DetectInstallPath();
        if (string.IsNullOrEmpty(installPath))
            return new SteamEnvironment(null, string.Empty, Array.Empty<LibraryInfo>());

        var libraries = new List<LibraryInfo>();
        AddLibrary(libraries, installPath);

        var vdfPath = Path.Combine(installPath, "steamapps", "libraryfolders.vdf");
        try
        {
            if (File.Exists(vdfPath))
            {
                foreach (var path in ParseLibraryFoldersVdf(File.ReadAllText(vdfPath)))
                    AddLibrary(libraries, path);
            }
        }
        catch
        {
            // 读取失败只影响候选库列表，安装目录仍然可用。
        }

        return new SteamEnvironment(installPath, Path.Combine(installPath, "steam.exe"), libraries);
    }

    /// <summary>
    /// 从 <c>libraryfolders.vdf</c> 文本中取出所有 <c>"path"</c> 值并还原 VDF 的
    /// 转义（<c>\\</c> → <c>\</c>）。非 VDF 文本返回空列表。
    /// </summary>
    public static IReadOnlyList<string> ParseLibraryFoldersVdf(string vdfText)
    {
        if (string.IsNullOrWhiteSpace(vdfText))
            return Array.Empty<string>();

        var results = new List<string>();
        foreach (Match match in PathPattern.Matches(vdfText))
        {
            var path = match.Groups["path"].Value.Replace("\\\\", "\\");
            if (!string.IsNullOrWhiteSpace(path) && !results.Contains(path, StringComparer.OrdinalIgnoreCase))
                results.Add(path);
        }

        return results;
    }

    /// <summary>库根目录必须存在且含 <c>steamapps</c> 子目录，否则写入 ACF 会落错位置。</summary>
    public static bool IsValidLibrary(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        try
        {
            return Directory.Exists(Path.Combine(path, "steamapps"));
        }
        catch
        {
            return false;
        }
    }

    private static string? DetectInstallPath()
    {
        var candidates = new (RegistryKey Hive, string SubKey, string Value)[]
        {
            (Registry.LocalMachine, SteamRegistryKey, "InstallPath"),
            (Registry.LocalMachine, SteamRegistryKey32, "InstallPath"),
            (Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath"),
        };

        foreach (var (hive, subKey, value) in candidates)
        {
            try
            {
                using var key = hive.OpenSubKey(subKey);
                if (key?.GetValue(value) is string path && Directory.Exists(path))
                    return path;
            }
            catch
            {
                // 注册表不可读（权限/损坏）时继续尝试下一个来源。
            }
        }

        return null;
    }

    private static void AddLibrary(List<LibraryInfo> libraries, string path)
    {
        if (!IsValidLibrary(path))
            return;

        if (libraries.Any(l => string.Equals(l.RootPath, path, StringComparison.OrdinalIgnoreCase)))
            return;

        libraries.Add(new LibraryInfo(path, Path.Combine(path, "steamapps")));
    }
}
