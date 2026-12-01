using System.Net.Http;

namespace SteamSideload.Core.Services;

public interface IGameIconCache
{
    /// <summary>已下载过的本地图标路径；没有返回 null（不会触发网络）。</summary>
    string? TryGetLocal(string appId, string iconHash);

    /// <summary>
    /// 确保图标存在于本地：已存在直接返回；否则从 Steam 社区素材 CDN 下载。
    /// 下载失败返回 null（调用方回退到默认图标），不抛异常。
    /// </summary>
    Task<string?> EnsureAsync(string appId, string iconHash, CancellationToken ct);
}

/// <summary>
/// 游戏图标缓存：<c>https://shared.fastly.steamstatic.com/community_assets/images/apps/{appid}/{clienticon}.jpg</c>
/// 存到 <c>&lt;程序目录&gt;\config\icons\{appId}-{hash前8位}.jpg</c>。
/// 文件名带哈希，Steam 换图标时会自动下载新文件，不会显示旧图。
/// </summary>
public sealed class GameIconCache : IGameIconCache
{
    private const string BaseUrl = "https://shared.fastly.steamstatic.com/community_assets/images/apps/";

    private readonly HttpClient _http;
    private readonly string _directory;
    private readonly ILogSink? _log;

    // 下载失败的 AppID+哈希组合不反复重试，避免每次切界面都打一次 404。
    private readonly HashSet<string> _failed = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();

    public GameIconCache(HttpClient http, string? baseDirectory = null, ILogSink? log = null)
    {
        _http = http;
        if (!_http.DefaultRequestHeaders.UserAgent.Any())
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("SteamSideload/1.0");

        _directory = Path.Combine(
            string.IsNullOrWhiteSpace(baseDirectory) ? Path.Combine(AppContext.BaseDirectory, "config") : baseDirectory,
            "icons");
        _log = log;
    }

    public string? TryGetLocal(string appId, string iconHash)
    {
        var path = BuildPath(appId, iconHash);
        return path != null && File.Exists(path) ? path : null;
    }

    public async Task<string?> EnsureAsync(string appId, string iconHash, CancellationToken ct)
    {
        var localPath = BuildPath(appId, iconHash);
        if (localPath == null)
            return null;

        if (File.Exists(localPath))
            return localPath;

        lock (_gate)
        {
            if (_failed.Contains(localPath))
                return null;
        }

        try
        {
            using var response = await _http.GetAsync($"{BaseUrl}{appId}/{iconHash}.jpg", ct);
            if (!response.IsSuccessStatusCode)
            {
                // 常见于该 AppID 没有公开的社区素材；记一次日志便于排查，之后不再重试。
                _log?.Warn($"游戏图标不可用（{appId}）：HTTP {(int)response.StatusCode}");
                MarkFailed(localPath);
                return null;
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(ct);
            if (bytes.Length == 0)
            {
                MarkFailed(localPath);
                return null;
            }

            Directory.CreateDirectory(_directory);

            // 临时文件 + 替换：避免半截图片被后续读取。
            var tempPath = localPath + ".tmp";
            await File.WriteAllBytesAsync(tempPath, bytes, ct);
            File.Move(tempPath, localPath, overwrite: true);

            return localPath;
        }
        catch (Exception ex)
        {
            MarkFailed(localPath);
            TryDelete(localPath + ".tmp");
            _log?.Warn($"游戏图标下载失败（{appId}）：{ex.Message}");
            return null;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // 清理失败不影响主流程。
        }
    }

    private void MarkFailed(string localPath)
    {
        lock (_gate)
        {
            _failed.Add(localPath);
        }
    }

    private string? BuildPath(string appId, string iconHash)
    {
        var app = (appId ?? "").Trim();
        var hash = (iconHash ?? "").Trim();
        if (app.Length == 0 || hash.Length < 8)
            return null;

        return Path.Combine(_directory, $"{app}-{hash[..8]}.jpg");
    }
}
