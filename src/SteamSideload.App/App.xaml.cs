using System.IO;
using System.Windows;
using System.Windows.Threading;

using SteamSideload.App.Infrastructure;
using SteamSideload.Core.Services;

namespace SteamSideload.App;

public partial class App : Application
{
    public static AppServices Services { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var log = new LogSink();
        Services = new AppServices(log);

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
        MessageBox.Show(
            $"程序遇到未处理的错误，操作已中断。\n\n{e.Exception.Message}\n\n日志：{LogSinkLocation()}",
            "Steam 侧载助手",
            MessageBoxButton.OK,
            MessageBoxImage.Error);

        e.Handled = true;
    }

    private static string LogSinkLocation() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SteamSideload",
            "logs");
}
