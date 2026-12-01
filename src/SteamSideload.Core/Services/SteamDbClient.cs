using System.Net.Http;
using System.Text.Json;

using SteamSideload.Core.Models;

namespace SteamSideload.Core.Services;

public interface ISteamDbClient
{
    /// <summary>
    /// 查询 App 元信息。失败（网络/HTTP 状态/结构不符/字段缺失）返回 null，不抛异常；
    /// 超时由调用方通过 <paramref name="ct"/> 控制。
    /// </summary>
    Task<DepotInfo?> FetchAsync(string appId, string depotId, CancellationToken ct);
}

/// <summary>
/// <c>api.steamcmd.net</c> 客户端：一次请求同时拿到名称、安装目录、默认可执行文件、
/// BuildID 与 Depot manifest，比只取后两者更能减少手填。
/// </summary>
public sealed class SteamDbClient : ISteamDbClient
{
    private const string BaseUrl = "https://api.steamcmd.net/v1/info/";
    private const string UserAgent = "SteamSideload/1.0";

    private readonly HttpClient _http;

    public SteamDbClient(HttpClient http) => _http = http;

    public async Task<DepotInfo?> FetchAsync(string appId, string depotId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(depotId))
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

            var name = ReadString(app, "common", "name");
            var installDir = ReadString(app, "config", "installdir");
            var executable = ReadLaunchExecutable(app);
            var buildId = ReadString(app, "depots", "branches", "public", "buildid");
            var manifest = ReadManifest(app, depotId.Trim());

            if (string.IsNullOrEmpty(name) && string.IsNullOrEmpty(buildId) && string.IsNullOrEmpty(manifest))
                return null;

            return new DepotInfo(name, installDir, executable, buildId, manifest);
        }
        catch
        {
            // 网络异常、超时、非 JSON、结构变化都按"查不到"处理，由界面提示手填。
            return null;
        }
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

    private static string ReadManifest(JsonElement app, string depotId)
    {
        if (!app.TryGetProperty("depots", out var depots)
            || !depots.TryGetProperty(depotId, out var depot)
            || !depot.TryGetProperty("manifests", out var manifests)
            || !manifests.TryGetProperty("public", out var publicManifest))
            return string.Empty;

        // 老格式是纯字符串，新格式是 { "gid": "...", "size": "..." }。
        return publicManifest.ValueKind == JsonValueKind.String
            ? publicManifest.GetString() ?? string.Empty
            : ReadString(publicManifest, "gid");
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
}
