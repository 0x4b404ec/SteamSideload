using System.IO;
using System.Windows;
using System.Windows.Threading;

using SteamSideload.App.Infrastructure;
using SteamSideload.Core.Services;

namespace SteamSideload.App;

public partial class App : Application
{
    public static AppServices Services { get; private set; } = null!;

    private SingleInstanceGuard? _instanceGuard;

    protected override void OnStartup(StartupEventArgs e)
    {
        // 自动更新：暂存区里的新版本以更新器身份运行。这条路径必须早于单实例守卫，
        // 否则会被当成"第二个实例"去唤起旧进程。
        if (UpdateApplyCommand.TryParse(e.Args, out var applyRequest))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            UpdateApplyCommand.Run(applyRequest);
            Shutdown();
            return;
        }

        base.OnStartup(e);

        // 单实例：已有进程在跑就把它拉到前台，然后自己退出。
        _instanceGuard = new SingleInstanceGuard();
        if (!_instanceGuard.IsFirstInstance)
        {
            _instanceGuard.SignalExistingInstance();
            Shutdown();
            return;
        }

        var log = new LogSink();
        Services = new AppServices(log);

        _instanceGuard.ActivationRequested += () => Dispatcher.Invoke(BringMainWindowToFront);

        // 兜底：任何未处理异常都要留痕，并且只弹一次提示，避免异常连环弹窗。
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            log.Error($"未处理异常：{args.ExceptionObject}");

        var version = typeof(App).Assembly.GetName().Version?.ToString(3) ?? "0.1.0";
        log.Info($"Steam 侧载助手 v{version} 启动");

        var environment = Services.Locator.Detect();
        log.Info(environment.SteamInstallPath == null
            ? "未探测到 Steam 安装目录，需在设置页手动填写"
            : $"已探测到 Steam：{environment.SteamInstallPath}（{environment.Libraries.Count} 个库）");

        var window = new MainWindow(Services);
        MainWindow = window;
        window.Show();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Services.Log.Error($"界面线程未处理异常：{e.Exception}");

        var logDirectory = (Services.Log as LogSink)?.DirectoryPath
                           ?? Path.Combine(AppContext.BaseDirectory, "logs");

        MessageBox.Show(
            $"程序遇到未处理的错误，操作已中断。\n\n{e.Exception.Message}\n\n日志：{logDirectory}",
            "Steam 侧载助手",
            MessageBoxButton.OK,
            MessageBoxImage.Error);

        e.Handled = true;
    }

    /// <summary>第二个实例启动时把已有窗口拉到前台（最小化则还原）。</summary>
    private void BringMainWindowToFront()
    {
        if (MainWindow == null)
            return;

        if (MainWindow.WindowState == WindowState.Minimized)
            MainWindow.WindowState = WindowState.Normal;

        MainWindow.Activate();
        MainWindow.Topmost = true;
        MainWindow.Topmost = false;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _instanceGuard?.Dispose();
        base.OnExit(e);
    }
}
