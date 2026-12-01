using System.Windows;

using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

using SteamSideload.App.Infrastructure;
using SteamSideload.App.Views;

namespace SteamSideload.App;

public partial class MainWindow : FluentWindow
{
    public MainWindow(AppServices services)
    {
        InitializeComponent();

        Loaded += (_, _) => RootNavigation.Navigate(typeof(CustomManifestPage));

        // 页面在缺全局配置时会请求跳到设置页（页面本身由 NavigationView 缓存，只触发一次订阅）。
        CustomManifestPage.NavigateToSettings += () => RootNavigation.Navigate(typeof(SettingsPage));
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // 跟随系统深浅色，并把窗口背景设成 Mica（Win10 自动降级为纯色）。
        SystemThemeWatcher.Watch(this);
    }
}
