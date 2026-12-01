using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;

using SteamSideload.App.Infrastructure;
using SteamSideload.App.ViewModels;
using SteamSideload.Core.Services;

namespace SteamSideload.App.Views;

public partial class CustomManifestView : UserControl
{
    private readonly CustomManifestViewModel _viewModel;
    private bool _suppressPresetSelection;

    public CustomManifestView(AppServices services)
        : this(
            services.Store, services.Dialogs, services.Files, services.ClipboardService,
            services.Writer, services.Scanner, services.SteamGuard, services.SteamDb,
            services.Log, services.Clock)
    {
    }

    /// <summary>测试与替换依赖用；正式代码走 <see cref="CustomManifestView(AppServices)"/>。</summary>
    public CustomManifestView(
        IPresetStore store,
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
            store, dialogs, files, clipboard, writer, scanner, steamGuard, steamDb, log, clock);
        DataContext = _viewModel;

        _viewModel.LoadSettings(store.Load());
        PresetBox.SelectedItem = _viewModel.SelectedPreset;

        if (_viewModel.Log is LogSink sink)
        {
            sink.Lines.CollectionChanged += OnLogLinesChanged;
            Unloaded += (_, _) => sink.Lines.CollectionChanged -= OnLogLinesChanged;
        }
    }

    public CustomManifestViewModel ViewModel => _viewModel;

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

    private void ClearLog_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.Log is LogSink sink)
            sink.Lines.Clear();
    }
}
