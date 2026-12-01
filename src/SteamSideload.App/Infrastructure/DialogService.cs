using System.Windows;
using System.Windows.Controls;

// WPF UI 也有同名控件（TextBlock/Button/TextBox），这里显式区分，避免歧义。
using FluentWindow = Wpf.Ui.Controls.FluentWindow;
using UiButton = Wpf.Ui.Controls.Button;
using UiTextBox = Wpf.Ui.Controls.TextBox;
using UiTitleBar = Wpf.Ui.Controls.TitleBar;
using ControlAppearance = Wpf.Ui.Controls.ControlAppearance;
using WindowBackdropType = Wpf.Ui.Controls.WindowBackdropType;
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
/// 弹窗一律用 FluentWindow + WPF UI 控件，跟主窗口同一套外观：
/// 自带标题栏、Mica 背景、主题令牌配色，跟随系统深浅色。
/// 确认框与输入框的默认焦点都在"取消"上——这些确认通向覆盖用户真实文件。
/// </summary>
public sealed class DialogService : IDialogService
{
    public void Info(string title, string message)
    {
        var ok = new UiButton
        {
            Content = "确定",
            Appearance = ControlAppearance.Primary,
            MinWidth = 96,
            IsDefault = true,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        var body = new StackPanel { Margin = new Thickness(24, 20, 24, 24), MinWidth = 320 };
        body.Children.Add(Message(message));
        body.Children.Add(ok);

        var window = CreateWindow(title, body);
        ok.Click += (_, _) => window.DialogResult = true;
        window.ShowDialog();
    }

    public bool Confirm(string title, string message, string primaryText = "确定", string closeText = "取消")
    {
        var confirmed = false;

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

        var body = new StackPanel { Margin = new Thickness(24, 20, 24, 24), MinWidth = 320 };
        body.Children.Add(Message(message));
        body.Children.Add(buttons);

        var window = CreateWindow(title, body);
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

        var body = new StackPanel { Margin = new Thickness(24, 20, 24, 24), MinWidth = 320 };
        body.Children.Add(new TextBlock
        {
            Text = "名称",
            Foreground = (System.Windows.Media.Brush)Application.Current.Resources["TextFillColorPrimaryBrush"]
        });
        body.Children.Add(input);
        body.Children.Add(buttons);

        var window = CreateWindow(title, body);
        ok.Click += (_, _) => window.DialogResult = true;
        input.Loaded += (_, _) =>
        {
            input.Focus();
            input.SelectAll();
        };

        return window.ShowDialog() == true ? input.Text : null;
    }

    private static TextBlock Message(string text) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        MaxWidth = 560,
        Foreground = (System.Windows.Media.Brush)Application.Current.Resources["TextFillColorPrimaryBrush"]
    };

    /// <summary>弹窗外壳工厂。做成 internal 便于测试断言"弹窗用的是同一套外观"。</summary>
    internal static FluentWindow CreateWindow(string title, UIElement body)
    {
        var window = new FluentWindow
        {
            Title = title,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            WindowBackdropType = WindowBackdropType.Mica,
            ExtendsContentIntoTitleBar = true
        };

        // 构造出的第一个窗口会被 WPF 自动设为 Application.MainWindow；
        // 因此 Owner 必须在构造之后再设置，并且排除自身。
        var owner = Application.Current?.MainWindow;
        if (owner != null && !ReferenceEquals(owner, window))
            window.Owner = owner;

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var bar = new UiTitleBar
        {
            Title = title,
            ShowMinimize = false,
            ShowMaximize = false
        };
        Grid.SetRow(bar, 0);
        grid.Children.Add(bar);

        Grid.SetRow(body, 1);
        grid.Children.Add(body);

        window.Content = grid;
        return window;
    }
}
