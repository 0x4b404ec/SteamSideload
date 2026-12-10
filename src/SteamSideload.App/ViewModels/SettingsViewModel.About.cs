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
    private readonly IUpdateInstaller _installer;
    private readonly Func<StagedUpdate, Task<bool>>? _restartHandler;

    private CancellationTokenSource? _updateCts;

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

    /// <summary>下载/校验进行中：界面显示进度条与取消按钮。</summary>
    [ObservableProperty]
    private bool _isUpdating;

    /// <summary>下载进度 0..100，用于绑定进度条。</summary>
    [ObservableProperty]
    private double _updateProgress;

    [RelayCommand]
    private async Task CheckUpdateAsync()
    {
        // 按钮不置灰，靠这里挡住连点：一次检查最多一个在飞。
        if (IsCheckingUpdate || IsUpdating)
            return;

        IsCheckingUpdate = true;
        UpdateCallout = "";
        UpdateStatus = "正在检查…";

        try
        {
            using var cts = new CancellationTokenSource(UpdateCheckTimeout);
            await ApplyUpdateResultAsync(await _updates.CheckAsync(cts.Token));
        }
        finally
        {
            IsCheckingUpdate = false;
        }
    }

    private async Task ApplyUpdateResultAsync(UpdateCheckResult result)
    {
        switch (result.Status)
        {
            case UpdateCheckStatus.UpdateAvailable:
                UpdateStatus = $"发现新版本 v{result.LatestVersion}";
                if (_dialogs.Confirm(
                        "发现新版本",
                        $"当前 v{AppInfo.VersionText}，最新 v{result.LatestVersion}。\n\n" +
                        "现在下载并安装？完成后程序会自动重启。",
                        "立即更新",
                        "稍后"))
                {
                    await StartUpdateAsync(result);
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

    /// <summary>下载 → 校验 → 解压 → 交给外部决定是否重启（外部负责未保存改动的提示）。</summary>
    private async Task StartUpdateAsync(UpdateCheckResult result)
    {
        var kind = UpdatePackageSelector.DetectKind(AppContext.BaseDirectory);
        var package = UpdatePackageSelector.Select(result.Assets, result.LatestVersion ?? "", kind);

        if (package is null)
        {
            // 版本对了但资产没上传（或名字变了）：不猜，直接引导去手动下载。
            UpdateStatus = "该版本缺少匹配当前安装形态的安装包";
            OfferManualDownload(result.ReleaseUrl);
            return;
        }

        if (package.Checksum is null)
        {
            // 没有校验文件的版本一律不放行。
            UpdateStatus = "该版本未提供校验文件，无法自动更新";
            OfferManualDownload(result.ReleaseUrl);
            return;
        }

        IsUpdating = true;
        UpdateProgress = 0;
        UpdateStatus = package.Kind == UpdateInstallKind.SelfContained
            ? "正在下载（自包含包约 66 MB）…"
            : "正在下载…";

        _updateCts = new CancellationTokenSource();

        try
        {
            var progress = new Progress<double>(value => UpdateProgress = Math.Round(value * 100));
            var staged = await _installer.StageAsync(package, progress, _updateCts.Token);

            UpdateProgress = 100;
            UpdateStatus = "已下载并校验通过，正在重启…";

            if (_restartHandler is null)
            {
                UpdateStatus = "无法自动重启，请手动关闭程序后重新打开";
                return;
            }

            if (!await _restartHandler(staged))
                UpdateStatus = "已取消更新，程序未做任何改动";
        }
        catch (OperationCanceledException)
        {
            UpdateStatus = "已取消更新，程序未做任何改动";
        }
        catch (Exception ex)
        {
            // 下载/校验/解压失败时目标目录还没有被碰过，用户可以重试。
            UpdateStatus = $"更新失败：{ex.Message}";
        }
        finally
        {
            IsUpdating = false;
            _updateCts?.Dispose();
            _updateCts = null;
        }
    }

    [RelayCommand]
    private void CancelUpdate() => _updateCts?.Cancel();

    private void OfferManualDownload(string? releaseUrl)
    {
        if (_dialogs.Confirm(
                "需要手动下载",
                "这个版本无法自动更新。要到 Release 页面手动下载吗？",
                "打开下载页",
                "关闭"))
        {
            OpenLink(releaseUrl ?? AppInfo.ReleasesUrl);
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
