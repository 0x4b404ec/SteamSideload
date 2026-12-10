using System.IO;
using System.Net.Http;

using SteamSideload.Core.Services;

namespace SteamSideload.App.Infrastructure;

/// <summary>
/// 手工组装的依赖容器。项目规模不需要 DI 容器：服务在 <see cref="App"/> 启动时
/// 一次性构造，之后只读传递。
/// </summary>
public sealed class AppServices
{
    public AppServices(LogSink log)
    {
        Log = log;
        Clock = TimeProvider.System;

        // 配置固定放在 <程序目录>\config，随程序走；旧版 %LOCALAPPDATA% 的配置会在构造时自动迁移一次。
        Store = new PresetStore(log: log);
        Settings = new SettingsCoordinator(Store);

        Locator = new SteamLocator();
        Scanner = new LibraryScanner(log);
        SteamGuard = new SteamProcessGuard();
        Writer = new AppManifestWriter(Clock);
        SteamDb = new SteamDbClient(new HttpClient());
        Cache = new SteamDbCache(
            Path.Combine(AppContext.BaseDirectory, "config"),
            log);
        Icons = new GameIconCache(
            new HttpClient(),
            Path.Combine(AppContext.BaseDirectory, "config"),
            log);
        Dialogs = new DialogService();
        Files = new FilePickerService();
        ClipboardService = new ClipboardService();
        Links = new ShellUrlLauncher();
        var checker = new GithubUpdateChecker(new HttpClient(), AppInfo.Repository, AppInfo.Version);
        Updates = checker;
        UpdateState = new UpdateCoordinator(checker);
        Updater = new UpdateInstaller(new HttpUpdateDownloader(new HttpClient()));
    }

    public ILogSink Log { get; }
    public TimeProvider Clock { get; }
    public IPresetStore Store { get; }
    public SettingsCoordinator Settings { get; }
    public ISteamLocator Locator { get; }
    public ILibraryScanner Scanner { get; }
    public ISteamProcessGuard SteamGuard { get; }
    public IAppManifestWriter Writer { get; }
    public ISteamDbClient SteamDb { get; }
    public ISteamDbCache Cache { get; }
    public IGameIconCache Icons { get; }
    public IDialogService Dialogs { get; }
    public IFilePickerService Files { get; }
    public IClipboardService ClipboardService { get; }
    public IUrlLauncher Links { get; }
    public IUpdateChecker Updates { get; }

    /// <summary>侧栏更新入口与设置页共享的更新状态。</summary>
    public UpdateCoordinator UpdateState { get; }

    /// <summary>下载、校验、解压与拉起更新器。</summary>
    public IUpdateInstaller Updater { get; }
}
