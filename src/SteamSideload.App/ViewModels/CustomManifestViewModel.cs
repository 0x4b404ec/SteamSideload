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

    private readonly SettingsCoordinator _settingsSource;
    private readonly IDialogService _dialogs;
    private readonly IFilePickerService _files;
    private readonly IClipboardService _clipboard;
    private readonly IAppManifestWriter _writer;
    private readonly ILibraryScanner _scanner;
    private readonly ISteamProcessGuard _steamGuard;
    private readonly ISteamDbClient _steamDb;
    private readonly ISteamDbCache _cache;
    private readonly IGameIconCache _icons;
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
    private bool _isGenerating;

    public CustomManifestViewModel(
        SettingsCoordinator settings,
        IDialogService dialogs,
        IFilePickerService files,
        IClipboardService clipboard,
        IAppManifestWriter writer,
        ILibraryScanner scanner,
        ISteamProcessGuard steamGuard,
        ISteamDbClient steamDb,
        ISteamDbCache cache,
        IGameIconCache icons,
        ILogSink log,
        TimeProvider clock)
    {
        _settingsSource = settings;
        _dialogs = dialogs;
        _files = files;
        _clipboard = clipboard;
        _writer = writer;
        _scanner = scanner;
        _steamGuard = steamGuard;
        _steamDb = steamDb;
        _cache = cache;
        _icons = icons;
        _log = log;
        _clock = clock;

        // 设置页保存后立即同步：否则本次会话内全局配置永远是启动时的旧快照（评审 C1）。
        _settingsSource.Changed += OnSettingsChanged;

        if (log is LogSink sink)
        {
            LogLines = sink.Lines;
            _logLinesMirrorSink = true;
        }
        else
        {
            LogLines = new ObservableCollection<string>();
            _logLinesMirrorSink = false;
        }

        Recalculate();
    }

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        _settings = _settingsSource.Current;
        Recalculate();
    }

    public ObservableCollection<PresetItemViewModel> Presets { get; } = new();

    /// <summary>
    /// 界面展示用的日志行。传入真实 <see cref="LogSink"/> 时直接复用它内部的集合
    /// （避免同一行记录两次），否则退化为本地集合，便于测试断言。
    /// </summary>
    public ObservableCollection<string> LogLines { get; }

    private readonly bool _logLinesMirrorSink;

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

    /// <summary>本次预设是否已成功生成过一次，用于把引导卡第 ① 步打勾。</summary>
    public bool HasGenerated { get; private set; }

    public bool HasGlobalConfig => !string.IsNullOrWhiteSpace(_settings.SteamInstallPath)
                                   && !string.IsNullOrWhiteSpace(_settings.DefaultLibraryPath)
                                   && !string.IsNullOrWhiteSpace(_settings.SteamId64);

    /// <summary>供 InfoBar 直接绑定 IsOpen，省掉一个取反转换器。</summary>
    public bool IsGlobalConfigMissing => !HasGlobalConfig;

    /// <summary>本预设将写入的库；预设覆盖为空时回落到全局默认库。</summary>
    public string ResolvedLibraryPath =>
        string.IsNullOrWhiteSpace(TargetLibraryPath) ? _settings.DefaultLibraryPath : TargetLibraryPath;

    public void LoadSettings()
    {
        _settings = _settingsSource.Current;

        if (_settings.Presets.Count == 0)
            _settings.Presets.Add(new CustomManifestPreset { Name = "默认" });

        _suppressRecalculate = true;
        Presets.Clear();
        foreach (var preset in _settings.Presets)
            Presets.Add(new PresetItemViewModel(preset));

        var index = Presets.ToList().FindIndex(p =>
            string.Equals(p.Name, _settings.CurrentPresetName, StringComparison.OrdinalIgnoreCase));
        SelectedPreset = Presets[index >= 0 ? index : 0];

        var enriched = EnrichPresetFromCache(SelectedPreset!.Model);
        LoadForm(SelectedPreset.Model);
        _suppressRecalculate = false;

        Recalculate();

        if (enriched)
            PersistSettings();
    }

    /// <summary>
    /// 打开 manifest 时用本地缓存补全空字段。只填空值，不覆盖用户手填的内容；
    /// 返回 true 表示模型被修改（调用方需要落盘，避免切换时误报"未保存改动"）。
    /// </summary>
    private bool EnrichPresetFromCache(CustomManifestPreset preset)
    {
        var appId = preset.AppId.Trim();
        if (appId.Length == 0 || !IsAsciiDigits(appId))
            return false;

        var lookup = _cache.TryGet(appId)?.Lookup;
        if (lookup == null)
            return false;

        var changed = false;

        if (string.IsNullOrWhiteSpace(preset.DepotId) && lookup.PrimaryDepot != null)
        {
            preset.DepotId = lookup.PrimaryDepot.DepotId;
            changed = true;
        }

        if (string.IsNullOrWhiteSpace(preset.Manifest))
        {
            var manifest = lookup.ManifestFor(preset.DepotId);
            if (manifest.Length > 0)
            {
                preset.Manifest = manifest;
                changed = true;
            }
        }

        if (string.IsNullOrWhiteSpace(preset.BuildId) && lookup.BuildId.Length > 0)
        {
            preset.BuildId = lookup.BuildId;
            changed = true;
        }

        if (string.IsNullOrWhiteSpace(preset.GameDisplayName) && lookup.AppName.Length > 0)
        {
            preset.GameDisplayName = lookup.AppName;
            changed = true;
        }

        if (string.IsNullOrWhiteSpace(preset.InstallDir) && lookup.InstallDir.Length > 0)
        {
            preset.InstallDir = lookup.InstallDir;
            changed = true;
        }

        if (string.IsNullOrWhiteSpace(preset.PlaceholderFileName) && lookup.DefaultExecutable.Length > 0)
        {
            preset.PlaceholderFileName = lookup.DefaultExecutable;
            changed = true;
        }

        return changed;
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

        var enriched = EnrichPresetFromCache(target.Model);
        LoadForm(target.Model);
        OnPropertyChanged(nameof(ResolvedLibraryPath));

        if (enriched)
            PersistSettings();

        return true;
    }

    // ── 预设增删改 ────────────────────────────────────────────────────────────

    /// <summary>
    /// 侧栏「+」：直接新建并选中，自动取不重复的名字（新 Manifest / 新 Manifest 2…）。
    /// 不再弹输入框打断操作，名字可随时用「重命名」改。
    /// </summary>
    public PresetItemViewModel CreatePreset()
    {
        var name = NextPresetName();
        var preset = new CustomManifestPreset { Name = name };

        _settings.Presets.Add(preset);
        Presets.Add(new PresetItemViewModel(preset));
        SelectedPreset = Presets[^1];
        LoadForm(preset);
        PersistSettings();
        LogInfo($"[预设] 新建：{name}");
        return SelectedPreset;
    }

    private string NextPresetName()
    {
        const string baseName = "新 Manifest";
        if (Presets.All(p => !string.Equals(p.Name, baseName, StringComparison.OrdinalIgnoreCase)))
            return baseName;

        for (var i = 2; ; i++)
        {
            var candidate = $"{baseName} {i}";
            if (Presets.All(p => !string.Equals(p.Name, candidate, StringComparison.OrdinalIgnoreCase)))
                return candidate;
        }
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
        LogInfo($"[预设] 重命名：{oldName} → {name}");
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
        LogInfo($"[预设] 删除：{removed.Name}");
    }

    [RelayCommand]
    private void SaveCurrent()
    {
        WriteFormIntoSelectedPreset();
        PersistSettings();
        LogInfo("[预设] 已保存当前配置");
        _dialogs.Info("已保存", "当前配置已保存，下次打开自动恢复。");
    }

    // ── 基础动作（Task 17 补充 SteamDB 与启动器） ──────────────────────────────

    /// <summary>
    /// 从当前表单构造 ACF 请求。下载体积取所选 depot 的 download 值，
    /// 与 BuildID 一起对齐服务器（见 AcfContentBuilder）。
    /// </summary>
    private AcfRequest BuildAcfRequest(CustomManifestPreset form) => new(
        form.AppId,
        form.DepotId,
        form.GameDisplayName,
        form.InstallDir,
        form.BuildId,
        form.Manifest,
        form.Language,
        Path.Combine(_settings.SteamInstallPath.Trim(), "steam.exe"),
        _settings.SteamId64.Trim(),
        SelectedDepotCandidate?.DownloadBytes ?? 0);

    /// <summary>
    /// 「更新」后刷新已存在的 ACF：未生成过就跳过；已生成则带备份重写。
    /// </summary>
    private void RefreshAcfIfPresent()
    {
        var form = FormAsPreset();
        if (string.IsNullOrWhiteSpace(form.AppId))
            return;

        var libraryPath = ResolvedLibraryPath.Trim();
        if (!SteamLocator.IsValidLibrary(libraryPath))
        {
            LogWarn("[更新] 目标库无效，跳过 ACF 刷新");
            return;
        }

        var acfPath = Path.Combine(libraryPath, "steamapps", $"appmanifest_{form.AppId}.acf");
        if (!File.Exists(acfPath))
        {
            LogInfo("[更新] 该 AppID 尚未生成 ACF，跳过刷新");
            return;
        }

        var placeholder = string.IsNullOrWhiteSpace(form.PlaceholderFileName)
            ? form.GameDisplayName + ".exe"
            : form.PlaceholderFileName;

        if (!PlaceholderNameValidator.TryNormalize(placeholder, out var placeholderRelPath, out var nameError))
        {
            LogWarn($"[更新] 占位文件名不合法，跳过 ACF 刷新：{nameError}");
            return;
        }

        try
        {
            var outcome = _writer.Write(BuildAcfRequest(form), libraryPath, placeholderRelPath, new WriteOptions(true, true));
            WriteFormIntoSelectedPreset();
            PersistSettings();

            HasGenerated = true;
            OnPropertyChanged(nameof(HasGenerated));

            LogInfo($"[更新] 已刷新 ACF：{outcome.AcfPath}" +
                    (outcome.BackupPath != null ? $"（旧文件备份：{outcome.BackupPath}）" : ""));
        }
        catch (Exception ex)
        {
            LogError($"[更新] ACF 刷新失败：{ex.Message}");
            _dialogs.Info("ACF 刷新失败", ex.Message);
        }
    }

    /// <summary>
    /// 生成流程（Spec §9）：校验 → 解析库 → Steam 运行检查 → AppID 冲突 → 覆盖确认
    /// → 预览清单 → 写 ACF + 占位文件。任一步失败即中止，并把原因写进日志与弹窗。
    /// </summary>
    [RelayCommand]
    private Task GenerateAsync()
    {
        if (!CanGenerate)
        {
            LogWarn("[生成] 表单校验未通过，已阻止生成");
            _dialogs.Info("无法生成", "还有未填写或格式不正确的字段，请看输入框下方的提示。");
            return Task.CompletedTask;
        }

        var form = FormAsPreset();
        var libraryPath = ResolvedLibraryPath.Trim();

        if (!SteamLocator.IsValidLibrary(libraryPath))
        {
            LogError($"[生成] 目标库无效（缺少 steamapps）：{libraryPath}");
            _dialogs.Info("目标库无效",
                $"所选库路径不可用：\n{libraryPath}\n\n请到设置页重新选择，或在本页「目标库」中填写含 steamapps 的目录。");
            return Task.CompletedTask;
        }

        if (_steamGuard.IsSteamRunning()
            && !_dialogs.Confirm("Steam 正在运行",
                "Steam 运行期间写入 ACF 可能在其退出时被回写覆盖。\n\n建议完全退出 Steam（含托盘图标）后再生成。",
                "我已退出 Steam，继续", "取消"))
        {
            LogWarn("[生成] Steam 正在运行，用户取消");
            return Task.CompletedTask;
        }

        var steamAppsPath = Path.Combine(libraryPath, "steamapps");
        var existing = _scanner.Scan(steamAppsPath)
            .FirstOrDefault(a => string.Equals(a.AppId, form.AppId, StringComparison.Ordinal));

        if (existing != null
            && !_dialogs.Confirm("AppID 已被占用",
                $"这个库里已存在 AppID {form.AppId}（{existing.Name}）。\n\n继续将覆盖它的配置，原文件会先备份。",
                "覆盖", "取消"))
        {
            LogWarn($"[生成] AppID {form.AppId} 已存在，用户取消");
            return Task.CompletedTask;
        }

        var acfPath = Path.Combine(steamAppsPath, $"appmanifest_{form.AppId}.acf");
        if (File.Exists(acfPath)
            && !_dialogs.Confirm("文件已存在", $"检测到配置已存在：\n{acfPath}\n\n是否覆盖？覆盖前会自动备份。", "覆盖", "取消"))
        {
            LogWarn("[生成] ACF 已存在，用户取消覆盖");
            return Task.CompletedTask;
        }

        var placeholder = string.IsNullOrWhiteSpace(form.PlaceholderFileName)
            ? form.GameDisplayName + ".exe"
            : form.PlaceholderFileName;

        if (!PlaceholderNameValidator.TryNormalize(placeholder, out var placeholderRelPath, out var nameError))
        {
            LogError($"[生成] 占位文件名不合法：{placeholder}（{nameError}）");
            _dialogs.Info("占位文件名不合法", $"{placeholder}\n\n{nameError}");
            return Task.CompletedTask;
        }

        var placeholderPath = Path.Combine(libraryPath, "steamapps", "common", form.InstallDir, placeholderRelPath);
        if (!_dialogs.Confirm("确认生成",
                $"将执行以下写入：\n\n① 配置文件：{acfPath}\n② 占位文件：{placeholderPath}\n\n旧配置会备份为 .bak.<时间戳>，不会改动游戏本体文件。",
                "生成", "取消"))
            return Task.CompletedTask;

        _isGenerating = true;
        Recalculate();

        try
        {
            var outcome = _writer.Write(BuildAcfRequest(form), libraryPath, placeholderRelPath, new WriteOptions(true, true));

            LogInfo($"[生成] 已写入配置：{outcome.AcfPath}");
            if (outcome.BackupPath != null)
                LogInfo($"[生成] 原配置已备份：{outcome.BackupPath}");
            if (outcome.Placeholder.ExeCreated)
                LogInfo($"[生成] 已创建占位文件：{outcome.Placeholder.ExePath}");
            else
                LogInfo($"[生成] 占位文件已存在，跳过：{outcome.Placeholder.ExePath}");

            WriteFormIntoSelectedPreset();
            PersistSettings();

            HasGenerated = true;
            OnPropertyChanged(nameof(HasGenerated));

            _dialogs.Info("生成成功",
                $"配置已就绪：\n{outcome.AcfPath}\n\n下一步：\n① 完全退出并重启 Steam\n② 点「复制启动命令」\n③ 在 Steam 库右键游戏 → 属性 → 启动选项，粘贴命令");
        }
        catch (Exception ex)
        {
            LogError($"[生成] 失败：{ex.Message}");
            _dialogs.Info("生成失败", $"写入过程中出错：\n{ex.Message}");
        }
        finally
        {
            _isGenerating = false;
            Recalculate();
        }

        return Task.CompletedTask;
    }

    [ObservableProperty] private bool _isFetching;

    public bool CanFetch => !IsFetching;

    partial void OnIsFetchingChanged(bool value) => OnPropertyChanged(nameof(CanFetch));

    /// <summary>SteamDB 没有返回可执行文件名时置位，提示用户手填核对。</summary>
    private bool _steamDbExecutableMissing;

    public bool CanCopyCommand => !string.IsNullOrWhiteSpace(GameExecutablePath);

    public bool CanOpenLauncher => !string.IsNullOrWhiteSpace(LauncherExecutablePath);

    /// <summary>depot 候选，界面下拉可手改；按推荐顺序排列（第一个是自动选中项）。</summary>
    public ObservableCollection<DepotCandidate> DepotCandidates { get; } = new();

    public bool HasDepotCandidates => DepotCandidates.Count > 0;

    /// <summary>最近一次成功查询的 AppID，避免失焦重复请求。</summary>
    private string _lastFetchedAppId = "";

    [ObservableProperty] private DateTimeOffset? _lastFetchedAt;

    [ObservableProperty] private bool _hasPendingUpdate;

    [ObservableProperty] private string _pendingUpdateText = "";

    /// <summary>同一个 AppID 的自动核对避免并发重复请求。</summary>
    private string _updateCheckInFlight = "";

    public string LastFetchedText => LastFetchedAt is { } at
        ? $"上次更新：{at:yyyy-MM-dd HH:mm}"
        : "尚未获取 SteamDB 数据";

    partial void OnLastFetchedAtChanged(DateTimeOffset? value) => OnPropertyChanged(nameof(LastFetchedText));

    /// <summary>当前 AppID 是否需要（重新）拉取：没查过或 AppID 变了。</summary>
    public bool NeedsAppLookup => !IsFetching
                                  && !string.IsNullOrWhiteSpace(AppId)
                                  && IsAsciiDigits(AppId.Trim())
                                  && AppId.Trim() != _lastFetchedAppId;

    /// <summary>
    /// 自动查询（失焦触发）：本地缓存命中就直接用，避免每次都打网络；
    /// 缓存没有才请求 SteamDB 并写入缓存。
    /// </summary>
    [RelayCommand]
    private async Task FetchAppInfoAsync()
    {
        var appId = AppId.Trim();
        if (!ValidateAppId(appId))
            return;

        var cached = _cache.TryGet(appId);
        if (cached != null)
        {
            LogInfo($"[SteamDB] 使用本地缓存（{cached.FetchedAt:yyyy-MM-dd HH:mm}）：{cached.Lookup.AppName}");
            ApplyLookup(cached.Lookup, cached.FetchedAt, refreshAcf: false);
            return;
        }

        await FetchFromServerAsync(appId, refreshAcf: false);
    }

    /// <summary>图标下载完成时通知（appId, 本地路径），供侧栏即时更新。</summary>
    public event Action<string, string>? IconAvailable;

    /// <summary>
    /// 取某个 AppID 的游戏图标本地路径：已缓存直接返回，否则后台下载。
    /// 没有缓存数据或没有 clienticon 时返回 null（调用方用默认图标）。
    /// </summary>
    internal async Task<string?> GetIconPathAsync(string appId)
    {
        var app = (appId ?? "").Trim();
        if (app.Length == 0)
            return null;

        var hash = _cache.TryGet(app)?.Lookup.ClientIconHash;
        if (string.IsNullOrWhiteSpace(hash))
            return null;

        var local = _icons.TryGetLocal(app, hash);
        if (local != null)
            return local;

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var path = await _icons.EnsureAsync(app, hash, timeout.Token);

        if (path != null)
            IconAvailable?.Invoke(app, path);

        return path;
    }

    /// <summary>后台抓一次图标，失败只记日志。</summary>
    private void RequestIcon(string appId) => _ = GetIconPathAsync(appId);

    /// <summary>
    /// 「更新」：强制重新抓取，覆盖本地缓存；若该 AppID 的 ACF 已生成，则用新数据重写一遍。
    /// </summary>
    [RelayCommand]
    private async Task UpdateAppInfoAsync()
    {
        await FetchFromServerAsync(AppId.Trim(), refreshAcf: true);

        // 无论用户是否选择应用，本次提示都已处理。
        HasPendingUpdate = false;
        PendingUpdateText = "";
    }

    private bool ValidateAppId(string appId)
    {
        if (string.IsNullOrEmpty(appId))
            return false;

        if (!IsAsciiDigits(appId))
        {
            _dialogs.Info("AppID 格式错误", "AppID 必须为数字。");
            return false;
        }

        return true;
    }

    /// <summary>
    /// 打开 manifest 时在后台核对一次服务器数据：只更新缓存与"发现更新"提示，
    /// 绝不改动表单里的值——是否应用由用户点「更新」决定。
    /// 失败静默（自动行为不该弹窗打断）。
    /// </summary>
    internal async Task CheckForUpdatesAsync()
    {
        var appId = AppId.Trim();
        if (appId.Length == 0 || !IsAsciiDigits(appId))
            return;

        if (_updateCheckInFlight == appId)
            return;

        _updateCheckInFlight = appId;
        try
        {
            AppLookup? lookup;
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                lookup = await _steamDb.FetchByAppAsync(appId, timeout.Token);
            }
            catch
            {
                return;
            }

            if (lookup == null)
            {
                LogWarn($"[SteamDB] 自动核对失败（AppID {appId}），继续使用缓存数据");
                return;
            }

            var fetchedAt = _clock.GetLocalNow();
            _cache.Put(new SteamDbCacheEntry(appId, fetchedAt, lookup));
            RequestIcon(appId);
            LastFetchedAt = fetchedAt;

            var detail = DescribeDifference(lookup);
            if (detail == null)
            {
                HasPendingUpdate = false;
                PendingUpdateText = "";
                return;
            }

            HasPendingUpdate = true;
            PendingUpdateText = detail;
            LogInfo($"[SteamDB] 发现更新：{detail}");
        }
        finally
        {
            _updateCheckInFlight = "";
        }
    }

    /// <summary>返回"哪里变了"的中文描述；没有变化返回 null。</summary>
    private string? DescribeDifference(AppLookup lookup)
    {
        var changes = new List<string>();

        var currentBuild = BuildId.Trim();
        if (lookup.BuildId.Length > 0 && lookup.BuildId != currentBuild)
            changes.Add($"BuildID {Display(currentBuild)} → {lookup.BuildId}");

        var currentManifest = Manifest.Trim();
        var newManifest = lookup.ManifestFor(DepotId);
        if (newManifest.Length > 0 && newManifest != currentManifest)
            changes.Add($"Manifest {Display(currentManifest)} → {newManifest}");

        return changes.Count == 0
            ? null
            : "SteamDB 有更新：" + string.Join("；", changes) + "。点「更新」刷新缓存并重写 ACF。";

        static string Display(string value) => value.Length == 0 ? "空" : value;
    }

    [RelayCommand]
    private void DismissPendingUpdate()
    {
        HasPendingUpdate = false;
    }

    private async Task FetchFromServerAsync(string appId, bool refreshAcf)    {
        if (!ValidateAppId(appId))
            return;

        IsFetching = true;
        LogInfo($"[SteamDB] 请求 AppID={appId}…");

        AppLookup? lookup;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            lookup = await _steamDb.FetchByAppAsync(appId, timeout.Token);
        }
        finally
        {
            IsFetching = false;
        }

        if (lookup == null)
        {
            LogWarn($"[SteamDB] AppID {appId} 查询失败（网络、超时或无公开数据），继续使用已有数据");
            _dialogs.Info("未获取到信息",
                $"无法从 SteamDB 获取 AppID {appId} 的信息，界面上的数据保持不变。\n\n请确认 AppID 正确，或到 https://steamdb.info/app/{appId}/depots/ 手动查询后填写。");
            return;
        }

        var fetchedAt = _clock.GetLocalNow();
        _cache.Put(new SteamDbCacheEntry(appId, fetchedAt, lookup));
        RequestIcon(appId);
        LogInfo($"[SteamDB] 已更新本地缓存：{_cache.CacheFilePath}");

        if (!ApplyLookup(lookup, fetchedAt, refreshAcf))
            return;

        if (refreshAcf)
            RefreshAcfIfPresent();
    }

    /// <summary>
    /// 把一份 SteamDB 数据应用到表单。返回 false 表示用户在"确认覆盖"时取消。
    /// </summary>
    private bool ApplyLookup(AppLookup lookup, DateTimeOffset fetchedAt, bool refreshAcf)
    {
        var overwrites = new List<string>();
        if (!string.IsNullOrWhiteSpace(lookup.AppName) && !string.IsNullOrWhiteSpace(DisplayName)) overwrites.Add("显示名称");
        if (!string.IsNullOrWhiteSpace(lookup.PrimaryDepotId) && !string.IsNullOrWhiteSpace(DepotId)) overwrites.Add("DepotID");
        if (!string.IsNullOrWhiteSpace(lookup.BuildId) && !string.IsNullOrWhiteSpace(BuildId)) overwrites.Add("BuildID");
        if (!string.IsNullOrWhiteSpace(lookup.PrimaryManifest) && !string.IsNullOrWhiteSpace(Manifest)) overwrites.Add("Manifest");

        if (overwrites.Count > 0
            && !_dialogs.Confirm("覆盖已填写的内容？",
                $"以下字段已有值，将被 SteamDB 结果覆盖：{string.Join("、", overwrites)}。", "覆盖", "取消"))
        {
            LogInfo("[SteamDB] 用户取消覆盖，保留原值");
            return false;
        }

        if (!string.IsNullOrWhiteSpace(lookup.AppName)) DisplayName = lookup.AppName;
        if (!string.IsNullOrWhiteSpace(lookup.InstallDir) && string.IsNullOrWhiteSpace(InstallDir))
            InstallDir = lookup.InstallDir;
        if (!string.IsNullOrWhiteSpace(lookup.BuildId)) BuildId = lookup.BuildId;

        DepotCandidates.Clear();
        foreach (var candidate in lookup.Depots)
            DepotCandidates.Add(candidate);

        ApplyDepotForCurrentSelection(lookup);

        if (!string.IsNullOrWhiteSpace(lookup.DefaultExecutable))
        {
            PlaceholderFileName = lookup.DefaultExecutable;
            _steamDbExecutableMissing = false;
        }
        else
        {
            // 保留用户已填的值，只提示需要人工核对，绝不静默清空。
            _steamDbExecutableMissing = true;
            _touchedFields.Add(nameof(PlaceholderFileName));
        }

        _lastFetchedAppId = AppId.Trim();
        LastFetchedAt = fetchedAt;
        LogInfo($"[SteamDB] 已应用：{lookup.AppName} · depot {DepotId} · build {lookup.BuildId}" +
                $"（候选 {lookup.Depots.Count} 个）");
        Recalculate();
        return true;
    }

    /// <summary>
    /// 已手选过 depot 就保留用户选择、只刷新它的 manifest；没选过则用推荐的主内容 depot。
    /// </summary>
    private void ApplyDepotForCurrentSelection(AppLookup lookup)
    {
        var current = DepotId.Trim();
        var keep = current.Length > 0
            ? DepotCandidates.FirstOrDefault(c => c.DepotId == current)
            : null;

        ApplyDepot(keep ?? lookup.PrimaryDepot);
    }

    /// <summary>用户从候选里换 depot 时调用：同时更新 DepotID 与该 depot 的 Manifest。</summary>
    public void ApplyDepot(DepotCandidate? candidate)
    {
        if (candidate == null)
            return;

        if (DepotId != candidate.DepotId)
            DepotId = candidate.DepotId;

        if (!string.IsNullOrWhiteSpace(candidate.ManifestGid) && Manifest != candidate.ManifestGid)
            Manifest = candidate.ManifestGid;
    }

    /// <summary>下拉选中项：与当前 DepotID 匹配的候选。</summary>
    public DepotCandidate? SelectedDepotCandidate =>
        DepotCandidates.FirstOrDefault(c => c.DepotId == DepotId.Trim());

    /// <summary>把 <c>"&lt;真实exe&gt;" &lt;参数&gt; %command%</c> 放进剪贴板。</summary>
    [RelayCommand]
    private void CopyLaunchCommand()
    {
        var exe = GameExecutablePath.Trim();
        if (string.IsNullOrWhiteSpace(exe))
        {
            _dialogs.Info("缺少可执行文件", "请先选择真实游戏 exe（不是占位文件）。");
            return;
        }

        if (!File.Exists(exe)
            && !_dialogs.Confirm("路径不存在", $"所指定的可执行文件不存在：\n{exe}\n\n是否仍要生成启动命令？", "继续", "取消"))
            return;

        try
        {
            var command = LaunchCommandBuilder.Build(exe, LaunchArguments);
            _clipboard.SetText(command);
            LogInfo($"[命令] 已复制到剪贴板：{command}");
        }
        catch (Exception ex)
        {
            // 路径里带引号（手工拼错）会让命令失效，必须给可操作的提示而不是崩溃。
            LogError($"[命令] 生成失败：{ex.Message}");
            _dialogs.Info("无法生成启动命令", ex.Message);
        }
    }

    /// <summary>直接打开国服客户端启动器（路径失效时先让用户重选）。</summary>
    [RelayCommand]
    private void OpenLauncher()
    {
        var path = LauncherExecutablePath.Trim();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            LogWarn(string.IsNullOrWhiteSpace(path) ? "[启动器] 尚未指定，请选择" : $"[启动器] 路径失效：{path}");
            var picked = _files.PickExecutable("选择游戏启动器");
            if (picked == null)
                return;

            LauncherExecutablePath = picked;
            path = picked;
        }

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(path) ?? string.Empty
            });
            LogInfo($"[启动器] 已启动：{path}");
        }
        catch (Exception ex)
        {
            LogError($"[启动器] 启动失败：{ex.Message}");
            _dialogs.Info("无法打开启动器", ex.Message);
        }
    }

    [RelayCommand]
    private void BrowseGameExecutable()    {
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
    {        _suppressRecalculate = true;
        _touchedFields.Clear();

        // 换了预设，之前那次"已生成"不再适用于当前配置。
        HasGenerated = false;
        OnPropertyChanged(nameof(HasGenerated));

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
        LoadCachedDepotCandidates();
    }

    /// <summary>
    /// 切换预设时把本地缓存的 depot 候选挂上：不覆盖表单字段，只让下拉与「上次更新」有值，
    /// 这样断网也能看到候选项。
    /// </summary>
    private void LoadCachedDepotCandidates()
    {
        var appId = AppId.Trim();
        var entry = appId.Length > 0 && IsAsciiDigits(appId) ? _cache.TryGet(appId) : null;

        DepotCandidates.Clear();
        if (entry == null)
        {
            LastFetchedAt = null;
            _lastFetchedAppId = "";
            return;
        }

        foreach (var candidate in entry.Lookup.Depots)
            DepotCandidates.Add(candidate);

        LastFetchedAt = entry.FetchedAt;
        _lastFetchedAppId = appId;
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
        // 以协调器里的最新设置为基底合并：设置页刚保存的 Steam 路径/库/SteamID 不能被旧快照覆盖（评审 C2）。
        var latest = _settingsSource.Current;
        latest.Presets = Presets.Select(p => p.Model).ToList();
        latest.CurrentPresetName = SelectedPreset?.Name ?? "";

        _settings = latest;

        try
        {
            _settingsSource.Save(latest);
        }
        catch (Exception ex)
        {
            // 配置目录不可写时不要静默：用户以为存上了，下次打开全没了。
            LogError($"[配置] 保存失败：{ex.Message}");
            if (!_saveFailureReported)
            {
                _saveFailureReported = true;
                _dialogs.Info("配置保存失败", ex.Message);
            }
        }
    }

    private bool _saveFailureReported;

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
        CanGenerate = !_isGenerating && FieldErrors.Count == 0 && HasGlobalConfig;

        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(CanGenerate));
        OnPropertyChanged(nameof(HasGlobalConfig));
        OnPropertyChanged(nameof(IsGlobalConfigMissing));
        OnPropertyChanged(nameof(ResolvedLibraryPath));
        OnPropertyChanged(nameof(CanCopyCommand));
        OnPropertyChanged(nameof(CanOpenLauncher));
        OnPropertyChanged(nameof(NeedsAppLookup));
        OnPropertyChanged(nameof(SelectedDepotCandidate));
        OnPropertyChanged(nameof(HasDepotCandidates));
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
        else if (DisplayName.Trim().Length > 100)
            FieldErrors[nameof(DisplayName)] = "显示名称不能超过 100 个字符。";

        if (string.IsNullOrWhiteSpace(InstallDir))
            FieldErrors[nameof(InstallDir)] = "请填写安装目录名（common 下的文件夹名）。";
        else if (!PlaceholderNameValidator.TryValidateDirectoryName(InstallDir, out var installDirError))
            FieldErrors[nameof(InstallDir)] = installDirError;

        if (string.IsNullOrWhiteSpace(BuildId))
            FieldErrors[nameof(BuildId)] = "请填写 BuildID（可用「从 SteamDB 获取」）。";
        else if (!IsAsciiDigits(BuildId))
            FieldErrors[nameof(BuildId)] = "BuildID 必须为数字。";

        if (string.IsNullOrWhiteSpace(Manifest))
            FieldErrors[nameof(Manifest)] = "请填写 Manifest（可用「从 SteamDB 获取」）。";
        else if (!IsAsciiDigits(Manifest))
            FieldErrors[nameof(Manifest)] = "Manifest 必须为数字。";

        // 占位名留空表示"用 <显示名>.exe"，由生成流程兜底；
        // SteamDB 没给出可执行名时只在"空"的情况下提示手填，用户填了合法值就不再判红（评审 C3）。
        if (string.IsNullOrWhiteSpace(PlaceholderFileName))
        {
            if (_steamDbExecutableMissing)
                FieldErrors[nameof(PlaceholderFileName)] =
                    "SteamDB 未返回可执行文件名，请手填（必须与 Steam appinfo 登记的一致）。";
        }
        else if (!PlaceholderNameValidator.TryNormalize(PlaceholderFileName, out _, out var nameError))
        {
            FieldErrors[nameof(PlaceholderFileName)] = nameError;
        }

        VisibleFieldErrors.Clear();
        foreach (var (field, error) in FieldErrors)
        {
            if (_touchedFields.Contains(field))
                VisibleFieldErrors[field] = error;
        }

        OnPropertyChanged(nameof(FieldErrors));
        OnPropertyChanged(nameof(VisibleFieldErrors));
    }

    private static bool IsDigits(string value) => IsAsciiDigits(value.Trim());

    // 全角数字 char.IsDigit 也返回 true，会写出 appmanifest_３５１３３５０.acf 这种 Steam 不认的文件名（评审 I6）。
    private static bool IsAsciiDigits(string value) => value.Length > 0 && value.All(char.IsAsciiDigit);

    // 日志统一出口：真实 LogSink 自己会写进 Lines（界面直接绑定），
    // 其他实现（测试桩）没有 Lines，这里补一份以便断言与调试。
    private void LogInfo(string message)
    {
        _log.Info(message);
        if (!_logLinesMirrorSink)
            LogLines.Add($"[INFO] {message}");
    }

    private void LogWarn(string message)
    {
        _log.Warn(message);
        if (!_logLinesMirrorSink)
            LogLines.Add($"[WARN] {message}");
    }

    private void LogError(string message)
    {
        _log.Error(message);
        if (!_logLinesMirrorSink)
            LogLines.Add($"[ERROR] {message}");
    }
}
