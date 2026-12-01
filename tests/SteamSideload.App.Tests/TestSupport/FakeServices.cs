using System.IO;

using SteamSideload.App.Infrastructure;
using SteamSideload.Core.Models;
using SteamSideload.Core.Services;

namespace SteamSideload.App.Tests.TestSupport;

public sealed class FakeWriter : IAppManifestWriter
{
    public List<(AcfRequest Request, string LibraryPath, string PlaceholderRelPath, WriteOptions Options)> Calls { get; } = new();

    public (AcfRequest Request, string LibraryPath, string PlaceholderRelPath, WriteOptions Options)? LastCall =>
        Calls.Count == 0 ? null : Calls[^1];

    public Exception? ThrowOnWrite { get; set; }

    public WriteOutcome Write(AcfRequest request, string libraryPath, string placeholderRelPath, WriteOptions options)
    {
        if (ThrowOnWrite != null)
            throw ThrowOnWrite;

        Calls.Add((request, libraryPath, placeholderRelPath, options));
        return new WriteOutcome(
            Path.Combine(libraryPath, "steamapps", $"appmanifest_{request.AppId}.acf"),
            null,
            false,
            new PlaceholderOutcome(
                Path.Combine(libraryPath, "steamapps", "common", request.InstallDir),
                Path.Combine(libraryPath, "steamapps", "common", request.InstallDir, placeholderRelPath),
                true,
                true));
    }
}

public sealed class FakeScanner : ILibraryScanner
{
    private readonly IReadOnlyList<InstalledApp> _apps;

    public FakeScanner(IReadOnlyList<InstalledApp>? apps = null) => _apps = apps ?? Array.Empty<InstalledApp>();

    public IReadOnlyList<InstalledApp> Scan(string steamAppsPath) => _apps;
}

public sealed class FakeGuard : ISteamProcessGuard
{
    private readonly bool _running;

    public FakeGuard(bool running = false) => _running = running;

    public bool IsSteamRunning() => _running;
}

public sealed class FakeSteamDb : ISteamDbClient
{
    private readonly AppLookup? _lookup;

    public FakeSteamDb(AppLookup? lookup = null) => _lookup = lookup;

    public int CallCount { get; private set; }

    public Task<AppLookup?> FetchByAppAsync(string appId, CancellationToken ct)
    {
        CallCount++;
        return Task.FromResult(_lookup);
    }
}

public sealed class FakeSteamDbCache : ISteamDbCache
{
    private readonly Dictionary<string, SteamDbCacheEntry> _entries = new();

    public string CacheFilePath => "memory://steamdb-cache.json";

    public int PutCount { get; private set; }

    public SteamDbCacheEntry? TryGet(string appId) =>
        _entries.TryGetValue(appId, out var entry) ? entry : null;

    public void Put(SteamDbCacheEntry entry)
    {
        _entries[entry.AppId] = entry;
        PutCount++;
    }
}

public sealed class FakeGameIconCache : IGameIconCache
{
    private readonly Dictionary<string, string> _local = new();

    public string? NextPath { get; set; }
    public string? NextHeaderPath { get; set; }
    public string? LastAppId { get; private set; }
    public string? LastHash { get; private set; }
    public string? LastHeaderRelativePath { get; private set; }
    public int EnsureCount { get; private set; }

    public string? TryGetLocal(string appId, string iconHash) =>
        _local.TryGetValue($"{appId}:{iconHash}", out var path) ? path : null;

    public Task<string?> EnsureAsync(string appId, string iconHash, CancellationToken ct)
    {
        EnsureCount++;
        LastAppId = appId;
        LastHash = iconHash;

        if (NextPath != null)
            _local[$"{appId}:{iconHash}"] = NextPath;

        return Task.FromResult(NextPath);
    }

    public Task<string?> EnsureHeaderAsync(string appId, string relativePath, CancellationToken ct)
    {
        LastAppId = appId;
        LastHeaderRelativePath = relativePath;
        return Task.FromResult(NextHeaderPath);
    }
}

public sealed class FakeClipboard : IClipboardService
{
    public string? Text { get; private set; }

    public void SetText(string text) => Text = text;
}
