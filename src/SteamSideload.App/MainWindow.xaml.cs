using System.Windows;
using System.Windows.Controls;

using Wpf.Ui.Abstractions;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

using SteamSideload.App.Infrastructure;
using SteamSideload.App.ViewModels;
using SteamSideload.App.Views;
using SteamSideload.Core.Services;

namespace SteamSideload.App;

/// <summary>
/// 外壳：侧栏是 manifest 列表（不是固定页签），设置固定在左下角，版本号在最底部。
/// 页面实例由 <see cref="CachedPageProvider"/> 复用，切换预设不会重建表单。
/// </summary>
public partial class MainWindow : FluentWindow
{
    private readonly CustomManifestViewModel _manifestViewModel;
    private readonly CustomManifestPage _manifestPage;
    private readonly SettingsPage _settingsPage;
    private readonly CachedPageProvider _pages;
    private readonly UpdateCoordinator _updateState;
    private readonly IDialogService _dialogs;
    private readonly IUpdateInstaller _updater;

    private NavigationViewItem? _settingsItem;
    private readonly Wpf.Ui.NavigationService _navigation;
    private readonly LogSink? _logSink;
    private LogWindow? _logWindow;
    private Type? _currentPageType;
    private bool _suppressPresetSelection;

    public MainWindow(AppServices services)
    {
        _dialogs = services.Dialogs;
        _updater = services.Updater;

        _manifestViewModel = new CustomManifestViewModel(
            services.Settings, services.Dialogs, services.Files, services.ClipboardService,
            services.Writer, services.Scanner, services.SteamGuard, services.SteamDb,
            services.Cache, services.Icons, services.Log, services.Clock);
        _manifestViewModel.LoadSettings();

        _manifestPage = new CustomManifestPage(
            _manifestViewModel, services.Links, services.SteamDb, services.Cache, services.Dialogs);
        _settingsPage = new SettingsPage(
            services.Settings, services.Locator, services.Dialogs, services.Files,
            services.UpdateState, services.Links, services.Updater, RestartForUpdateAsync);
        _pages = new CachedPageProvider()
            .Add(typeof(CustomManifestPage), _manifestPage)
            .Add(typeof(SettingsPage), _settingsPage);

        InitializeComponent();

        var version = typeof(App).Assembly.GetName().Version?.ToString(3) ?? "0.1.0";
        VersionText.Text = $"v{version} · .NET 8";

        ApplyTitleBarIcon();

        _logSink = services.Log as LogSink;
        if (_logSink != null)
        {
            _logSink.ErrorAdded += (_, _) => Dispatcher.Invoke(RefreshErrorIndicator);
            _logSink.Cleared += (_, _) => Dispatcher.Invoke(RefreshErrorIndicator);
        }

        // 启动阶段（配置损坏、目录不可写）就可能已经报过错，这里补一次初始状态。
        RefreshErrorIndicator();

        // 更新入口与设置页共享同一个协调器：任一处查到新版本，侧栏都会亮起来。
        _updateState = services.UpdateState;
        _updateState.Changed += (_, _) => Dispatcher.Invoke(RefreshUpdateIndicator);
        RefreshUpdateIndicator();

        RootNavigation.SetPageProviderService(_pages);
        _navigation = new Wpf.Ui.NavigationService(_pages);
        _navigation.SetNavigationControl(RootNavigation);
        RootNavigation.FooterMenuItems.Add(BuildSettingsItem());

        _manifestViewModel.Presets.CollectionChanged += (_, _) => RebuildSidebar();
        _manifestViewModel.PropertyChanged += OnViewModelPropertyChanged;
        _manifestViewModel.IconAvailable += OnIconAvailable;
        CustomManifestPage.NavigateToSettings += () => NavigateTo(typeof(SettingsPage));

        RebuildSidebar();
        Loaded += (_, _) =>
        {
            NavigateTo(typeof(CustomManifestPage));
            _ = CheckForUpdateOnStartupAsync();
        };
    }

