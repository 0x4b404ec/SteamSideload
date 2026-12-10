using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using SteamSideload.App.Infrastructure;
using SteamSideload.Core.Models;
using SteamSideload.Core.Services;

namespace SteamSideload.App.ViewModels;

/// <summary>
/// 设置页：Steam 安装路径、默认库路径、SteamID64。
/// 三项全局共享，通过 <see cref="SettingsCoordinator"/> 与自定义页实时同步。
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly SettingsCoordinator _settings;
    private readonly ISteamLocator _locator;
    private readonly IDialogService _dialogs;

    [ObservableProperty]
    private string _steamInstallPath = "";

    [ObservableProperty]
    private string _defaultLibraryPath = "";

    [ObservableProperty]
    private string _steamId64 = "";

    public SettingsViewModel(
        SettingsCoordinator settings,
        ISteamLocator locator,
        IDialogService dialogs,
        UpdateCoordinator updates,
        IUrlLauncher links,
        IUpdateInstaller installer,
        Func<StagedUpdate, Task<bool>>? restartHandler = null)
    {
        _settings = settings;
        _locator = locator;
        _dialogs = dialogs;
        _updates = updates;
        _links = links;
        _installer = installer;
        _restartHandler = restartHandler;

        var current = settings.Current;
        SteamInstallPath = current.SteamInstallPath;
        DefaultLibraryPath = current.DefaultLibraryPath;
        SteamId64 = current.SteamId64;

        foreach (var library in _locator.Detect().Libraries)
            LibraryCandidates.Add(library.RootPath);
    }

    /// <summary>探测到的候选库，供下拉选择。</summary>
    public ObservableCollection<string> LibraryCandidates { get; } = new();

    /// <summary>配置文件路径（通常是 &lt;程序目录&gt;\config\settings.json）。</summary>
    public string StoragePath => _settings.StoragePath;

    /// <summary>返回中文错误，null 表示通过。顺序即提示优先级。</summary>
    public string? Validate()
    {
        if (string.IsNullOrWhiteSpace(SteamInstallPath))
            return "请填写 Steam 安装路径（可点「自动探测」）。";

        if (string.IsNullOrWhiteSpace(DefaultLibraryPath))
            return "请填写默认库路径（含 steamapps 的目录，可点「自动探测」）。";

        if (!SteamLocator.IsValidLibrary(DefaultLibraryPath))
            return "默认库路径不可用：目录下没有 steamapps，请检查盘符与路径。";

        if (string.IsNullOrWhiteSpace(SteamId64))
            return "请填写 SteamID64（17 位数字，可在 Steam 个人资料页找到）。";

        if (!IsAsciiDigits(SteamId64.Trim()) || SteamId64.Trim().Length != 17)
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

        AutoCorrectSteamId(environment);

        if (environment.Libraries.Count == 0)
            _dialogs.Info("未找到 Steam 库", "没有探测到 Steam 安装目录或库。请手动填写路径，或确认 Steam 已安装。");
    }

    /// <summary>
    /// 用本机 userdata 里的账号校正 SteamID64：只有一个账号时直接填，
    /// 多个账号时只在当前值对不上时提示（不猜是哪一个）。
    /// </summary>
    private void AutoCorrectSteamId(SteamEnvironment environment)
    {
        var accounts = SteamUserData.FindAccounts(environment.SteamInstallPath);
        if (accounts.Count == 0)
            return;

        if (accounts.Count == 1)
        {
            var expected = accounts[0].SteamId64;
            if (!string.Equals(SteamId64.Trim(), expected, StringComparison.Ordinal))
            {
                SteamId64 = expected;
                _dialogs.Info("已校正 SteamID64", $"检测到本机账号 {expected}，已自动填入。");
            }

            return;
        }

        if (accounts.All(a => !string.Equals(a.SteamId64, SteamId64.Trim(), StringComparison.Ordinal)))
        {
            _dialogs.Info("检测到多个 Steam 账号",
                "本机有多个账号，请按需选择其一填入：\n" +
                string.Join("\n", accounts.Select(a => $"• {a.SteamId64}")));
        }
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

        var current = _settings.Current;
        current.SteamInstallPath = SteamInstallPath.Trim();
        current.DefaultLibraryPath = DefaultLibraryPath.Trim();
        current.SteamId64 = SteamId64.Trim();

        try
        {
            _settings.Save(current);
        }
        catch (Exception ex)
        {
            // 配置目录被放在 Program Files 等只读位置时，必须给出可操作提示。
            _dialogs.Info("无法保存", ex.Message);
            return;
        }

        _dialogs.Info("已保存", "全局配置已保存，自定义 Manifest 页会立即生效。");
    }

    /// <summary>全角数字不能当 ID：否则会拼出 Steam 不认的文件名（评审 I6）。</summary>
    private static bool IsAsciiDigits(string value) => value.Length > 0 && value.All(char.IsAsciiDigit);
}
