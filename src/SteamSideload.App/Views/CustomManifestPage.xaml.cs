using System.Collections.Specialized;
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

        _viewModel.LogLines.CollectionChanged += OnLogLinesChanged;
        Unloaded += (_, _) => _viewModel.LogLines.CollectionChanged -= OnLogLinesChanged;

        Loaded += (_, _) => Dispatcher.BeginInvoke(new Action(DumpLayout));
    }

    private void DumpLayout()
    {
        if (_viewModel.Log is not Core.Services.ILogSink log)
            return;

        log.Info($"[布局] pageHeight={ActualHeight:F0}");

        // 找最近的祖先 ScrollViewer，确认外层滚动容器是否真的有可滚动范围。
        DependencyObject? node = this;
        while (node != null)
        {
            if (node is ScrollViewer viewer)
            {
                log.Info($"[布局] scroller viewport={viewer.ViewportHeight:F0} extent={viewer.ExtentHeight:F0} scrollable={viewer.ScrollableHeight:F0} bars={viewer.VerticalScrollBarVisibility}");
                break;
            }

            node = System.Windows.Media.VisualTreeHelper.GetParent(node);
        }
    }

    public CustomManifestViewModel ViewModel => _viewModel;

    private void GoSettings_Click(object sender, RoutedEventArgs e) => NavigateToSettings?.Invoke();

    private void OnLogLinesChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        Dispatcher.BeginInvoke(new Action(() => LogScroll.ScrollToEnd()));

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

    private void ClearLog_Click(object sender, RoutedEventArgs e) => _viewModel.LogLines.Clear();
}
