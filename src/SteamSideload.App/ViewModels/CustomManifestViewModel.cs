using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using SteamSideload.App.Infrastructure;
using SteamSideload.Core.Models;
using SteamSideload.Core.Services;
using SteamSideload.Core.Validation;

namespace SteamSideload.App.ViewModels;

/// <summary>
/// 自定义 Manifest 页：表单、预设管理与生成编排。
/// 表单是选中预设的编辑副本；脏状态由"表单 vs 预设"逐字段比较得出，
/// 不维护额外的 flag，避免撤销输入后状态失真。
/// </summary>
public sealed partial class CustomManifestViewModel : ObservableObject
{
    private static readonly string[] FormPropertyNames =
    [
        nameof(AppId), nameof(DepotId), nameof(BuildId), nameof(Manifest),
        nameof(DisplayName), nameof(InstallDir), nameof(GameExecutablePath),
        nameof(LauncherExecutablePath), nameof(LaunchArguments),
        nameof(PlaceholderFileName), nameof(Language), nameof(TargetLibraryPath)
    ];

    private readonly IPresetStore _store;
    private readonly IDialogService _dialogs;
    private readonly IFilePickerService _files;
    private readonly IClipboardService _clipboard;
    private readonly IAppManifestWriter _writer;
    private readonly ILibraryScanner _scanner;
    private readonly ISteamProcessGuard _steamGuard;
    private readonly ISteamDbClient _steamDb;
    private readonly ILogSink _log;
    private readonly TimeProvider _clock;

    private AppSettings _settings = new();

    [ObservableProperty] private string _appId = "";
    [ObservableProperty] private string _depotId = "";
    [ObservableProperty] private string _buildId = "";
    [ObservableProperty] private string _manifest = "";
    [ObservableProperty] private string _displayName = "";
    [ObservableProperty] private string _installDir = "";
    [ObservableProperty] private string _gameExecutablePath = "";
    [ObservableProperty] private string _launcherExecutablePath = "";
    [ObservableProperty] private string _launchArguments = "";
    [ObservableProperty] private string _placeholderFileName = "";
    [ObservableProperty] private string _language = "schinese";
    [ObservableProperty] private string _targetLibraryPath = "";

    private PresetItemViewModel? _selectedPreset;
    private bool _suppressRecalculate;

    public CustomManifestViewModel(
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
        _store = store;
        _dialogs = dialogs;
        _files = files;
        _clipboard = clipboard;
        _writer = writer;
        _scanner = scanner;
        _steamGuard = steamGuard;
        _steamDb = steamDb;
        _log = log;
        _clock = clock;

        Recalculate();
    }

    public ObservableCollection<PresetItemViewModel> Presets { get; } = new();

    public ILogSink Log => _log;

    /// <summary>切换预设必须走 <see cref="TrySwitchPreset"/>，这里只用于绑定选中项。</summary>
    public PresetItemViewModel? SelectedPreset
    {
        get => _selectedPreset;
        set => SetProperty(ref _selectedPreset, value);
    }

    /// <summary>表单与当前预设是否有差异。</summary>
    public bool IsDirty { get; private set; }

    /// <summary>字段级错误（键为属性名），界面在对应输入框下方显示。</summary>
    public Dictionary<string, string> FieldErrors { get; } = new();

    /// <summary>
    /// 只包含"用户已经碰过"的字段错误。空表单刚打开时不显示满屏红字，
    /// 但 <see cref="FieldErrors"/> 与 <see cref="CanGenerate"/> 始终按完整校验计算。
    /// </summary>
    public Dictionary<string, string> VisibleFieldErrors { get; } = new();

    private readonly HashSet<string> _touchedFields = new();

    public bool CanGenerate { get; private set; }

    public bool HasGlobalConfig => !string.IsNullOrWhiteSpace(_settings.SteamInstallPath)
                                   && !string.IsNullOrWhiteSpace(_settings.DefaultLibraryPath)
                                   && !string.IsNullOrWhiteSpace(_settings.SteamId64);

