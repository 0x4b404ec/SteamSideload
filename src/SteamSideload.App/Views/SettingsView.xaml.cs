using System.Windows;
using System.Windows.Controls;

using SteamSideload.App.Infrastructure;
using SteamSideload.App.ViewModels;
using SteamSideload.Core.Services;

namespace SteamSideload.App.Views;

public partial class SettingsView : UserControl
{
    private readonly SettingsViewModel _viewModel;
    private readonly IFilePickerService _files;

    public SettingsView(AppServices services)
        : this(services.Settings, services.Locator, services.Dialogs, services.Files)
    {
    }

    /// <summary>测试与替换依赖用；正式代码走 <see cref="SettingsView(AppServices)"/>。</summary>
    public SettingsView(SettingsCoordinator settings, ISteamLocator locator, IDialogService dialogs, IFilePickerService files)
    {
        InitializeComponent();

        _viewModel = new SettingsViewModel(settings, locator, dialogs);
        _files = files;
        DataContext = _viewModel;
    }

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
