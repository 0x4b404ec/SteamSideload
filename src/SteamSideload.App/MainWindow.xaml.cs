using System.Windows;
using System.Windows.Controls;

using SteamSideload.App.Infrastructure;

namespace SteamSideload.App;

public partial class MainWindow : Window
{
    private readonly AppServices _services;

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
        ContentHost.Content = page == NavPage.Settings
            ? BuildSettingsPlaceholder()
            : BuildManifestPlaceholder();
    }

    // Task 14 / Task 15 会把这两个占位替换成真实视图。
    private static UIElement BuildSettingsPlaceholder() => Placeholder("设置（Task 14 实现）");

    private static UIElement BuildManifestPlaceholder() => Placeholder("自定义 Manifest（Task 15 实现）");

    private static UIElement Placeholder(string text) =>
        new TextBlock
        {
            Text = text,
            Margin = new Thickness(24),
            FontSize = 14,
            Foreground = System.Windows.Media.Brushes.Gray
        };
}