    /// <summary>本预设将写入的库；预设覆盖为空时回落到全局默认库。</summary>
    public string ResolvedLibraryPath =>
        string.IsNullOrWhiteSpace(TargetLibraryPath) ? _settings.DefaultLibraryPath : TargetLibraryPath;

    public void LoadSettings(AppSettings settings)
    {
        _settings = settings;

        if (_settings.Presets.Count == 0)
            _settings.Presets.Add(new CustomManifestPreset { Name = "默认" });

        _suppressRecalculate = true;
        Presets.Clear();
        foreach (var preset in _settings.Presets)
            Presets.Add(new PresetItemViewModel(preset));

        var index = Presets.ToList().FindIndex(p =>
            string.Equals(p.Name, _settings.CurrentPresetName, StringComparison.OrdinalIgnoreCase));
        SelectedPreset = Presets[index >= 0 ? index : 0];
        LoadForm(SelectedPreset.Model);
        _suppressRecalculate = false;

        Recalculate();
    }

    /// <summary>
    /// 切换预设。表单有未保存改动时先确认；用户取消则保持原选中项并返回 false。
    /// </summary>
    public bool TrySwitchPreset(PresetItemViewModel? target)
    {
        if (target == null || ReferenceEquals(target, SelectedPreset))
            return true;

        if (IsDirty && !_dialogs.Confirm("放弃未保存的改动？",
                "当前表单存在未保存的改动，切换预设会丢失这些改动。是否继续？", "放弃并切换", "取消"))
            return false;

        SelectedPreset = target;
        LoadForm(target.Model);
        OnPropertyChanged(nameof(ResolvedLibraryPath));
        return true;
    }

    // ── 预设增删改 ────────────────────────────────────────────────────────────

    [RelayCommand]
    private void NewPreset()
    {
        var name = AskPresetName("新建预设", "");
        if (name == null)
            return;

        var preset = new CustomManifestPreset { Name = name };
        _settings.Presets.Add(preset);
        Presets.Add(new PresetItemViewModel(preset));
        SelectedPreset = Presets[^1];
        LoadForm(preset);
        PersistSettings();
        _log.Info($"[预设] 新建：{name}");
    }

    [RelayCommand]
    private void SaveAsPreset()
    {
        var name = AskPresetName("另存为新预设", "");
        if (name == null)
            return;

        var preset = FormAsPreset();
        preset.Name = name;
        _settings.Presets.Add(preset);
        Presets.Add(new PresetItemViewModel(preset));
        SelectedPreset = Presets[^1];
        PersistSettings();
        _log.Info($"[预设] 另存为：{name}");
    }

    [RelayCommand]
    private void RenamePreset()
    {
        if (SelectedPreset == null)
            return;

        var oldName = SelectedPreset.Name;
        var name = AskPresetName("重命名预设", oldName, oldName);
        if (name == null)
            return;

        SelectedPreset.Rename(name);
        PersistSettings();
        _log.Info($"[预设] 重命名：{oldName} → {name}");
    }

    [RelayCommand]
    private void DeletePreset()
    {
        if (SelectedPreset == null)
            return;

        if (!_dialogs.Confirm("删除预设", $"确定要删除预设「{SelectedPreset.Name}」吗？此操作不可撤销。", "删除", "取消"))
            return;

        var removed = SelectedPreset;
        _settings.Presets.Remove(removed.Model);
        Presets.Remove(removed);

        if (Presets.Count == 0)
        {
            // 永远保留至少一条预设，否则表单没有落点。
            var fallback = new CustomManifestPreset { Name = "默认" };
            _settings.Presets.Add(fallback);
            Presets.Add(new PresetItemViewModel(fallback));
        }

        SelectedPreset = Presets[0];
        LoadForm(SelectedPreset.Model);
        PersistSettings();
        _log.Info($"[预设] 删除：{removed.Name}");
    }

    [RelayCommand]
    private void SaveCurrent()
    {
        WriteFormIntoSelectedPreset();
        PersistSettings();
        _log.Info("[预设] 已保存当前配置");
        _dialogs.Info("已保存", "当前配置已保存，下次打开自动恢复。");
    }