    /// <summary>
    /// 启动时静默查一次更新：有新版本才在侧栏露出入口。
    /// 没网、超时、GitHub 报错都当没发生——启动不该被一次网络请求打扰。
    /// </summary>
    private async Task CheckForUpdateOnStartupAsync()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await _updateState.CheckSilentlyAsync(cts.Token);
    }

    /// <summary>侧栏底部的更新入口：只在确认有新版本时显示。</summary>
    private void RefreshUpdateIndicator()
    {
        var hasUpdate = _updateState.HasUpdate;
        UpdateButton.Visibility = hasUpdate ? Visibility.Visible : Visibility.Collapsed;
        UpdateButtonText.Text = hasUpdate ? $"v{_updateState.LatestVersion} 可更新" : "";
    }

    private void UpdateAvailable_Click(object sender, RoutedEventArgs e)
    {
        // 不在侧栏直接检查，而是把人带到「关于」：那里有完整说明和下载入口。
        NavigateTo(typeof(SettingsPage));
        _settingsPage.PromptUpdateCheck(_updateState.LatestVersion ?? "");
    }

    /// <summary>
    /// 更新包已下载并校验通过，由这里决定能不能立刻重启：
    /// 先把未保存的表单改动处理掉，再拉起更新器并退出。
    /// 返回 false 表示用户取消，此时目标目录还没有被改动，可以安全地继续用。
    /// </summary>
    private async Task<bool> RestartForUpdateAsync(StagedUpdate staged)
    {
        if (_manifestViewModel.IsDirty)
        {
            var save = _dialogs.Confirm(
                "有未保存的改动",
                "更新会重启程序，当前 manifest 的改动还没保存。\n\n先保存吗？",
                "保存并更新",
                "不保存");

            if (save)
            {
                _manifestViewModel.SaveCurrentCommand.Execute(null);

                // 保存失败（校验不过或目录不可写）时不要继续，否则改动会丢。
                if (_manifestViewModel.IsDirty)
                    return false;
            }
            else if (!_dialogs.Confirm(
                         "确认放弃改动？",
                         "不保存的话，这次修改会在重启后丢失。",
                         "放弃改动并更新",
                         "取消更新"))
            {
                return false;
            }
        }

        // 更新器跑在暂存区，这里退出后它才会开始覆盖文件。
        _updater.LaunchUpdater(staged, AppContext.BaseDirectory, Environment.ProcessId);
        Application.Current.Shutdown();
        return true;
    }

    /// <summary>标题栏左侧的小图标（与任务栏图标同源，用头部裁剪版避免糊）。</summary>
    private void ApplyTitleBarIcon()
    {
        try
        {
            var bitmap = new System.Windows.Media.Imaging.BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri("pack://application:,,,/SteamSideload;component/Assets/app-titlebar.png");
            bitmap.EndInit();
            bitmap.Freeze();

            AppTitleBar.Icon = new ImageIcon
            {
                Source = bitmap,
                Width = 16,
                Height = 16
            };
        }
        catch
        {
            // 图标缺失不影响功能，标题栏保持纯文字即可。
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // 跟随系统深浅色，并把窗口背景设成 Mica（Win10 自动降级为纯色）。
        SystemThemeWatcher.Watch(this);
    }

    private NavigationViewItem BuildSettingsItem()
    {
        _settingsItem = new NavigationViewItem
        {
            Content = "设置",
            Icon = new SymbolIcon { Symbol = SymbolRegular.Settings24 }
        };

        // 自己处理导航：与预设项走同一条路径，避免依赖 NavigationView 的内建跳转。
        _settingsItem.Click += (_, _) => NavigateTo(typeof(SettingsPage));

        return _settingsItem;
    }

    /// <summary>侧栏 = manifest 列表；名字变化或增删都重建，选中态跟随 VM。</summary>
    private void RebuildSidebar()
    {
        _suppressPresetSelection = true;

        RootNavigation.MenuItems.Clear();
        foreach (var preset in _manifestViewModel.Presets)
            RootNavigation.MenuItems.Add(BuildManifestItem(preset));

        SetActiveItem(FindItem(_manifestViewModel.SelectedPreset));
        _suppressPresetSelection = false;
    }

    /// <summary>侧栏图标尺寸：与文本行高对齐（16px），避免游戏图标按原始尺寸撑大。</summary>
    private const int SidebarIconSize = 16;

    private NavigationViewItem BuildManifestItem(PresetItemViewModel preset)
    {
        var item = new NavigationViewItem
        {
            Content = preset.Name,
            Tag = preset,
            Icon = new SymbolIcon
            {
                Symbol = SymbolRegular.DocumentText24,
                FontSize = SidebarIconSize,
                Width = SidebarIconSize,
                Height = SidebarIconSize
            }
        };

        item.Click += (_, _) => SelectPreset(preset);
        _ = ApplyIconAsync(item, preset);
        return item;
    }

    /// <summary>有缓存的游戏图标就换成它，取不到保留默认文档图标。</summary>
    private async Task ApplyIconAsync(NavigationViewItem item, PresetItemViewModel preset)
    {
        var appId = preset.Model.AppId;
        if (string.IsNullOrWhiteSpace(appId))
            return;

        string? path;
        try
        {
            path = await _manifestViewModel.GetIconPathAsync(appId);
        }
        catch
        {
            return;
        }

        if (path != null)
            await Dispatcher.InvokeAsync(() => SetItemIcon(item, path));
    }

    private static void SetItemIcon(NavigationViewItem item, string path)
    {
        try
        {
            var bitmap = new System.Windows.Media.Imaging.BitmapImage();
            bitmap.BeginInit();
            // 只解码到 2 倍显示尺寸，省内存；显示尺寸由 Width/Height 卡住。
            bitmap.DecodePixelWidth = SidebarIconSize * 2;
            bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(path, UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();

            item.Icon = new ImageIcon
            {
                Source = bitmap,
                Width = SidebarIconSize,
                Height = SidebarIconSize,
                VerticalAlignment = VerticalAlignment.Center
            };
        }
        catch
        {
            // 图片损坏时保持默认图标即可。
        }
    }

    private void OnIconAvailable(string appId, string path)
    {
        Dispatcher.Invoke(() =>
        {
            foreach (var item in RootNavigation.MenuItems.OfType<NavigationViewItem>())
            {
                if (item.Tag is PresetItemViewModel preset
                    && string.Equals(preset.Model.AppId.Trim(), appId, StringComparison.Ordinal))
                {
                    SetItemIcon(item, path);
                    break;
                }
            }
        });
    }

    private NavigationViewItem? FindItem(PresetItemViewModel? preset) =>
        preset == null
            ? null
            : RootNavigation.MenuItems.OfType<NavigationViewItem>()
                .FirstOrDefault(i => ReferenceEquals(i.Tag, preset));

    /// <summary>SelectedItem 没有公开 setter，用 IsActive 控制选中态。</summary>
    private void SetActiveItem(NavigationViewItem? active)
    {
        foreach (var item in RootNavigation.MenuItems.OfType<NavigationViewItem>())
            item.IsActive = ReferenceEquals(item, active);

        if (_settingsItem != null)
            _settingsItem.IsActive = ReferenceEquals(_settingsItem, active);
    }

    private void SelectPreset(PresetItemViewModel preset)
    {
        if (_suppressPresetSelection)
            return;

        if (!_manifestViewModel.TrySwitchPreset(preset))
        {
            // 用户取消了「放弃未保存改动」，把侧栏选中态退回当前预设。
            _suppressPresetSelection = true;
            SetActiveItem(FindItem(_manifestViewModel.SelectedPreset));
            _suppressPresetSelection = false;
            return;
        }

        NavigateTo(typeof(CustomManifestPage));
    }

    private void AddManifest_Click(object sender, RoutedEventArgs e)
    {
        var preset = _manifestViewModel.CreatePreset();
        RebuildSidebar();
        SetActiveItem(FindItem(preset));
        NavigateTo(typeof(CustomManifestPage));
    }

    private void NavigateTo(Type pageType)
    {
        if (_currentPageType == pageType)
        {
            // 同一个页面不重复导航，避免滚动位置与输入焦点被重置。
            SetActiveItem(pageType == typeof(CustomManifestPage)
                ? FindItem(_manifestViewModel.SelectedPreset)
                : _settingsItem);
            return;
        }

        _currentPageType = pageType;
        _navigation.Navigate(pageType);
        SetActiveItem(pageType == typeof(CustomManifestPage)
            ? FindItem(_manifestViewModel.SelectedPreset)
            : _settingsItem);
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        // 重命名或删除后，侧栏文字与选中态要跟着变。
        if (e.PropertyName is nameof(CustomManifestViewModel.SelectedPreset))
            RebuildSidebar();
    }

    /// <summary>错误入口只在出现 ERROR 时显示，并带上条数。</summary>
    private void RefreshErrorIndicator()
    {
        var count = _logSink?.ErrorCount ?? 0;
        ErrorButton.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ErrorCountText.Text = count > 0 ? count.ToString() : "";
    }

    private void ShowLog_Click(object sender, RoutedEventArgs e)
    {
        if (_logSink == null)
            return;

        if (_logWindow != null)
        {
            _logWindow.Activate();
            return;
        }

        _logWindow = new LogWindow(_logSink) { Owner = this };
        _logWindow.Closed += (_, _) => _logWindow = null;
        _logWindow.Show();
    }

    /// <summary>按类型返回预先创建好的页面实例，保证切页不丢状态。</summary>
    private sealed class CachedPageProvider : INavigationViewPageProvider
    {
        private readonly Dictionary<Type, object> _pages = new();

        public CachedPageProvider Add(Type pageType, object page)
        {
            _pages[pageType] = page;
            return this;
        }

        public object? GetPage(Type pageType)
        {
            var page = _pages.TryGetValue(pageType, out var found) ? found : null;
            return page;
        }
    }
}
