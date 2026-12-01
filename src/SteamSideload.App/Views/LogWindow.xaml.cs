using System.Collections.Specialized;
using System.Windows;

using SteamSideload.Core.Services;

namespace SteamSideload.App.Views;

/// <summary>
/// 运行日志窗口：从右下角错误提示打开，展示本次会话的全部日志（含错误堆栈信息）。
/// 非模态，打开时不影响继续操作。
/// </summary>
public partial class LogWindow : Wpf.Ui.Controls.FluentWindow
{
    private readonly LogSink _log;

    public LogWindow(LogSink log)
    {
        _log = log;
        DataContext = log;
        InitializeComponent();

        _log.Lines.CollectionChanged += OnLinesChanged;
        Closed += (_, _) => _log.Lines.CollectionChanged -= OnLinesChanged;

        UpdateSummary();
    }

    private void OnLinesChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        Dispatcher.BeginInvoke(new Action(() =>
        {
            LogScroll.ScrollToEnd();
            UpdateSummary();
        }));

    private void UpdateSummary()
    {
        ErrorSummary.Text = _log.ErrorCount == 0
            ? $"共 {_log.Lines.Count} 行"
            : $"共 {_log.Lines.Count} 行，其中 {_log.ErrorCount} 条错误";
    }

    private void Clear_Click(object sender, RoutedEventArgs e) => _log.Clear();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
