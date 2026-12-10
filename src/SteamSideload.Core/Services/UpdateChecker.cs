using System.Net;
using System.Net.Http;
using System.Text.Json;

using SteamSideload.Core.Models;

namespace SteamSideload.Core.Services;

public interface IUpdateChecker
{
    /// <summary>
    /// 查 GitHub 最新 Release 并与构造时传入的当前版本比较。
    /// 不抛异常（取消除外）：网络/HTTP/解析失败一律折成
    /// <see cref="UpdateCheckStatus.Failed"/>，404 折成
    /// <see cref="UpdateCheckStatus.ReleaseNotFound"/>，由调用方决定文案。
    /// </summary>
    Task<UpdateCheckResult> CheckAsync(CancellationToken ct);
}

/// <summary>
/// 用 GitHub Releases API（<c>/repos/{owner}/{repo}/releases/latest</c>）做更新检查。
/// 该接口只返回正式版：带 <c>-beta</c> 之类后缀的 Release 不会被当成"最新"，
/// 所以这里比较的永远是三段式版本号。
/// </summary>
/// <remarks>
/// 仓库必须公开。私有仓库对匿名请求返回 404，这一条是刻意的行为边界：
/// 把 404 明确报成"无法检查"，而不是忽略掉、谎称"已是最新"。
/// </remarks>
public sealed class GithubUpdateChecker : IUpdateChecker
{
    // GitHub API 强制要求 User-Agent，缺失会直接 403。
    private const string UserAgent = "SteamSideload-UpdateCheck/1.0";
    private const string BaseUrl = "https://api.github.com/repos/";

    private readonly HttpClient _http;
    private readonly string _repository;
    private readonly Version _currentVersion;

    /// <param name="repository"><c>owner/repo</c> 形式，例如 <c>0x4b404ec/SteamSideload</c>。</param>
    /// <param name="currentVersion">本地版本，用于比较；只比较前三段。</param>
    public GithubUpdateChecker(HttpClient http, string repository, Version currentVersion)
    {
        _http = http;
        _repository = repository;
        _currentVersion = currentVersion;
    }

    public async Task<UpdateCheckResult> CheckAsync(CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{BaseUrl}{_repository}/releases/latest");
            request.Headers.UserAgent.ParseAdd(UserAgent);
            request.Headers.Accept.ParseAdd("application/vnd.github+json");

            using var response = await _http.SendAsync(request, ct);

            if (response.StatusCode == HttpStatusCode.NotFound)
                return new UpdateCheckResult(UpdateCheckStatus.ReleaseNotFound);

            if (!response.IsSuccessStatusCode)
                return new UpdateCheckResult(
                    UpdateCheckStatus.Failed,
                    Detail: $"GitHub 返回 HTTP {(int)response.StatusCode}");

            var json = await response.Content.ReadAsStringAsync(ct);
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            var tag = root.TryGetProperty("tag_name", out var tagElement) ? tagElement.GetString() : null;
            var url = root.TryGetProperty("html_url", out var urlElement) ? urlElement.GetString() : null;
            var assets = ReadAssets(root);

            if (string.IsNullOrWhiteSpace(tag))
                return new UpdateCheckResult(UpdateCheckStatus.Failed, Detail: "返回体里没有 tag_name");

            var latest = ParseTagVersion(tag);
            if (latest == null)
                return new UpdateCheckResult(UpdateCheckStatus.Failed, Detail: $"无法解析版本号：{tag}");

            return latest > _currentVersion
                ? new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, latest.ToString(3), url, Assets: assets)
                : new UpdateCheckResult(UpdateCheckStatus.UpToDate, latest.ToString(3), url, Assets: assets);
        }
        catch (OperationCanceledException)
        {
            // 调用方用 CancellationToken 控制超时；这里当作失败上报，避免界面一直转圈。
            return new UpdateCheckResult(UpdateCheckStatus.Failed, Detail: "请求超时");
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(UpdateCheckStatus.Failed, Detail: ex.Message);
        }
    }

    /// <summary>读 Release 附带的文件列表；结构异常时返回空列表，不影响版本判断。</summary>
    private static IReadOnlyList<ReleaseAsset> ReadAssets(JsonElement root)
    {
        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            return Array.Empty<ReleaseAsset>();

        var result = new List<ReleaseAsset>();
        foreach (var asset in assets.EnumerateArray())
        {
            if (asset.ValueKind != JsonValueKind.Object)
                continue;

            var name = asset.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;
            var url = asset.TryGetProperty("browser_download_url", out var urlElement)
                ? urlElement.GetString()
                : null;
            var size = asset.TryGetProperty("size", out var sizeElement) && sizeElement.TryGetInt64(out var parsed)
                ? parsed
                : 0;

            if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(url))
                result.Add(new ReleaseAsset(name!, url!, size));
        }

        return result;
    }

    /// <summary>
    /// 把 tag 归一化成可比较的版本：
    /// 去 <c>v</c> 前缀、去 <c>-beta.1</c>/<c>+build</c> 后缀，并按三段补齐
    /// （<c>v0.2</c> 视作 <c>0.2.0</c>，否则 <see cref="Version"/> 会把缺失段当成 -1 而误判为更新）。
    /// </summary>
    internal static Version? ParseTagVersion(string tag)
    {
        var value = tag.Trim();
        if (value.Length > 0 && (value[0] == 'v' || value[0] == 'V'))
            value = value[1..];

        var cut = value.IndexOfAny(['-', '+']);
        if (cut >= 0)
            value = value[..cut];

        var parts = value.Split('.');
        if (parts.Length is < 1 or > 4)
            return null;

        var numbers = new int[4];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], out var parsed) || parsed < 0)
                return null;

            numbers[i] = parsed;
        }

        return new Version(numbers[0], numbers[1], numbers[2], numbers[3]);
    }
}