    // ── 基础动作（Task 17 补充 SteamDB 与启动器） ──────────────────────────────

    [RelayCommand]
    private void BrowseGameExecutable()
    {
        var path = _files.PickExecutable("选择游戏可执行文件");
        if (path != null)
            GameExecutablePath = path;
    }

    [RelayCommand]
    private void BrowseLauncherExecutable()
    {
        var path = _files.PickExecutable("选择游戏启动器");
        if (path != null)
            LauncherExecutablePath = path;
    }

    // ── 表单/预设同步 ─────────────────────────────────────────────────────────

    private void LoadForm(CustomManifestPreset preset)
    {
        _suppressRecalculate = true;
        _touchedFields.Clear();

        AppId = preset.AppId;
        DepotId = preset.DepotId;
        BuildId = preset.BuildId;
        Manifest = preset.Manifest;
        DisplayName = preset.GameDisplayName;
        InstallDir = preset.InstallDir;
        GameExecutablePath = preset.GameExecutablePath;
        LauncherExecutablePath = preset.LauncherExecutablePath;
        LaunchArguments = preset.LaunchArguments;
        PlaceholderFileName = preset.PlaceholderFileName;
        Language = string.IsNullOrWhiteSpace(preset.Language) ? "schinese" : preset.Language;
        TargetLibraryPath = preset.TargetLibraryPath;

        _suppressRecalculate = false;
        Recalculate();
    }

    private CustomManifestPreset FormAsPreset() => new()
    {
        Name = SelectedPreset?.Name ?? "默认",
        AppId = AppId.Trim(),
        DepotId = DepotId.Trim(),
        BuildId = BuildId.Trim(),
        Manifest = Manifest.Trim(),
        GameDisplayName = DisplayName.Trim(),
        InstallDir = InstallDir.Trim(),
        GameExecutablePath = GameExecutablePath.Trim(),
        LauncherExecutablePath = LauncherExecutablePath.Trim(),
        LaunchArguments = LaunchArguments.Trim(),
        PlaceholderFileName = PlaceholderFileName.Trim(),
        Language = string.IsNullOrWhiteSpace(Language) ? "schinese" : Language,
        TargetLibraryPath = TargetLibraryPath.Trim(),
        UpdatedAt = _clock.GetLocalNow(),
    };

    private void WriteFormIntoSelectedPreset()
    {
        if (SelectedPreset == null)
            return;

        var model = SelectedPreset.Model;
        var form = FormAsPreset();

        model.AppId = form.AppId;
        model.DepotId = form.DepotId;
        model.BuildId = form.BuildId;
        model.Manifest = form.Manifest;
        model.GameDisplayName = form.GameDisplayName;
        model.InstallDir = form.InstallDir;
        model.GameExecutablePath = form.GameExecutablePath;
        model.LauncherExecutablePath = form.LauncherExecutablePath;
        model.LaunchArguments = form.LaunchArguments;
        model.PlaceholderFileName = form.PlaceholderFileName;
        model.Language = form.Language;
        model.TargetLibraryPath = form.TargetLibraryPath;
        model.UpdatedAt = form.UpdatedAt;

        Recalculate();
    }

    private void PersistSettings()
    {
        _settings.Presets = Presets.Select(p => p.Model).ToList();
        _settings.CurrentPresetName = SelectedPreset?.Name ?? "";
        _store.Save(_settings);
    }

    private string? AskPresetName(string title, string defaultText, string? excludeName = null)
    {
        var name = _dialogs.Prompt(title, defaultText)?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            _dialogs.Info("名称无效", "预设名称不能为空。");
            return null;
        }

        var duplicate = Presets.Any(p =>
            !(excludeName != null && string.Equals(p.Name, excludeName, StringComparison.OrdinalIgnoreCase))
            && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

        if (duplicate)
        {
            _dialogs.Info("名称重复", $"已存在同名预设「{name}」，请换一个名称。");
            return null;
        }

        return name;
    }

