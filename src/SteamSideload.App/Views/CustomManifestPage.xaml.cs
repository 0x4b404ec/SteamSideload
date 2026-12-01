using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

using SteamSideload.App.ViewModels;

namespace SteamSideload.App.Views;

public partial class CustomManifestPage : Page
{
    /// <summary>用户点「去设置」时触发；由 MainWindow 负责导航。</summary>
    public static event Action? NavigateToSettings;

    private readonly CustomManifestViewModel _viewModel;

    /// <summary>页面实例由 MainWindow 创建并注入 VM（侧栏也需要同一份预设列表）。</summary>
    public CustomManifestPage(CustomManifestViewModel viewModel)
    {
        InitializeComponent();

        _viewModel = viewModel;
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
