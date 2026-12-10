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
        : this(
            services.Settings, services.Locator, services.Dialogs, services.Files,
            services.UpdateState, services.Links, services.Updater, restartHandler: null)
    {
    }

    /// <summary>测试与替换依赖用；正式代码走 <see cref="SettingsPage(AppServices)"/>。</summary>
    public SettingsPage(
        SettingsCoordinator settings,
        ISteamLocator locator,
        IDialogService dialogs,
        IFilePickerService files,
        UpdateCoordinator updates,
        IUrlLauncher links,
        IUpdateInstaller installer,
        Func<StagedUpdate, Task<bool>>? restartHandler = null)
    {
        InitializeComponent();

        _viewModel = new SettingsViewModel(settings, locator, dialogs, updates, links, installer, restartHandler);
        _files = files;
        DataContext = _viewModel;
    }

    public SettingsViewModel ViewModel => _viewModel;

    /// <summary>
    /// 从侧栏「可更新」按钮跳过来时调用：在「关于」里显示一行引导，
    /// 并把卡片滚进视野、把焦点放到检查按钮上，让用户知道下一步点哪里。
    /// </summary>
    public void PromptUpdateCheck(string latestVersion)
    {
        _viewModel.UpdateCallout = $"检测到新版本 v{latestVersion}，点右侧「检查更新」查看详情并下载。";

        if (IsLoaded)
        {
            RevealAbout();
            return;
        }

        // 页面刚被导航进来时还没完成布局，等第一次 Loaded 再滚动。
        void OnFirstLoad(object sender, RoutedEventArgs e)
        {
            Loaded -= OnFirstLoad;
            RevealAbout();
        }

        Loaded += OnFirstLoad;
    }

    private void RevealAbout() =>
        // 排在布局之后执行：导航刚完成时 BringIntoView 找不到可滚动的高度。
        Dispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.ContextIdle,
            new Action(() =>
            {
                AboutCard.BringIntoView();
                CheckUpdateButton.Focus();
            }));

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
