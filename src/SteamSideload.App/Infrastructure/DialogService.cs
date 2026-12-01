using System.Windows;
using System.Windows.Controls;

// WPF UI 也有同名控件（TextBlock/Button/TextBox），这里显式区分，避免歧义。
using FluentWindow = Wpf.Ui.Controls.FluentWindow;
using UiButton = Wpf.Ui.Controls.Button;
using UiTextBox = Wpf.Ui.Controls.TextBox;
using ControlAppearance = Wpf.Ui.Controls.ControlAppearance;
using TextBlock = System.Windows.Controls.TextBlock;

namespace SteamSideload.App.Infrastructure;

public interface IDialogService
{
    void Info(string title, string message);

    bool Confirm(string title, string message, string primaryText = "确定", string closeText = "取消");

    /// <summary>弹出单行文本输入框；取消返回 null。</summary>
    string? Prompt(string title, string defaultText);
}

/// <summary>
/// 基于 WPF UI 的对话框实现。确认框与输入框都是 FluentWindow，
/// 且默认焦点落在「取消」上——这些确认通向覆盖用户真实文件，回车不能等于同意。
/// </summary>
public sealed class DialogService : IDialogService
{
    public void Info(string title, string message)
    {
        var body = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 560 };
        var ok = new UiButton
        {
            Content = "确定",
            Appearance = ControlAppearance.Primary,
            IsDefault = true,
            MinWidth = 96,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        var panel = new StackPanel { Margin = new Thickness(24), MinWidth = 320 };
        panel.Children.Add(body);
        panel.Children.Add(ok);

        var window = CreateWindow(title, panel);
        ok.Click += (_, _) => window.DialogResult = true;
        window.ShowDialog();
    }

    public bool Confirm(string title, string message, string primaryText = "确定", string closeText = "取消")
    {
        var confirmed = false;

        var body = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 560 };

        var primary = new UiButton
        {
            Content = primaryText,
            Appearance = ControlAppearance.Danger,
            MinWidth = 110,
            Margin = new Thickness(0, 0, 8, 0)
        };

        var close = new UiButton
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
            Margin = new Thickness(0, 20, 0, 0)
        };
        buttons.Children.Add(primary);
        buttons.Children.Add(close);

        var panel = new StackPanel { Margin = new Thickness(24), MinWidth = 320 };
        panel.Children.Add(body);
        panel.Children.Add(buttons);

        var window = CreateWindow(title, panel);
        primary.Click += (_, _) =>
        {
            confirmed = true;
            window.DialogResult = true;
        };

        return window.ShowDialog() == true && confirmed;
    }

    public string? Prompt(string title, string defaultText)
    {
        var input = new UiTextBox
        {
            Text = defaultText,
            Margin = new Thickness(0, 8, 0, 0),
            MinWidth = 300
        };

        var ok = new UiButton
        {
            Content = "确定",
            Appearance = ControlAppearance.Primary,
            MinWidth = 96,
            IsDefault = true,
            Margin = new Thickness(0, 0, 8, 0)
        };

        var cancel = new UiButton
        {
            Content = "取消",
            MinWidth = 96,
            IsCancel = true
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 20, 0, 0)
        };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var panel = new StackPanel { Margin = new Thickness(24), MinWidth = 320 };
        panel.Children.Add(new TextBlock { Text = "名称" });
        panel.Children.Add(input);
        panel.Children.Add(buttons);

        var window = CreateWindow(title, panel);
        ok.Click += (_, _) => window.DialogResult = true;
        input.Loaded += (_, _) =>
        {
            input.Focus();
            input.SelectAll();
        };

        return window.ShowDialog() == true ? input.Text : null;
    }

    private static FluentWindow CreateWindow(string title, UIElement content) => new()
    {
        Title = title,
        Content = content,
        SizeToContent = SizeToContent.WidthAndHeight,
        ResizeMode = ResizeMode.NoResize,
        WindowStartupLocation = WindowStartupLocation.CenterOwner,
        Owner = Application.Current?.MainWindow,
        ShowInTaskbar = false
    };
}
