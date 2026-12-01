using System.Windows;
using System.Windows.Controls;

using SteamSideload.App.Infrastructure;
using SteamSideload.App.ViewModels;
using SteamSideload.Core.Services;

namespace SteamSideload.App.Views;

public partial class SettingsPage : Page
{
    /// <summary>NavigationView 用无参构造创建缓存页面；依赖从 <see cref="App.Services"/> 取。</summary>
    public SettingsPage()
        : this(App.Services)
    {
    }

    private readonly SettingsViewModel _viewModel;
    private readonly IFilePickerService _files;

    public SettingsPage(AppServices services)
        : this(services.Settings, services.Locator, services.Dialogs, services.Files, services.Updates, services.Links)
    {
    }

    /// <summary>测试与替换依赖用；正式代码走 <see cref="SettingsPage(AppServices)"/>。</summary>
    public SettingsPage(
        SettingsCoordinator settings,
        ISteamLocator locator,
        IDialogService dialogs,
        IFilePickerService files,
        IUpdateChecker updates,
        IUrlLauncher links)
    {
        InitializeComponent();

        _viewModel = new SettingsViewModel(settings, locator, dialogs, updates, links);
        _files = files;
        DataContext = _viewModel;
    }

    public SettingsViewModel ViewModel => _viewModel;

    private void Detect_Click(object sender, RoutedEventArgs e) => _viewModel.DetectCommand.Execute(null);

    private void BrowseInstall_Click(object sender, RoutedEventArgs e)
    {
        var folder = _files.PickFolder("选择 Steam 安装目录");
        if (folder != null)
            _viewModel.SteamInstallPath = folder;
    }

    private void BrowseLibrary_Click(object sender, RoutedEventArgs e)
    {
        var folder = _files.PickFolder("选择 Steam 库目录（含 steamapps）");
        if (folder != null)
            _viewModel.DefaultLibraryPath = folder;
    }
}