    // ── 校验 ─────────────────────────────────────────────────────────────────

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);

        if (!_suppressRecalculate && e.PropertyName != null && FormPropertyNames.Contains(e.PropertyName))
        {
            _touchedFields.Add(e.PropertyName);
            Recalculate();
        }
    }

    private void Recalculate()
    {
        UpdateFieldErrors();
        IsDirty = SelectedPreset != null && !FormEquals(SelectedPreset.Model);
        CanGenerate = FieldErrors.Count == 0 && HasGlobalConfig;

        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(CanGenerate));
        OnPropertyChanged(nameof(HasGlobalConfig));
        OnPropertyChanged(nameof(ResolvedLibraryPath));
    }

    private bool FormEquals(CustomManifestPreset model) =>
        model.AppId == AppId.Trim()
        && model.DepotId == DepotId.Trim()
        && model.BuildId == BuildId.Trim()
        && model.Manifest == Manifest.Trim()
        && model.GameDisplayName == DisplayName.Trim()
        && model.InstallDir == InstallDir.Trim()
        && model.GameExecutablePath == GameExecutablePath.Trim()
        && model.LauncherExecutablePath == LauncherExecutablePath.Trim()
        && model.LaunchArguments == LaunchArguments.Trim()
        && model.PlaceholderFileName == PlaceholderFileName.Trim()
        && model.Language == (string.IsNullOrWhiteSpace(Language) ? "schinese" : Language)
        && model.TargetLibraryPath == TargetLibraryPath.Trim();

    private void UpdateFieldErrors()
    {
        FieldErrors.Clear();

        if (string.IsNullOrWhiteSpace(AppId))
            FieldErrors[nameof(AppId)] = "请填写 AppID。";
        else if (!IsDigits(AppId))
            FieldErrors[nameof(AppId)] = "AppID 必须为数字。";

        if (string.IsNullOrWhiteSpace(DepotId))
            FieldErrors[nameof(DepotId)] = "请填写 DepotID。";
        else if (!IsDigits(DepotId))
            FieldErrors[nameof(DepotId)] = "DepotID 必须为数字。";

        if (string.IsNullOrWhiteSpace(DisplayName))
            FieldErrors[nameof(DisplayName)] = "请填写显示名称（Steam 库里看到的名字）。";

        if (string.IsNullOrWhiteSpace(InstallDir))
            FieldErrors[nameof(InstallDir)] = "请填写安装目录名（common 下的文件夹名）。";
        else if (InstallDir.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            FieldErrors[nameof(InstallDir)] = "安装目录名不能包含 \\ / : * ? \" < > | 等字符。";

        if (string.IsNullOrWhiteSpace(BuildId))
            FieldErrors[nameof(BuildId)] = "请填写 BuildID（可用「从 SteamDB 获取」）。";
        else if (!IsDigits(BuildId))
            FieldErrors[nameof(BuildId)] = "BuildID 必须为数字。";

        if (string.IsNullOrWhiteSpace(Manifest))
            FieldErrors[nameof(Manifest)] = "请填写 Manifest（可用「从 SteamDB 获取」）。";
        else if (!IsDigits(Manifest))
            FieldErrors[nameof(Manifest)] = "Manifest 必须为数字。";

        // 占位名留空表示"用 <显示名>.exe"，由生成流程兜底，因此这里只在填写时校验。
        if (!string.IsNullOrWhiteSpace(PlaceholderFileName)
            && !PlaceholderNameValidator.TryNormalize(PlaceholderFileName, out _, out var nameError))
            FieldErrors[nameof(PlaceholderFileName)] = nameError;

        VisibleFieldErrors.Clear();
        foreach (var (field, error) in FieldErrors)
        {
            if (_touchedFields.Contains(field))
                VisibleFieldErrors[field] = error;
        }

        OnPropertyChanged(nameof(FieldErrors));
        OnPropertyChanged(nameof(VisibleFieldErrors));
    }

    private static bool IsDigits(string value) => value.Trim().All(char.IsDigit);
}
