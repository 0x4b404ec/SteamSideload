using System.Net.Http;
using System.Text.Json;

using SteamSideload.Core.Models;

namespace SteamSideload.Core.Services;

public interface ISteamDbClient
{
    /// <summary>
    /// 只按 AppID 查询：名称、安装目录、默认可执行文件、buildid 与全部 depot 候选。
    /// 失败（网络/HTTP 状态/结构不符/没有任何可用 depot）返回 null，不抛异常；
    /// 超时由调用方通过 <paramref name="ct"/> 控制。
    /// </summary>
    Task<AppLookup?> FetchByAppAsync(string appId, CancellationToken ct);
}

/// <summary>
/// <c>api.steamcmd.net</c> 客户端。用户只需要填 AppID，其余字段由这里推导：
/// depot 候选按"主内容优先"排序，语言包/其他平台/DLC 排在后面但仍可手选。
/// </summary>
public sealed class SteamDbClient : ISteamDbClient
{
    private const string BaseUrl = "https://api.steamcmd.net/v1/info/";
    private const string UserAgent = "SteamSideload/1.0";

    // Steam 的公共运行库 depot（228980 Steamworks Common Redistributables 及其邻居）。
    private const int SharedDepotMin = 228980;
    private const int SharedDepotMax = 228999;

    private readonly HttpClient _http;

    public SteamDbClient(HttpClient http) => _http = http;

    public async Task<AppLookup?> FetchByAppAsync(string appId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(appId))
            return null;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, BaseUrl + appId.Trim());
            request.Headers.UserAgent.ParseAdd(UserAgent);

            using var response = await _http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                return null;

            var json = await response.Content.ReadAsStringAsync(ct);
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            if (!root.TryGetProperty("status", out var status) || status.GetString() != "success")
                return null;

            if (!root.TryGetProperty("data", out var data) || !data.TryGetProperty(appId.Trim(), out var app))
                return null;

            var depots = ReadDepots(app);
            if (depots.Count == 0)
                return null;

            return new AppLookup(
                ReadString(app, "common", "name"),
                ReadString(app, "config", "installdir"),
                ReadLaunchExecutable(app),
                ReadString(app, "depots", "branches", "public", "buildid"),
                depots,
                ReadString(app, "common", "clienticon"),
                ReadStringMap(app, "common", "header_image"),
                ReadString(app, "extended", "homepage"));
        }
        catch
        {
            // 网络异常、超时、非 JSON、结构变化都按"查不到"处理，由界面提示手填。
            return null;
        }
    }

    /// <summary>
    /// 读取全部 depot 并按推荐度排序：无语言/平台/DLC 限定的主内容优先，
    /// 同档内按体积从大到小。共享运行库直接排除。
    /// </summary>
    private static List<DepotCandidate> ReadDepots(JsonElement app)
    {
        var result = new List<(DepotCandidate Candidate, int Score)>();

        if (!app.TryGetProperty("depots", out var depots) || depots.ValueKind != JsonValueKind.Object)
            return new List<DepotCandidate>();

        foreach (var entry in depots.EnumerateObject())
        {
            if (entry.Name == "branches" || entry.Value.ValueKind != JsonValueKind.Object)
                continue;

            if (!int.TryParse(entry.Name, out var numeric) || numeric is >= SharedDepotMin and <= SharedDepotMax)
                continue;

            var manifestGid = ReadManifestGid(entry.Value);
            if (string.IsNullOrEmpty(manifestGid))
                continue;

            var language = ReadString(entry.Value, "config", "language");
            var osList = ReadString(entry.Value, "config", "oslist");
            var isDlc = entry.Value.TryGetProperty("config", out var config)
                        && config.TryGetProperty("dlcappid", out _);

            var size = ReadLong(entry.Value, "manifests", "public", "size");
            var download = ReadLong(entry.Value, "manifests", "public", "download");

            // 评分只用于排序，不参与"能不能用"的判断：用户随时可以手选后面的候选。
            var score = 0;
            if (language.Length == 0) score += 4;
            if (osList.Length == 0) score += 2;
            else if (osList.Contains("windows", StringComparison.OrdinalIgnoreCase)) score += 1;
            if (!isDlc) score += 1;

            result.Add((new DepotCandidate(entry.Name, size, language, osList, manifestGid, download), score));
        }

        return result
            .OrderByDescending(x => x.Score)
            .ThenByDescending(x => x.Candidate.SizeBytes)
            .ThenBy(x => x.Candidate.DepotId, StringComparer.Ordinal)
            .Select(x => x.Candidate)
            .ToList();
    }

    private static string ReadManifestGid(JsonElement depot)
    {
        if (!depot.TryGetProperty("manifests", out var manifests)
            || !manifests.TryGetProperty("public", out var publicManifest))
            return string.Empty;

        // 老格式是纯字符串，新格式是 { "gid": "...", "size": "..." }。
        return publicManifest.ValueKind == JsonValueKind.String
            ? publicManifest.GetString() ?? string.Empty
            : ReadString(publicManifest, "gid");
    }

    /// <summary>
    /// Steam 的 launch 段以序号为键；取序号最小的、带 <c>executable</c> 的那一项，
    /// 这通常就是 Steam 默认启动的入口。
    /// </summary>
    private static string ReadLaunchExecutable(JsonElement app)
    {
        if (!app.TryGetProperty("config", out var config)
            || !config.TryGetProperty("launch", out var launch)
            || launch.ValueKind != JsonValueKind.Object)
            return string.Empty;

        var candidates = launch.EnumerateObject()
            .Where(p => p.Value.ValueKind == JsonValueKind.Object && p.Value.TryGetProperty("executable", out _))
            .OrderBy(p => int.TryParse(p.Name, out var index) ? index : int.MaxValue)
            .ToList();

        return candidates.Count == 0 ? string.Empty : ReadString(candidates[0].Value, "executable");
    }

    private static string ReadString(JsonElement element, params string[] path)
    {
        var current = element;
        foreach (var key in path)
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(key, out current))
                return string.Empty;
        }

        return current.ValueKind switch
        {
            JsonValueKind.String => current.GetString() ?? string.Empty,
            JsonValueKind.Number => current.GetRawText(),
            _ => string.Empty
        };
    }

    private static long ReadLong(JsonElement element, params string[] path)
    {
        var raw = ReadString(element, path);
        return long.TryParse(raw, out var value) ? value : 0;
    }

    /// <summary>读取 <c>{语言: 相对路径}</c> 形式的映射（如 header_image）。</summary>
    private static Dictionary<string, string> ReadStringMap(JsonElement element, params string[] path)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var current = element;
        foreach (var key in path)
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(key, out current))
                return result;
        }

        if (current.ValueKind != JsonValueKind.Object)
            return result;

        foreach (var entry in current.EnumerateObject())
        {
            if (entry.Value.ValueKind == JsonValueKind.String && entry.Value.GetString() is { Length: > 0 } value)
                result[entry.Name] = value;
        }

        return result;
    }
}
