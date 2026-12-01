using System.Windows;
using System.Windows.Controls;

using SteamSideload.App.Infrastructure;
using SteamSideload.App.Tests.TestSupport;
using SteamSideload.App.Views;
using SteamSideload.Core.Services;
using Xunit;

namespace SteamSideload.App.Tests;

/// <summary>
/// WPF 视图的加载冒烟测试：XAML 里的 StaticResource 拼错、绑定路径写错导致
/// InitializeComponent 抛 XamlParseException 时，这里会立刻失败，
/// 不必等手工点开页面才发现。
/// </summary>
public class UiSmokeTests
{
    [Fact]
    public void SettingsView_Loads() => OnStaThread(() =>
    {
        EnsureApplicationResources();

        var view = new SettingsView(
            new SettingsCoordinator(new FakeStore()), new FakeLocator(), new FakeDialogs(), new FakeFiles());

        Assert.NotNull(view.Content);
        Assert.IsType<SteamSideload.App.ViewModels.SettingsViewModel>(view.DataContext);
    });

    [Fact]
    public void CustomManifestView_Loads() => OnStaThread(() =>
    {
        EnsureApplicationResources();

        var view = new CustomManifestView(
            new SettingsCoordinator(new FakeStore()), new FakeDialogs(), new FakeFiles(), new FakeClipboard(),
            new FakeWriter(), new FakeScanner(), new FakeGuard(), new FakeSteamDb(),
            new FakeLogSink(), new ManualTimeProvider());

        Assert.NotNull(view.Content);
        Assert.Single(view.ViewModel.Presets);
    });

    internal static void EnsureApplicationResources()
    {
        if (Application.Current != null)
            return;

        var app = new Application();
        foreach (var uri in new[]
                 {
                     "pack://application:,,,/AdonisUI;component/ColorSchemes/Dark.xaml",
                     "pack://application:,,,/AdonisUI.ClassicTheme;component/Resources.xaml",
                     "pack://application:,,,/SteamSideload;component/Themes/Typography.xaml",
                     "pack://application:,,,/SteamSideload;component/Themes/Brand.xaml"
                 })
        {
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(uri) });
        }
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
