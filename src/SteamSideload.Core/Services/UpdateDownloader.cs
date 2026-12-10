using System.Net.Http;
using System.Security.Cryptography;

namespace SteamSideload.Core.Services;

public interface IUpdateDownloader
{
    /// <summary>下载到 <paramref name="destinationPath"/>；进度按 0..1 上报。失败抛异常。</summary>
    Task DownloadAsync(string url, string destinationPath, IProgress<double>? progress, CancellationToken ct);

    /// <summary>读取小的文本资源（校验文件）。返回 404/非 2xx 时抛异常。</summary>
    Task<string> ReadTextAsync(string url, CancellationToken ct);
}

/// <summary>下载 release 资产。GitHub 的下载链会 302 到对象存储，HttpClient 默认跟随。</summary>
public sealed class HttpUpdateDownloader : IUpdateDownloader
{
    private const string UserAgent = "SteamSideload-Updater/1.0";
    private const int BufferSize = 81920;

    private readonly HttpClient _http;

    public HttpUpdateDownloader(HttpClient http) => _http = http;

    public async Task DownloadAsync(
        string url,
        string destinationPath,
        IProgress<double>? progress,
        CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd(UserAgent);

        // ResponseHeadersRead：先拿到长度再边读边报进度，避免整包先落内存。
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        var total = response.Content.Headers.ContentLength ?? -1;

        var directory = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        await using var source = await response.Content.ReadAsStreamAsync(ct);
        await using var target = File.Create(destinationPath);

        var buffer = new byte[BufferSize];
        long copied = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, ct)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), ct);
            copied += read;

            if (total > 0)
                progress?.Report(Math.Min(1d, (double)copied / total));
        }

        if (total > 0 && copied != total)
            throw new IOException($"下载不完整：期望 {total} 字节，实际 {copied} 字节。");

        progress?.Report(1d);
    }

    public async Task<string> ReadTextAsync(string url, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd(UserAgent);

        using var response = await _http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(ct);
    }
}

/// <summary>校验文件的解析与比对。</summary>
public static class UpdateIntegrity
{
    /// <summary>
    /// 从 <c>.sha256</c> 内容里取出哈希。
    /// 同时接受裸哈希与 <c>sha256sum</c> 的 "哈希  文件名" 两种格式，大小写不敏感。
    /// </summary>
    public static string? ParseSha256(string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
            return null;

        foreach (var token in content.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.Length == 64 && token.All(Uri.IsHexDigit))
                return token.ToLowerInvariant();
        }

        return null;
    }

    public static async Task<string> ComputeSha256Async(string path, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(stream, ct);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>常量时间比较，避免把校验变成可测的侧信道（这里虽不敏感，但没成本）。</summary>
    public static bool Matches(string expected, string actual) =>
        CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.ASCII.GetBytes(expected.ToLowerInvariant()),
            System.Text.Encoding.ASCII.GetBytes(actual.ToLowerInvariant()));
}
