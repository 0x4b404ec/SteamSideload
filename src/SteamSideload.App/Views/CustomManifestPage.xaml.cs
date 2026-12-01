using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

using SteamSideload.App.Infrastructure;
using SteamSideload.App.ViewModels;
using SteamSideload.Core.Services;

namespace SteamSideload.App.Views;

public partial class CustomManifestPage : Page
{
    /// <summary>用户点「去设置」时触发；由 MainWindow 负责导航。</summary>
    public static event Action? NavigateToSettings;

    private readonly CustomManifestViewModel _viewModel;
    private readonly IUrlLauncher _links;
    private readonly ISteamDbClient _steamDb;
    private readonly ISteamDbCache _cache;
    private readonly IDialogService _dialogs;

    /// <summary>页面实例由 MainWindow 创建并注入 VM（侧栏也需要同一份预设列表）。</summary>
    public CustomManifestPage(
        CustomManifestViewModel viewModel,
        IUrlLauncher links,
        ISteamDbClient steamDb,
        ISteamDbCache cache,
        IDialogService dialogs)
    {
        InitializeComponent();

        _viewModel = viewModel;
        _links = links;
        _steamDb = steamDb;
        _cache = cache;
        _dialogs = dialogs;
        DataContext = viewModel;

        // 每次打开/切换 manifest 都后台核对一次 SteamDB；只提示，不改表单。
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        Unloaded += (_, _) => _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        Loaded += (_, _) => Dispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.ContextIdle,
            new Action(ScrollToTop));
        _ = _viewModel.RefreshForPresetAsync();
    }

    public CustomManifestViewModel ViewModel => _viewModel;

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CustomManifestViewModel.SelectedPreset))
        {
            // 等表单加载完再核对：SelectedPreset 变化时表单还是上一个 manifest 的值，
            // 立刻核对会拿旧 AppID 去查，结果再套到新标签上。
            Dispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.Background,
                new Action(() =>
                {
                    _ = _viewModel.RefreshForPresetAsync();
                    ScrollToTop();
                }));
        }
        else if (e.PropertyName is nameof(CustomManifestViewModel.LastFetchedAt))
        {
            // 「更新」或自动核对写入新数据后，头图可能变了。
            _viewModel.RefreshHeaderImage();
        }
    }

    private void GoSettings_Click(object sender, RoutedEventArgs e) => NavigateToSettings?.Invoke();

    /// <summary>SteamDB 的 App 页面：用来核对 DepotID、buildid 与 manifest。</summary>
    private void OpenSteamDb_Click(object sender, RoutedEventArgs e)
    {
        var appId = _viewModel.AppId.Trim();
        if (appId.Length == 0)
            return;

        Open(SteamDbLinks.AppPage(appId));
    }

    /// <summary>
    /// 官网地址在 SteamDB 的 <c>extended.homepage</c> 里。优先用本地缓存（正常流程填完 AppID
    /// 就抓过一次），缓存是旧版本写的、没有这个字段时现场查一次；都拿不到就回落到 extended 页，
    /// 那里能看到 homepage 一行。
    /// </summary>
    private async void OpenHomepage_Click(object sender, RoutedEventArgs e)
    {
        var appId = _viewModel.AppId.Trim();
        if (appId.Length == 0)
            return;

        var homepage = _cache.TryGet(appId)?.Lookup.Homepage;
        if (string.IsNullOrWhiteSpace(homepage))
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                homepage = (await _steamDb.FetchByAppAsync(appId, cts.Token))?.Homepage;
            }
            catch
            {
                // 取不到就走回落页，不该因为一次查询失败让按钮点了没反应。
            }
        }

        Open(SteamDbLinks.HomepageOrExtended(appId, homepage));
    }

    private void Open(string url)
    {
        try
        {
            _links.Open(url);
        }
        catch (Exception ex)
        {
            _dialogs.Info("无法打开浏览器", $"{ex.Message}\n\n地址：{url}");
        }
    }

    /// <summary>
    /// 外层 NavigationView 提供滚动容器；切换 manifest 或首次显示时回到顶部，
    /// 避免上次的滚动位置 / 焦点自动滚动让头图只露出半截。
    /// </summary>
    private void ScrollToTop()
    {
        System.Windows.DependencyObject? node = this;
        while (node != null)
        {
            if (node is ScrollViewer viewer)
            {
                viewer.ScrollToTop();
                return;
            }

            node = System.Windows.Media.VisualTreeHelper.GetParent(node);
        }
    }

    // AppID 是唯一入口：失焦或回车即自动拉取，已查过的同一 AppID 不重复请求。
    private void AppId_LostFocus(object sender, RoutedEventArgs e) => TryLookup();

    private void AppId_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;

        e.Handled = true;
        TryLookup();
    }

    private void TryLookup()
    {
        if (_viewModel.NeedsAppLookup)
            _viewModel.FetchAppInfoCommand.Execute(null);
    }

    private void DepotBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // 选候选即同时改 DepotID 与该 depot 的 Manifest。
        if (DepotBox.SelectedItem is Core.Models.DepotCandidate candidate)
            _viewModel.ApplyDepot(candidate);
    }

    private void RenamePreset_Click(object sender, RoutedEventArgs e) => _viewModel.RenamePresetCommand.Execute(null);

    private void DeletePreset_Click(object sender, RoutedEventArgs e) => _viewModel.DeletePresetCommand.Execute(null);
}
