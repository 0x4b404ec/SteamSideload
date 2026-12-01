using System.Net.Http;

namespace SteamSideload.Core.Services;

public interface IGameIconCache
{
    /// <summary>已下载过的图标路径；没有返回 null（不触发网络）。</summary>
    string? TryGetLocal(string appId, string iconHash);

    /// <summary>确保图标在本地；失败返回 null，不抛异常。</summary>
    Task<string?> EnsureAsync(string appId, string iconHash, CancellationToken ct);

    /// <summary>
    /// 确保商店头图在本地。<paramref name="relativePath"/> 是 SteamDB 返回的
    /// <c>header_image[语言]</c>（形如 <c>{hash}/header_schinese.jpg</c>）；失败返回 null。
    /// </summary>
    Task<string?> EnsureHeaderAsync(string appId, string relativePath, CancellationToken ct);
}

/// <summary>
/// 游戏图片缓存（图标 + 商店头图），全部落在 <c>&lt;程序目录&gt;\config</c> 下：
/// <list type="bullet">
/// <item>图标：<c>icons\{appId}-{hash前8位}.jpg</c>，来自
/// <c>https://shared.fastly.steamstatic.com/community_assets/images/apps/{appid}/{clienticon}.jpg</c></item>
/// <item>头图：<c>images\{appId}-{hash前8位}{扩展名}</c>，来自
/// <c>https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/{appid}/{header_image[lang]}</c></item>
/// </list>
/// 文件名带哈希，Steam 换图会自动下载新文件；同一 URL 失败后不再重试。
/// </summary>
public sealed class GameIconCache : IGameIconCache
{
    private const string IconBaseUrl = "https://shared.fastly.steamstatic.com/community_assets/images/apps/";
    private const string HeaderBaseUrl = "https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/";

    private readonly HttpClient _http;
    private readonly string _rootDirectory;
    private readonly ILogSink? _log;

    // 下载失败的路径不反复重试，避免每次切界面都打一次 404。
    private readonly HashSet<string> _failed = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();

    public GameIconCache(HttpClient http, string? baseDirectory = null, ILogSink? log = null)
    {
        _http = http;
        if (!_http.DefaultRequestHeaders.UserAgent.Any())
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("SteamSideload/1.0");

        _rootDirectory = string.IsNullOrWhiteSpace(baseDirectory)
            ? Path.Combine(AppContext.BaseDirectory, "config")
            : baseDirectory;
        _log = log;
    }

    public string? TryGetLocal(string appId, string iconHash)
    {
        var path = BuildIconPath(appId, iconHash);
        return path != null && File.Exists(path) ? path : null;
    }

    public Task<string?> EnsureAsync(string appId, string iconHash, CancellationToken ct)
    {
        var hash = (iconHash ?? "").Trim();
        if (hash.Length < 8)
            return Task.FromResult<string?>(null);

        return EnsureAsync(
            $"{IconBaseUrl}{appId.Trim()}/{hash}.jpg",
            BuildIconPath(appId, hash)!,
            appId,
            ct);
    }

    public Task<string?> EnsureHeaderAsync(string appId, string relativePath, CancellationToken ct)
    {
        var relative = (relativePath ?? "").Trim().TrimStart('/');
        if (relative.Length == 0 || relative.Contains("..", StringComparison.Ordinal))
            return Task.FromResult<string?>(null);

        var localPath = BuildHeaderPath(appId, relative);
        if (localPath == null)
            return Task.FromResult<string?>(null);

        return EnsureAsync($"{HeaderBaseUrl}{appId.Trim()}/{relative}", localPath, appId, ct);
    }

    private async Task<string?> EnsureAsync(string url, string localPath, string appId, CancellationToken ct)
    {
        if (File.Exists(localPath))
            return localPath;

        lock (_gate)
        {
            if (_failed.Contains(localPath))
                return null;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(localPath)!);

            using var response = await GetWithRetryAsync(url, ct);
            if (response == null)
                return null;

            if (!response.IsSuccessStatusCode)
            {
                _log?.Warn($"图片不可用（{appId}）：HTTP {(int)response.StatusCode}");

                // 4xx 是"确实没有这张图"，记下来避免反复请求；
                // 5xx 多是 CDN 抖动，不标记失败，下次打开还能再试。
                if ((int)response.StatusCode < 500)
                    MarkFailed(localPath);

                return null;
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(ct);
            if (bytes.Length == 0)
            {
                MarkFailed(localPath);
                return null;
            }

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
            _log?.Warn($"图片下载失败（{appId}）：{ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Steam 的图片 CDN 偶发 5xx，重试两次再放弃；返回 null 表示连接层面彻底失败。
    /// </summary>
    private async Task<HttpResponseMessage?> GetWithRetryAsync(string url, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var response = await _http.GetAsync(url, ct);
            if ((int)response.StatusCode < 500)
                return response;

            response.Dispose();
            if (attempt < 2)
                await Task.Delay(TimeSpan.FromMilliseconds(300 * (attempt + 1)), ct);
        }

        return null;
    }

    private void MarkFailed(string localPath)    {
        lock (_gate)
        {
            _failed.Add(localPath);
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

    private string? BuildIconPath(string appId, string iconHash)
    {
        var app = (appId ?? "").Trim();
        var hash = (iconHash ?? "").Trim();
        if (app.Length == 0 || hash.Length < 8)
            return null;

        return Path.Combine(_rootDirectory, "icons", $"{app}-{hash[..8]}.jpg");
    }

    /// <summary>头图路径取相对路径里的哈希与扩展名：{appId}-{hash8}{ext}。</summary>
    private string? BuildHeaderPath(string appId, string relativePath)
    {
        var app = (appId ?? "").Trim();
        if (app.Length == 0)
            return null;

        var segments = relativePath.Split('/', '\\', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2)
            return null;

        var hash = segments[^2];
        if (hash.Length < 8)
            return null;

        var extension = Path.GetExtension(segments[^1]);
        if (string.IsNullOrEmpty(extension))
            extension = ".jpg";

        return Path.Combine(_rootDirectory, "images", $"{app}-{hash[..8]}{extension}");
    }
}
