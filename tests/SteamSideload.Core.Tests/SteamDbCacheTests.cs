using SteamSideload.Core.Models;
using SteamSideload.Core.Services;
using SteamSideload.Core.Tests.TestSupport;
using Xunit;

namespace SteamSideload.Core.Tests;

public class SteamDbCacheTests
{
    private static AppLookup Lookup(string name = "Wuthering Waves") => new(
        name,
        "Wuthering Waves",
        "launcher.exe",
        "26726998",
        new[]
        {
            new DepotCandidate("3513351", 847_340_685, "", "", "7140971755236343187", 378_932_336),
            new DepotCandidate("3513352", 120_000_000, "schinese", "", "999", 60_000_000),
        });

    [Fact]
    public void PutThenGet_RoundTripsWholeLookup()
    {
        using var tmp = new TempDirectory();
        var cache = new SteamDbCache(tmp.Path);

        cache.Put(new SteamDbCacheEntry("3513350", new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.FromHours(8)), Lookup()));

        var entry = cache.TryGet("3513350");
        Assert.NotNull(entry);
        Assert.Equal("Wuthering Waves", entry!.Lookup.AppName);
        Assert.Equal("26726998", entry.Lookup.BuildId);
        Assert.Equal(2, entry.Lookup.Depots.Count);
        Assert.Equal("7140971755236343187", entry.Lookup.PrimaryManifest);
        Assert.Equal(378_932_336, entry.Lookup.PrimaryDepot!.DownloadBytes);
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.FromHours(8)), entry.FetchedAt);
    }

    [Fact]
    public void TryGet_ReturnsNullWhenMissing()
    {
        using var tmp = new TempDirectory();
        Assert.Null(new SteamDbCache(tmp.Path).TryGet("1"));
    }

    [Fact]
    public void Put_ReplacesExistingEntry()
    {
        using var tmp = new TempDirectory();
        var cache = new SteamDbCache(tmp.Path);
        cache.Put(new SteamDbCacheEntry("1", DateTimeOffset.Now, Lookup("旧名")));

        cache.Put(new SteamDbCacheEntry("1", DateTimeOffset.Now, Lookup("新名")));

        Assert.Equal("新名", cache.TryGet("1")!.Lookup.AppName);
    }

    [Fact]
    public void Put_IsPersistedAcrossInstances()
    {
        using var tmp = new TempDirectory();
        new SteamDbCache(tmp.Path).Put(new SteamDbCacheEntry("7", DateTimeOffset.Now, Lookup("持久化")));

        Assert.Equal("持久化", new SteamDbCache(tmp.Path).TryGet("7")!.Lookup.AppName);
    }

    [Fact]
    public void CorruptCache_IsBackedUpAndTreatedAsEmpty()
    {
        using var tmp = new TempDirectory();
        File.WriteAllText(Path.Combine(tmp.Path, "steamdb-cache.json"), "{ broken");
        var log = new FakeLogSink();

        var cache = new SteamDbCache(tmp.Path, log);

        Assert.Null(cache.TryGet("1"));
        Assert.Single(log.Warnings);
        Assert.Single(Directory.GetFiles(tmp.Path, "steamdb-cache.json.corrupt-*"));
    }

    [Fact]
    public void Put_DoesNotLeaveTempFile()
    {
        using var tmp = new TempDirectory();
        new SteamDbCache(tmp.Path).Put(new SteamDbCacheEntry("1", DateTimeOffset.Now, Lookup()));

        Assert.Empty(Directory.GetFiles(tmp.Path, "*.tmp"));
    }

    [Fact]
    public void CacheFilePath_PointsIntoConfigDirectory()
    {
        using var tmp = new TempDirectory();

        Assert.Equal(
            Path.Combine(tmp.Path, "steamdb-cache.json"),
            new SteamDbCache(tmp.Path).CacheFilePath);
    }
}
