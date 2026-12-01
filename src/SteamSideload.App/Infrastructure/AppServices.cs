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

        // 便携模式：exe 同目录放了 settings.json 就跟着 exe 走，否则用 %LOCALAPPDATA%。
        var portableRoot = AppContext.BaseDirectory;
        Store = new PresetStore(
            PresetStore.IsPortable(portableRoot) ? portableRoot : null,
            log);
        Settings = new SettingsCoordinator(Store);

        Locator = new SteamLocator();
        Scanner = new LibraryScanner(log);
        SteamGuard = new SteamProcessGuard();
        Writer = new AppManifestWriter(Clock);
        SteamDb = new SteamDbClient(new HttpClient());
        Dialogs = new DialogService();
        Files = new FilePickerService();
        ClipboardService = new ClipboardService();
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
    public IDialogService Dialogs { get; }
    public IFilePickerService Files { get; }
    public IClipboardService ClipboardService { get; }
}
