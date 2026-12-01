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
        // 视图按需创建并缓存：自定义页有较重的表单状态，反复切页不应丢输入。
        ContentHost.Content = page switch
        {
            NavPage.Settings => _settingsView ??= new SettingsView(_services),
            _ => _manifestView ??= new CustomManifestView(_services)
        };
    }
}
