using System.Windows;
using System.Windows.Controls;

using SteamSideload.App.Infrastructure;
using SteamSideload.App.Tests.TestSupport;
using SteamSideload.App.Views;
using SteamSideload.Core.Services;
using Xunit;

namespace SteamSideload.App.Tests;

/// <summary>
/// WPF 页面的加载冒烟测试：XAML 里的 StaticResource 拼错、控件命名空间写错导致
/// InitializeComponent 抛异常时，这里会立刻失败，不必等手工点开页面才发现。
/// （绑定路径错误不会抛异常，这层测试管不到。）
///
/// 两个页面必须在同一个 STA 线程上构造：Application/主题资源属于创建它的线程，
/// 跨线程访问已冻结的主题笔刷会抛 InvalidOperationException。
/// </summary>
public class UiSmokeTests
{
    [Fact]
    public void Pages_Load() => OnStaThread(() =>
    {
        EnsureApplicationResources();

        var settings = new SettingsPage(
            new SettingsCoordinator(new FakeStore()), new FakeLocator(), new FakeDialogs(), new FakeFiles(),
            new UpdateCoordinator(new FakeUpdateChecker()), new FakeUrlLauncher(), new FakeUpdateInstaller());

        Assert.NotNull(settings.Content);
        Assert.IsType<SteamSideload.App.ViewModels.SettingsViewModel>(settings.DataContext);

        // 从侧栏「可更新」入口跳过来：只在「关于」留一行引导，不替用户发起检查。
        settings.PromptUpdateCheck("0.2.0");
        var settingsVm = Assert.IsType<SteamSideload.App.ViewModels.SettingsViewModel>(settings.DataContext);
        Assert.Contains("0.2.0", settingsVm.UpdateCallout);
        Assert.Contains("检查更新", settingsVm.UpdateCallout);
        Assert.False(settingsVm.IsCheckingUpdate);
        Assert.Equal("", settingsVm.UpdateStatus);

        var manifestVm = new SteamSideload.App.ViewModels.CustomManifestViewModel(
            new SettingsCoordinator(new FakeStore()), new FakeDialogs(), new FakeFiles(), new FakeClipboard(),
            new FakeWriter(), new FakeScanner(), new FakeGuard(), new FakeSteamDb(),
            new FakeSteamDbCache(), new FakeGameIconCache(), new FakeLogSink(), new ManualTimeProvider());
        manifestVm.LoadSettings();

        var manifest = new CustomManifestPage(
            manifestVm, new FakeUrlLauncher(), new FakeSteamDb(), new FakeSteamDbCache(), new FakeDialogs());

        Assert.NotNull(manifest.Content);
        Assert.Single(manifest.ViewModel.Presets);

        // 弹窗必须和主窗口同一套外观（FluentWindow + 标题栏 + Mica），不能是裸 Window。
        var body = new System.Windows.Controls.TextBlock { Text = "内容" };
        var dialog = Infrastructure.DialogService.CreateWindow("测试标题", body);
        Assert.IsType<Wpf.Ui.Controls.FluentWindow>(dialog);
        Assert.Equal(Wpf.Ui.Controls.WindowBackdropType.Mica, ((Wpf.Ui.Controls.FluentWindow)dialog).WindowBackdropType);
        var dialogGrid = Assert.IsType<System.Windows.Controls.Grid>(dialog.Content);
        var titleBar = Assert.IsType<Wpf.Ui.Controls.TitleBar>(dialogGrid.Children[0]);
        Assert.Equal("测试标题", titleBar.Title);
        Assert.Same(body, dialogGrid.Children[1]);

        // 日志窗口：从右下角错误提示打开，必须能正常加载 XAML。
        using var logDir = new TempDir();
        var sink = new Core.Services.LogSink(logDir.Path, new ManualTimeProvider());
        sink.Error("测试错误");
        var logWindow = new LogWindow(sink);
        Assert.NotNull(logWindow.Content);
        logWindow.Close();
    });

    /// <summary>
    /// 直接加载真实的 App.xaml：主题字典与控件字典都由它提供，
    /// 手写一份资源列表会和实际启动路径漂移。
    /// </summary>
    internal static void EnsureApplicationResources()
    {
        if (Application.Current != null)
            return;

        var app = new SteamSideload.App.App();
        app.InitializeComponent();
    }

    internal static void OnStaThread(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure != null)
            throw new InvalidOperationException("STA 线程内抛出异常：" + failure.Message, failure);
    }
}

public sealed class FakeFiles : IFilePickerService
{
    public string? NextPath { get; set; }

    public string? PickExecutable(string title) => NextPath;

    public string? PickFolder(string title) => NextPath;
}
