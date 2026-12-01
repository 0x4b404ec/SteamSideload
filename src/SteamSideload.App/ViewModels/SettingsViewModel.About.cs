using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using SteamSideload.App.Infrastructure;
using SteamSideload.Core.Models;
using SteamSideload.Core.Services;

namespace SteamSideload.App.ViewModels;

/// <summary>
/// 设置页「关于」区块：名称、版本、版权、更新检查与三个外部链接。
/// 依赖由 <see cref="SettingsViewModel"/> 的主构造函数注入，测试可整体替换。
/// </summary>
public sealed partial class SettingsViewModel
{
    /// <summary>GitHub 在部分网络下会挂很久；超过这个时长就报超时，不让按钮一直转。</summary>
    private static readonly TimeSpan UpdateCheckTimeout = TimeSpan.FromSeconds(15);

    private readonly UpdateCoordinator _updates;
    private readonly IUrlLauncher _links;

    public string AppName => AppInfo.ProductName;

    /// <summary>形如 <c>版本 v0.1.0（Beta）</c>。</summary>
    public string VersionText => $"版本 v{AppInfo.VersionText}（{AppInfo.Channel}）";

    public string CopyrightText => AppInfo.Copyright;

    [ObservableProperty]
    private bool _isCheckingUpdate;

    /// <summary>检查结果的一行反馈；为空时界面不占位。</summary>
    [ObservableProperty]
    private string _updateStatus = "";

    /// <summary>
    /// 从侧栏「可更新」入口跳过来时显示的引导语，提示用户点右侧的检查按钮。
    /// 用户真正点过检查后清掉，避免引导语一直挂在那里。
    /// </summary>
    [ObservableProperty]
    private string _updateCallout = "";

    [RelayCommand]
    private async Task CheckUpdateAsync()
    {
        // 按钮不置灰，靠这里挡住连点：一次检查最多一个在飞。
        if (IsCheckingUpdate)
            return;

        IsCheckingUpdate = true;
        UpdateCallout = "";
        UpdateStatus = "正在检查…";

        try
        {
            using var cts = new CancellationTokenSource(UpdateCheckTimeout);
            ApplyUpdateResult(await _updates.CheckAsync(cts.Token));
        }
        finally
        {
            IsCheckingUpdate = false;
        }
    }

    private void ApplyUpdateResult(UpdateCheckResult result)
    {
        switch (result.Status)
        {
            case UpdateCheckStatus.UpdateAvailable:
                UpdateStatus = $"发现新版本 v{result.LatestVersion}";
                if (_dialogs.Confirm(
                        "发现新版本",
                        $"当前 v{AppInfo.VersionText}，最新 v{result.LatestVersion}。\n\n打开下载页面？",
                        "打开下载页",
                        "稍后"))
                {
                    OpenLink(result.ReleaseUrl ?? AppInfo.ReleasesUrl);
                }

                break;

            case UpdateCheckStatus.UpToDate:
                UpdateStatus = $"已是最新版本 v{AppInfo.VersionText}";
                break;

            case UpdateCheckStatus.ReleaseNotFound:
                // 私有仓库的 Releases API 对匿名请求就是 404，这里必须说实话，
                // 不能把 404 当成"已是最新"糊弄过去。
                UpdateStatus = "无法检查更新：发布页不可访问（仓库未公开或还没有 Release）";
                break;

            default:
                UpdateStatus = $"检查失败：{result.Detail}";
                break;
        }
    }

    [RelayCommand]
    private void OpenHelp() => OpenLink(AppInfo.HelpUrl);

    [RelayCommand]
    private void OpenRepository() => OpenLink(AppInfo.RepositoryUrl);

    [RelayCommand]
    private void OpenIssues() => OpenLink(AppInfo.IssuesUrl);

    private void OpenLink(string url)
    {
        try
        {
            _links.Open(url);
        }
        catch (Exception ex)
        {
            // 打不开浏览器时把地址亮出来，让用户能自己复制。
            _dialogs.Info("无法打开浏览器", $"{ex.Message}\n\n地址：{url}");
        }
    }
}
