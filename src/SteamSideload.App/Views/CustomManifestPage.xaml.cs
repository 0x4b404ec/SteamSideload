using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;

using SteamSideload.App.Infrastructure;
using SteamSideload.App.ViewModels;
using SteamSideload.Core.Services;

namespace SteamSideload.App.Views;

public partial class CustomManifestPage : Page
{
    /// <summary>NavigationView 用无参构造创建缓存页面；依赖从 <see cref="App.Services"/> 取。</summary>
    public CustomManifestPage()
        : this(App.Services)
    {
    }

    /// <summary>用户点「去设置」时触发；由 MainWindow 负责导航。</summary>
    public static event Action? NavigateToSettings;

    private readonly CustomManifestViewModel _viewModel;
    private bool _suppressPresetSelection;

    public CustomManifestPage(AppServices services)
        : this(
            services.Settings, services.Dialogs, services.Files, services.ClipboardService,
            services.Writer, services.Scanner, services.SteamGuard, services.SteamDb,
            services.Log, services.Clock)
    {
    }

    /// <summary>测试与替换依赖用；正式代码走 <see cref="CustomManifestPage(AppServices)"/>。</summary>
    public CustomManifestPage(
        SettingsCoordinator settings,
        IDialogService dialogs,
        IFilePickerService files,
        IClipboardService clipboard,
        IAppManifestWriter writer,
        ILibraryScanner scanner,
        ISteamProcessGuard steamGuard,
        ISteamDbClient steamDb,
        ILogSink log,
        TimeProvider clock)
    {
        InitializeComponent();

        _viewModel = new CustomManifestViewModel(
            settings, dialogs, files, clipboard, writer, scanner, steamGuard, steamDb, log, clock);
        DataContext = _viewModel;

        _viewModel.LoadSettings();
        PresetBox.SelectedItem = _viewModel.SelectedPreset;

        _viewModel.LogLines.CollectionChanged += OnLogLinesChanged;
        Unloaded += (_, _) => _viewModel.LogLines.CollectionChanged -= OnLogLinesChanged;
    }

    public CustomManifestViewModel ViewModel => _viewModel;

    private void GoSettings_Click(object sender, RoutedEventArgs e) =>
        NavigateToSettings?.Invoke();

    private void OnLogLinesChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        Dispatcher.BeginInvoke(new Action(() => LogScroll.ScrollToEnd()));

    private void Preset_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressPresetSelection)
            return;

        var target = PresetBox.SelectedItem as PresetItemViewModel;
        if (_viewModel.TrySwitchPreset(target))
            return;

        // 用户取消切换：把下拉框恢复到当前预设，并阻止事件重入。
        _suppressPresetSelection = true;
        PresetBox.SelectedItem = _viewModel.SelectedPreset;
        _suppressPresetSelection = false;
    }

    private void NewPreset_Click(object sender, RoutedEventArgs e) => _viewModel.NewPresetCommand.Execute(null);

    private void SaveAsPreset_Click(object sender, RoutedEventArgs e) => _viewModel.SaveAsPresetCommand.Execute(null);

    private void RenamePreset_Click(object sender, RoutedEventArgs e) => _viewModel.RenamePresetCommand.Execute(null);

    private void DeletePreset_Click(object sender, RoutedEventArgs e) => _viewModel.DeletePresetCommand.Execute(null);

    private void ClearLog_Click(object sender, RoutedEventArgs e) => _viewModel.LogLines.Clear();
}
