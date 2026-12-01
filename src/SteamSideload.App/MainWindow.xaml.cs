using System.Windows;
using System.Windows.Controls;

using SteamSideload.App.Infrastructure;
using SteamSideload.App.Views;

namespace SteamSideload.App;

public partial class MainWindow : Window
{
    private readonly AppServices _services;
    private SettingsView? _settingsView;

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
            _ => BuildManifestPlaceholder()
        };
    }

    // Task 15 会替换成真实的 CustomManifestView。
    private static UIElement BuildManifestPlaceholder() =>
        new TextBlock
        {
            Text = "自定义 Manifest（Task 15 实现）",
            Margin = new Thickness(24),
            FontSize = 14,
            Foreground = System.Windows.Media.Brushes.Gray
        };
}
