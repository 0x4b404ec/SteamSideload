using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using SteamSideload.App.Infrastructure;
using SteamSideload.Core.Services;

namespace SteamSideload.App.ViewModels;

/// <summary>
/// 设置页：Steam 安装路径、默认库路径、SteamID64。
/// 三项全局共享，自定义页生成 ACF 时依赖它们，缺失会在那边被阻断。
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly IPresetStore _store;
    private readonly ISteamLocator _locator;
    private readonly IDialogService _dialogs;

    [ObservableProperty]
    private string _steamInstallPath = "";

    [ObservableProperty]
    private string _defaultLibraryPath = "";

    [ObservableProperty]
    private string _steamId64 = "";

    public SettingsViewModel(IPresetStore store, ISteamLocator locator, IDialogService dialogs)
    {
        _store = store;
        _locator = locator;
        _dialogs = dialogs;

        var settings = _store.Load();
        SteamInstallPath = settings.SteamInstallPath;
        DefaultLibraryPath = settings.DefaultLibraryPath;
        SteamId64 = settings.SteamId64;

        foreach (var library in _locator.Detect().Libraries)
            LibraryCandidates.Add(library.RootPath);
    }

    /// <summary>探测到的候选库，供下拉选择。</summary>
    public ObservableCollection<string> LibraryCandidates { get; } = new();

    /// <summary>返回中文错误，null 表示通过。顺序即提示优先级。</summary>
    public string? Validate()
    {
        if (string.IsNullOrWhiteSpace(SteamInstallPath))
            return "请填写 Steam 安装路径（可点「自动探测」）。";

        if (string.IsNullOrWhiteSpace(DefaultLibraryPath))
            return "请填写默认库路径（含 steamapps 的目录，可点「自动探测」）。";

        if (string.IsNullOrWhiteSpace(SteamId64))
            return "请填写 SteamID64（17 位数字，可在 Steam 个人资料页找到）。";

        if (SteamId64.Trim().Length != 17 || !SteamId64.Trim().All(char.IsDigit))
            return "SteamID64 应为 17 位数字。";

        return null;
    }

    [RelayCommand]
    private void Detect()
    {
        var environment = _locator.Detect();

        LibraryCandidates.Clear();
        foreach (var library in environment.Libraries)
            LibraryCandidates.Add(library.RootPath);

        // 只补空字段：用户手填过的值更可信，不能被探测结果覆盖。
        if (string.IsNullOrWhiteSpace(SteamInstallPath) && !string.IsNullOrEmpty(environment.SteamInstallPath))
            SteamInstallPath = environment.SteamInstallPath;

        if (string.IsNullOrWhiteSpace(DefaultLibraryPath) && LibraryCandidates.Count > 0)
            DefaultLibraryPath = LibraryCandidates[0];

        if (environment.Libraries.Count == 0)
            _dialogs.Info("未找到 Steam 库", "没有探测到 Steam 安装目录或库。请手动填写路径，或确认 Steam 已安装。");
    }

    [RelayCommand]
    private void Save()
    {
        var error = Validate();
        if (error != null)
        {
            _dialogs.Info("无法保存", error);
            return;
        }

        var settings = _store.Load();
        settings.SteamInstallPath = SteamInstallPath.Trim();
        settings.DefaultLibraryPath = DefaultLibraryPath.Trim();
        settings.SteamId64 = SteamId64.Trim();
        _store.Save(settings);

        _dialogs.Info("已保存", "全局配置已保存，自定义 Manifest 页可以直接使用。");
    }
}
