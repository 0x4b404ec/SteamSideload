using System.Text.RegularExpressions;

using SteamSideload.Core.Models;

namespace SteamSideload.Core.Services;

public interface ILibraryScanner
{
    /// <summary>列出库中已存在的 ACF 条目（AppID、名称、路径），用于生成前的冲突检测。</summary>
    IReadOnlyList<InstalledApp> Scan(string steamAppsPath);
}

/// <summary>
/// 扫描 <c>appmanifest_*.acf</c>。单个文件损坏不应让整个冲突检测失败，
/// 因此条目解析失败时跳过并告警，而不是抛异常。
/// </summary>
public sealed class LibraryScanner : ILibraryScanner
{
    private static readonly Regex FileNamePattern =
        new(@"appmanifest_(?<id>\d+)\.acf$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex NamePattern =
        new("\"name\"[ \t]+\"(?<name>[^\"]*)\"", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private readonly ILogSink _log;

    public LibraryScanner(ILogSink log) => _log = log;

    public IReadOnlyList<InstalledApp> Scan(string steamAppsPath)
    {
        var results = new List<InstalledApp>();

        if (string.IsNullOrWhiteSpace(steamAppsPath) || !Directory.Exists(steamAppsPath))
            return results;

        IEnumerable<string> files;
        try
        {
            files = Directory.GetFiles(steamAppsPath, "appmanifest_*.acf");
        }
        catch (Exception ex)
        {
            _log.Warn($"无法枚举库目录 {steamAppsPath}：{ex.Message}");
            return results;
        }

        foreach (var file in files)
        {
            var idMatch = FileNamePattern.Match(Path.GetFileName(file));
            if (!idMatch.Success)
                continue;

            var appId = idMatch.Groups["id"].Value;

            string content;
            try
            {
                content = File.ReadAllText(file);
            }
            catch (Exception ex)
            {
                _log.Warn($"跳过无法读取的清单 {file}：{ex.Message}");
                continue;
            }

            var nameMatch = NamePattern.Match(content);
            if (!nameMatch.Success || string.IsNullOrWhiteSpace(nameMatch.Groups["name"].Value))
            {
                // 名称字段读不出来通常意味着文件被截断或格式异常；猜测名称会掩盖问题，
                // 因此直接跳过，让用户看到告警而不是一个可疑条目。
                _log.Warn($"跳过缺少名称字段的清单 {file}");
                continue;
            }

            results.Add(new InstalledApp(appId, nameMatch.Groups["name"].Value, file));
        }

        return results;
    }
}
