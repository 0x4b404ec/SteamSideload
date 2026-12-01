using System.Windows;
using System.Windows.Controls;

namespace SteamSideload.App.Infrastructure;

public interface IDialogService
{
    void Info(string title, string message);

    bool Confirm(string title, string message, string primaryText = "确定", string closeText = "取消");

    /// <summary>弹出单行文本输入框；取消返回 null。</summary>
    string? Prompt(string title, string defaultText);
}

/// <summary>
/// 基于 WPF 原生对话框的实现。AdonisUI 的主题化 MessageBox 需要额外处理 owner，
/// v1 先用系统对话框保证任何 DPI/主题下都能正常显示。
/// </summary>
public sealed class DialogService : IDialogService
{
    public void Info(string title, string message) =>
        MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Information);

    public bool Confirm(string title, string message, string primaryText = "确定", string closeText = "取消")
    {
        // 这些确认框都通向"覆盖用户库里的真实文件"，默认焦点必须落在取消上（评审 I8）。
        var confirmed = false;

        var primary = new Button
        {
            Content = primaryText,
            MinWidth = 96,
            Margin = new Thickness(0, 0, 8, 0)
        };
        var close = new Button
        {
            Content = closeText,
            MinWidth = 96,
            IsDefault = true,
            IsCancel = true
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 16, 0, 0)
        };
        buttons.Children.Add(primary);
        buttons.Children.Add(close);

        var panel = new StackPanel { Margin = new Thickness(20), MaxWidth = 560 };
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(buttons);

        var window = new Window
        {
            Title = title,
            Content = panel,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = Application.Current?.MainWindow,
            ShowInTaskbar = false
        };

        primary.Click += (_, _) =>
        {
            confirmed = true;
            window.DialogResult = true;
        };

        return window.ShowDialog() == true && confirmed;
    }

    public string? Prompt(string title, string defaultText)
    {
        var input = new TextBox { Text = defaultText, Margin = new Thickness(0, 8, 0, 0), MinWidth = 280 };

        var ok = new Button { Content = "确定", IsDefault = true, Width = 80, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "取消", IsCancel = true, Width = 80 };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock { Text = "名称", FontWeight = FontWeights.Medium });
        panel.Children.Add(input);
        panel.Children.Add(buttons);

        var window = new Window
        {
            Title = title,
            Content = panel,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = Application.Current?.MainWindow,
            ShowInTaskbar = false
        };

        ok.Click += (_, _) => window.DialogResult = true;
        input.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };

        return window.ShowDialog() == true ? input.Text : null;
    }
}
