using System.Text.Encodings.Web;
using System.Text.Json;

using SteamSideload.Core.Models;

namespace SteamSideload.Core.Services;

public interface ISteamDbCache
{
    /// <summary>取某 AppID 的缓存；没有则返回 null。</summary>
    SteamDbCacheEntry? TryGet(string appId);

    /// <summary>写入/覆盖某 AppID 的缓存（原子写）。</summary>
    void Put(SteamDbCacheEntry entry);

    /// <summary>缓存文件路径，供界面展示。</summary>
    string CacheFilePath { get; }
}

/// <param name="AppId">Steam AppID。</param>
/// <param name="FetchedAt">抓取时间（本地时区），界面显示"上次更新"。</param>
/// <param name="Lookup">SteamDB 返回的原始数据。</param>
public sealed record SteamDbCacheEntry(string AppId, DateTimeOffset FetchedAt, AppLookup Lookup);

/// <summary>
/// SteamDB 数据的本地缓存，落在 <c>&lt;程序目录&gt;\config\steamdb-cache.json</c>。
/// 目的：断网可用、避免每次切预设都打网络；「更新」按钮会强制覆盖这里的数据。
/// 写入走临时文件 + 替换；文件损坏时备份改名并当作空缓存，不影响启动。
/// </summary>
public sealed class SteamDbCache : ISteamDbCache
{
    private const string FileName = "steamdb-cache.json";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true,
    };

    private readonly string _directory;
    private readonly ILogSink? _log;
    private readonly object _gate = new();
    private Dictionary<string, SteamDbCacheEntry> _entries;

    /// <param name="baseDirectory">配置目录；默认 <c>&lt;程序目录&gt;\config</c>。</param>
    public SteamDbCache(string? baseDirectory = null, ILogSink? log = null)
    {
        _directory = string.IsNullOrWhiteSpace(baseDirectory)
            ? Path.Combine(AppContext.BaseDirectory, "config")
            : baseDirectory;
        _log = log;
        _entries = Read();
    }

    public string CacheFilePath => Path.Combine(_directory, FileName);

    public SteamDbCacheEntry? TryGet(string appId)
    {
        lock (_gate)
        {
            var key = Normalize(appId);
            return key != null && _entries.TryGetValue(key, out var entry) ? entry : null;
        }
    }

    public void Put(SteamDbCacheEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var key = Normalize(entry.AppId) ?? throw new ArgumentException("AppID 不能为空。", nameof(entry));

        lock (_gate)
        {
            _entries[key] = entry;
            Write(_entries);
        }
    }

    private Dictionary<string, SteamDbCacheEntry> Read()
    {
        if (!File.Exists(CacheFilePath))
            return new Dictionary<string, SteamDbCacheEntry>(StringComparer.Ordinal);

        try
        {
            var json = File.ReadAllText(CacheFilePath);
            var entries = JsonSerializer.Deserialize<Dictionary<string, SteamDbCacheEntry>>(json, Options);
            return entries == null
                ? new Dictionary<string, SteamDbCacheEntry>(StringComparer.Ordinal)
                : new Dictionary<string, SteamDbCacheEntry>(entries, StringComparer.Ordinal);
        }
        catch (Exception ex)
        {
            var backup = $"{CacheFilePath}.corrupt-{DateTime.Now:yyyyMMddHHmmss}";
            try
            {
                File.Move(CacheFilePath, backup, overwrite: true);
            }
            catch
            {
                // 改名失败也要能继续跑，缓存只是加速手段。
            }

            _log?.Warn($"SteamDB 缓存无法解析，已备份为 {backup}：{ex.Message}");
            return new Dictionary<string, SteamDbCacheEntry>(StringComparer.Ordinal);
        }
    }

    private void Write(Dictionary<string, SteamDbCacheEntry> entries)
    {
        try
        {
            Directory.CreateDirectory(_directory);

            var tempPath = CacheFilePath + ".tmp";
            File.WriteAllText(
                tempPath,
                JsonSerializer.Serialize(entries, Options),
                new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            if (File.Exists(CacheFilePath))
                File.Replace(tempPath, CacheFilePath, destinationBackupFileName: null);
            else
                File.Move(tempPath, CacheFilePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 缓存写不进去不影响主流程（下次再抓一次即可），但要在日志里留痕。
            _log?.Warn($"SteamDB 缓存写入失败：{ex.Message}");
        }
    }

    private static string? Normalize(string appId)
    {
        var trimmed = (appId ?? string.Empty).Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }
}
