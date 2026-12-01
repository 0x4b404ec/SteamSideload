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
    public void OpeningPreset_FillsEmptyFieldsFromCacheAndPersists()
    {
        var settings = Settings(_library.Path);
        settings.Presets.Add(new CustomManifestPreset { Name = "鸣潮", AppId = "3513350" });
        settings.CurrentPresetName = "鸣潮";
        var store = new FakeStore(settings);
        var cache = new FakeSteamDbCache();
        cache.Put(new SteamDbCacheEntry("3513350", DateTimeOffset.Now,
            Lookup("Wuthering Waves", "26726998", "7140971755236343187")));
        var vm = CustomManifestViewModelTests.NewVm(store: store, cache: cache);

        vm.LoadSettings();

        Assert.Equal("3513351", vm.DepotId);
        Assert.Equal("26726998", vm.BuildId);
        Assert.Equal("7140971755236343187", vm.Manifest);
        Assert.Equal("Wuthering Waves", vm.DisplayName);
        Assert.Equal("Wuthering Waves", vm.InstallDir);
        Assert.Equal("launcher.exe", vm.PlaceholderFileName);
        // 补进去的值要写进预设，否则切走再回来会提示"未保存改动"
        Assert.False(vm.IsDirty);
        Assert.Contains("3513351", store.Load().Presets[1].DepotId);
    }

    [Fact]
    public void OpeningPreset_KeepsUserFilledValues()
    {
        var settings = Settings(_library.Path);
        settings.Presets.Add(new CustomManifestPreset
        {
            Name = "鸣潮",
            AppId = "3513350",
            DepotId = "3513352",
            Manifest = "手填 manifest",
            GameDisplayName = "手填的名字",
        });
        settings.CurrentPresetName = "鸣潮";
        var cache = new FakeSteamDbCache();
        cache.Put(new SteamDbCacheEntry("3513350", DateTimeOffset.Now,
            Lookup("缓存名字", "26726998", "7140971755236343187")));
        var vm = CustomManifestViewModelTests.NewVm(store: new FakeStore(settings), cache: cache);

        vm.LoadSettings();

        Assert.Equal("3513352", vm.DepotId);
        Assert.Equal("手填 manifest", vm.Manifest);
        Assert.Equal("手填的名字", vm.DisplayName);
        // 空字段仍然补上
        Assert.Equal("26726998", vm.BuildId);
    }

    [Fact]
    public async Task CheckForUpdates_FlagsWhenServerBuildChanged()
    {
        var cache = new FakeSteamDbCache();
        cache.Put(new SteamDbCacheEntry("3513350", DateTimeOffset.Now, Lookup("Wuthering Waves", "111", "222")));
        var vm = CustomManifestViewModelTests.NewVm(
            store: new FakeStore(Settings(_library.Path)),
            steamDb: new FakeSteamDb(Lookup("Wuthering Waves", "26726998", "7140971755236343187")),
            cache: cache);
        vm.LoadSettings();
        vm.AppId = "3513350";
        vm.BuildId = "111";
        vm.Manifest = "222";

        await vm.CheckForUpdatesAsync();

        Assert.True(vm.HasPendingUpdate);
        Assert.Contains("111", vm.PendingUpdateText);
        Assert.Contains("26726998", vm.PendingUpdateText);
        // 只提示，不改表单
        Assert.Equal("111", vm.BuildId);
        Assert.Equal("222", vm.Manifest);
    }

    [Fact]
    public async Task CheckForUpdates_NoPendingWhenUnchanged()
    {
        var vm = CustomManifestViewModelTests.NewVm(
            store: new FakeStore(Settings(_library.Path)),
            steamDb: new FakeSteamDb(Lookup("Wuthering Waves", "26726998", "7140971755236343187")));
        vm.LoadSettings();
        vm.AppId = "3513350";
        vm.BuildId = "26726998";
        vm.Manifest = "7140971755236343187";

        await vm.CheckForUpdatesAsync();

        Assert.False(vm.HasPendingUpdate);
        Assert.Equal("", vm.PendingUpdateText);
    }

    [Fact]
    public async Task CheckForUpdates_RefreshCacheTimestampEvenWithoutChange()
    {
        var cache = new FakeSteamDbCache();
        cache.Put(new SteamDbCacheEntry("3513350", new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero),
            Lookup("Wuthering Waves", "26726998", "7140971755236343187")));
        var vm = CustomManifestViewModelTests.NewVm(
            store: new FakeStore(Settings(_library.Path)),
            steamDb: new FakeSteamDb(Lookup("Wuthering Waves", "26726998", "7140971755236343187")),
            cache: cache);
        vm.LoadSettings();
        vm.AppId = "3513350";
        vm.BuildId = "26726998";
        vm.Manifest = "7140971755236343187";

        await vm.CheckForUpdatesAsync();

        Assert.True(cache.PutCount >= 1);
        Assert.Equal(2026, vm.LastFetchedAt!.Value.Year);
    }

    [Fact]
    public async Task CheckForUpdates_FailureIsSilent()
    {
        var dialogs = new FakeDialogs();
        var vm = CustomManifestViewModelTests.NewVm(
            store: new FakeStore(Settings(_library.Path)),
            steamDb: new FakeSteamDb(null),
            dialogs: dialogs);
        vm.LoadSettings();
        vm.AppId = "3513350";

        await vm.CheckForUpdatesAsync();

        Assert.False(vm.HasPendingUpdate);
        Assert.Empty(dialogs.Infos);
        Assert.Contains(vm.LogLines, l => l.Contains("自动核对失败"));
    }

    [Fact]
    public async Task DismissAndUpdate_ClearPendingFlag()
    {
        var vm = CustomManifestViewModelTests.NewVm(
            store: new FakeStore(Settings(_library.Path)),
            steamDb: new FakeSteamDb(Lookup("Wuthering Waves", "999", "888")));
        vm.LoadSettings();
        vm.AppId = "3513350";
        vm.BuildId = "111";

        await vm.CheckForUpdatesAsync();
        Assert.True(vm.HasPendingUpdate);

        vm.DismissPendingUpdateCommand.Execute(null);
        Assert.False(vm.HasPendingUpdate);

        await vm.CheckForUpdatesAsync();
        await vm.UpdateAppInfoCommand.ExecuteAsync(null);
        Assert.False(vm.HasPendingUpdate);
    }

    [Fact]
    public async Task Update_RequestsGameIconWithClientIconHash()
    {
        var icons = new FakeGameIconCache { NextPath = @"C:\icons\4162040.jpg" };
        var lookup = Lookup("Zenless Zone Zero", "26537137", "4369774232959751264") with
        {
            ClientIconHash = "ff5f5a2eb168b2f1fa7c657f07af0871ba2fbf82",
            Depots = new[]
            {
                new DepotCandidate("4162041", 84_532_043_848, "", "windows", "4369774232959751264", 82_305_688_096)
            }
        };
        var vm = CustomManifestViewModelTests.NewVm(
            store: new FakeStore(Settings(_library.Path)),
            steamDb: new FakeSteamDb(lookup),
            icons: icons);
        vm.LoadSettings();
        vm.AppId = "4162040";

        var iconEvents = new List<(string AppId, string Path)>();
        vm.IconAvailable += (appId, path) => iconEvents.Add((appId, path));

        await vm.UpdateAppInfoCommand.ExecuteAsync(null);

        Assert.Equal("4162040", icons.LastAppId);
        Assert.Equal("ff5f5a2eb168b2f1fa7c657f07af0871ba2fbf82", icons.LastHash);
        Assert.Single(iconEvents);
        Assert.Equal(@"C:\icons\4162040.jpg", iconEvents[0].Path);
    }

    [Fact]
    public async Task Icon_IsNotRequestedWhenCacheHasNoHash()
    {
        var icons = new FakeGameIconCache { NextPath = null };
        var vm = CustomManifestViewModelTests.NewVm(
            store: new FakeStore(Settings(_library.Path)),
            steamDb: new FakeSteamDb(Lookup("Wuthering Waves", "1", "2")),
            icons: icons);
        vm.LoadSettings();
        vm.AppId = "3513350";

        await vm.UpdateAppInfoCommand.ExecuteAsync(null);

        Assert.Equal(0, icons.EnsureCount);
    }

    [Fact]
    public async Task RefreshForPreset_DoesNotFlagUpdateForPresetWithoutStoredBuild()
    {
        // 新 manifest 只填了 AppID：服务器有数据，但本地还没存 build/manifest，
        // 切换过去不该弹"发现更新"（生成前本来就要补全）。
        var settings = Settings(_library.Path);
        settings.Presets.Add(new CustomManifestPreset { Name = "绝区零", AppId = "4162040" });
        settings.CurrentPresetName = "绝区零";
        var vm = CustomManifestViewModelTests.NewVm(
            store: new FakeStore(settings),
            steamDb: new FakeSteamDb(Lookup("Zenless Zone Zero", "26537137", "4369774232959751264")));
        vm.LoadSettings();

        await vm.RefreshForPresetAsync();

        Assert.False(vm.HasPendingUpdate);
        Assert.Equal("", vm.PendingUpdateText);
    }

    [Fact]
    public async Task RefreshForPreset_ClearsPendingLeftFromPreviousPreset()
    {
        var settings = Settings(_library.Path);
        settings.Presets.Add(new CustomManifestPreset
        {
            Name = "旧版本",
            AppId = "3513350",
            BuildId = "111",
            Manifest = "222",
        });
        var vm = CustomManifestViewModelTests.NewVm(
            store: new FakeStore(settings),
            steamDb: new FakeSteamDb(Lookup("Wuthering Waves", "26726998", "7140971755236343187")));
        vm.LoadSettings();
        vm.AppId = "3513350";
        vm.BuildId = "111";
        vm.Manifest = "222";

        await vm.CheckForUpdatesAsync();
        Assert.True(vm.HasPendingUpdate);

        // 切到另一个没有任何本地数据的 manifest
        var empty = vm.CreatePreset();
        await vm.RefreshForPresetAsync();

        Assert.False(vm.HasPendingUpdate);
        Assert.Equal("", vm.PendingUpdateText);
    }

    [Fact]
    public async Task RefreshForPreset_StillFlagsWhenStoredBuildIsOutdated()
    {
        var settings = Settings(_library.Path);
        settings.Presets.Add(new CustomManifestPreset
        {
            Name = "旧版本",
            AppId = "3513350",
            BuildId = "111",
            Manifest = "222",
        });
        settings.CurrentPresetName = "旧版本";
        var vm = CustomManifestViewModelTests.NewVm(
            store: new FakeStore(settings),
            steamDb: new FakeSteamDb(Lookup("Wuthering Waves", "26726998", "7140971755236343187")));
        vm.LoadSettings();

        await vm.RefreshForPresetAsync();

        Assert.True(vm.HasPendingUpdate);
        Assert.Contains("111", vm.PendingUpdateText);
    }

    /// <summary>可以由测试控制何时返回的 SteamDB 桩，用于模拟"核对期间切走标签"。</summary>
    private sealed class DeferredSteamDb : ISteamDbClient
    {
        private readonly TaskCompletionSource<AppLookup?> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<AppLookup?> FetchByAppAsync(string appId, CancellationToken ct) => _completion.Task;

        public void Complete(AppLookup? lookup) => _completion.TrySetResult(lookup);
    }

    [Fact]
    public async Task RefreshForPreset_DiscardsResultWhenPresetChangedDuringCheck()
    {
        // 场景：A 标签核对还没回来，用户已切到新建的空标签。
        // 旧结果不能挂到新标签上（否则新标签凭空冒出一条"发现更新"）。
        var db = new DeferredSteamDb();
        var settings = Settings(_library.Path);
        settings.Presets.Add(new CustomManifestPreset { Name = "旧", AppId = "4162040", BuildId = "111", Manifest = "222" });
        settings.CurrentPresetName = "旧";
        var vm = CustomManifestViewModelTests.NewVm(store: new FakeStore(settings), steamDb: db);
        vm.LoadSettings();

        var refresh = vm.RefreshForPresetAsync();
        await Task.Delay(50);

        // 模拟切换：表单变成空白新标签
        vm.AppId = "";
        vm.BuildId = "";
        vm.Manifest = "";

        db.Complete(Lookup("Zenless Zone Zero", "26537137", "4369774232959751264"));
        await refresh;

        Assert.False(vm.HasPendingUpdate);
        Assert.Equal("", vm.PendingUpdateText);
        Assert.Null(vm.LastFetchedAt);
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
