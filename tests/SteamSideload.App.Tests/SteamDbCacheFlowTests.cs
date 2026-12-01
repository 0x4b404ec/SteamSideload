using System.IO;

using SteamSideload.App.Tests.TestSupport;
using SteamSideload.Core.Models;
using SteamSideload.Core.Services;
using Xunit;

namespace SteamSideload.App.Tests;

/// <summary>
/// SteamDB 数据本地缓存 + 「更新」按钮 + 更新后刷新 ACF。
/// </summary>
public class SteamDbCacheFlowTests : IDisposable
{
    private readonly TempDir _library = new(withSteamApps: true);

    public void Dispose() => _library.Dispose();

    private static AppLookup Lookup(string name, string buildId, string manifest, long download = 378_932_336) =>
        new(name, name, "launcher.exe", buildId, new[]
        {
            new DepotCandidate("3513351", 847_340_685, "", "", manifest, download),
            new DepotCandidate("3513352", 120_000_000, "schinese", "", "999", 60_000_000),
        });

    private static AppSettings Settings(string libraryPath) => new()
    {
        SteamInstallPath = @"C:\Steam",
        DefaultLibraryPath = libraryPath,
        SteamId64 = "76561198000000000",
        Presets = { new CustomManifestPreset { Name = "默认" } }
    };

    [Fact]
    public async Task AutoLookup_UsesCacheWithoutNetwork()
    {
        var cache = new FakeSteamDbCache();
        cache.Put(new SteamDbCacheEntry("3513350", new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.FromHours(8)),
            Lookup("缓存里的名字", "111", "222")));
        var db = new FakeSteamDb(Lookup("服务器名字", "999", "888"));
        var vm = CustomManifestViewModelTests.NewVm(
            store: new FakeStore(Settings(_library.Path)), steamDb: db, cache: cache);
        vm.LoadSettings();
        vm.AppId = "3513350";

        await vm.FetchAppInfoCommand.ExecuteAsync(null);

        Assert.Equal(0, db.CallCount);                       // 没有打网络
        Assert.Equal("缓存里的名字", vm.DisplayName);
        Assert.Equal("111", vm.BuildId);
        Assert.Equal(2, vm.DepotCandidates.Count);
    }

    [Fact]
    public async Task Update_ForcesNetworkAndOverwritesCache()
    {
        var cache = new FakeSteamDbCache();
        cache.Put(new SteamDbCacheEntry("3513350", DateTimeOffset.Now, Lookup("旧数据", "1", "2")));
        var db = new FakeSteamDb(Lookup("新数据", "999", "888"));
        var vm = CustomManifestViewModelTests.NewVm(
            store: new FakeStore(Settings(_library.Path)), steamDb: db, cache: cache);
        vm.LoadSettings();
        vm.AppId = "3513350";
        vm.DepotId = "3513351";
        vm.DisplayName = "旧数据";

        await vm.UpdateAppInfoCommand.ExecuteAsync(null);

        Assert.Equal(1, db.CallCount);
        Assert.Equal("新数据", vm.DisplayName);
        Assert.Equal("999", vm.BuildId);
        Assert.Equal("新数据", cache.TryGet("3513350")!.Lookup.AppName);
    }

    [Fact]
    public async Task Update_RefreshesExistingAcfWithServerBuildIdAndBytes()
    {
        var acfPath = Path.Combine(_library.Path, "steamapps", "appmanifest_3513350.acf");
        File.WriteAllText(acfPath, "old");
        var writer = new FakeWriter();
        var db = new FakeSteamDb(Lookup("Wuthering Waves", "26726998", "7140971755236343187"));
        var vm = CustomManifestViewModelTests.NewVm(
            store: new FakeStore(Settings(_library.Path)), writer: writer, steamDb: db);
        vm.LoadSettings();
        vm.AppId = "3513350";

        await vm.UpdateAppInfoCommand.ExecuteAsync(null);

        var call = writer.LastCall;
        Assert.NotNull(call);
        Assert.Equal("26726998", call!.Value.Request.BuildId);
        Assert.Equal(378_932_336, call.Value.Request.DownloadBytes);
        Assert.Equal("7140971755236343187", call.Value.Request.Manifest);
        Assert.True(call.Value.Options.BackupExisting);
        Assert.True(call.Value.Options.OverwriteExisting);
    }

    [Fact]
    public async Task Update_SkipsAcfRefreshWhenNotGeneratedYet()
    {
        var writer = new FakeWriter();
        var vm = CustomManifestViewModelTests.NewVm(
            store: new FakeStore(Settings(_library.Path)),
            writer: writer,
            steamDb: new FakeSteamDb(Lookup("Wuthering Waves", "26726998", "7140971755236343187")));
        vm.LoadSettings();
        vm.AppId = "3513350";

        await vm.UpdateAppInfoCommand.ExecuteAsync(null);

        Assert.Null(writer.LastCall);
        Assert.Contains(vm.LogLines, l => l.Contains("尚未生成 ACF"));
    }

    [Fact]
    public async Task Update_KeepsUserSelectedDepotAndUsesItsManifest()
    {
        var cache = new FakeSteamDbCache();
        var db = new FakeSteamDb(Lookup("Wuthering Waves", "26726998", "7140971755236343187"));
        var vm = CustomManifestViewModelTests.NewVm(
            store: new FakeStore(Settings(_library.Path)), steamDb: db, cache: cache);
        vm.LoadSettings();
        vm.AppId = "3513350";
        vm.DepotId = "3513352";   // 用户手选了语言包 depot
        vm.Manifest = "999";

        await vm.UpdateAppInfoCommand.ExecuteAsync(null);

        Assert.Equal("3513352", vm.DepotId);
        Assert.Equal("999", vm.Manifest);
    }

    [Fact]
    public void SwitchingPreset_LoadsCachedDepotCandidatesWithoutOverwritingForm()
    {
        var settings = Settings(_library.Path);
        settings.Presets.Add(new CustomManifestPreset
        {
            Name = "鸣潮",
            AppId = "3513350",
            DepotId = "3513351",
            Manifest = "手填的 manifest",
            GameDisplayName = "手填的名字",
        });
        var cache = new FakeSteamDbCache();
        cache.Put(new SteamDbCacheEntry("3513350", DateTimeOffset.Now,
            Lookup("缓存名字", "26726998", "7140971755236343187")));
        var vm = CustomManifestViewModelTests.NewVm(store: new FakeStore(settings), cache: cache);
        vm.LoadSettings();

        Assert.True(vm.TrySwitchPreset(vm.Presets[1]));

        Assert.Equal(2, vm.DepotCandidates.Count);
        Assert.Equal("手填的名字", vm.DisplayName);
        Assert.Equal("手填的 manifest", vm.Manifest);
        Assert.Contains("上次更新", vm.LastFetchedText);
    }
}
