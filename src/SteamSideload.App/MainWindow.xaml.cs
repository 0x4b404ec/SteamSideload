using System.Windows;
using System.Windows.Controls;

using SteamSideload.App.Infrastructure;
using SteamSideload.App.Views;

namespace SteamSideload.App;

public partial class MainWindow : Window
{
    private readonly AppServices _services;
    private SettingsView? _settingsView;
    private CustomManifestView? _manifestView;

    public MainWindow(AppServices services)
    {
        _services = services;
        InitializeComponent();

        VersionText.Text = $"v{typeof(App).Assembly.GetName().Version?.ToString(3) ?? "0.1.0"} · .NET 8";

        NavManifest.Checked += (_, _) => ShowPage(NavPage.Manifest);
        NavSettings.Checked += (_, _) => ShowPage(NavPage.Settings);

        ShowPage(NavPage.Manifest);
    }

    private enum NavPage
    {
        Manifest,
        Settings
    }

    private void ShowPage(NavPage page)
    {
        if (page == NavPage.Settings)
        {
            ContentHost.Content = _settingsView ??= new SettingsView(_services);
            return;
        }

        if (_manifestView == null)
        {
            _manifestView = new CustomManifestView(_services);
            // 自定义页在缺全局配置时提示「去设置」，导航由窗口统一处理。
            _manifestView.NavigateToSettingsRequested += (_, _) => NavSettings.IsChecked = true;
        }

        ContentHost.Content = _manifestView;
    }
}
