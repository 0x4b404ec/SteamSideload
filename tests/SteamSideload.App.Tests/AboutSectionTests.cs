using SteamSideload.App.Infrastructure;
using SteamSideload.App.Tests.TestSupport;
using SteamSideload.App.ViewModels;
using SteamSideload.Core.Models;
using SteamSideload.Core.Services;
using Xunit;

namespace SteamSideload.App.Tests;

/// <summary>
/// 设置页「关于」：链接指向、更新检查的四种结局，以及"下载 → 校验 → 重启"这条更新链。
/// 关键约束：查不到绝不能显示成「已是最新」；没有校验文件绝不能自动安装。
/// </summary>
public class AboutSectionTests
{
    private static (SettingsViewModel Vm, FakeUrlLauncher Links, FakeDialogs Dialogs, FakeUpdateInstaller Installer)
        NewVm(
            UpdateCheckResult? result = null,
            FakeUpdateInstaller? installer = null,
            Func<StagedUpdate, Task<bool>>? restartHandler = null)
    {
        var links = new FakeUrlLauncher();
        var dialogs = new FakeDialogs();
        var updateInstaller = installer ?? new FakeUpdateInstaller();
        var updates = new UpdateCoordinator(new FakeUpdateChecker
        {
            Result = result ?? new UpdateCheckResult(UpdateCheckStatus.UpToDate, "0.1.0")
        });

        var vm = new SettingsViewModel(
            new SettingsCoordinator(new FakeStore()), new FakeLocator(), dialogs,
            updates, links, updateInstaller, restartHandler);

        return (vm, links, dialogs, updateInstaller);
    }

    /// <summary>当前测试进程从 bin 目录运行，旁边有 SteamSideload.dll → 框架依赖包。</summary>
    private static UpdateCheckResult UpdateWithPackage(bool withChecksum = true)
    {
        var assets = new List<ReleaseAsset>
        {
            new("SteamSideload-0.2.0-win-x64.zip", "https://example.com/pkg.zip", 3_000_000)
        };

        if (withChecksum)
            assets.Add(new ReleaseAsset("SteamSideload-0.2.0-win-x64.zip.sha256", "https://example.com/pkg.zip.sha256", 64));

        return new UpdateCheckResult(
            UpdateCheckStatus.UpdateAvailable,
            "0.2.0",
            "https://github.com/o/r/releases/tag/v0.2.0",
            Assets: assets);
    }

    [Fact]
    public void AboutText_ShowsProductNameVersionAndCopyright()
    {
        var (vm, _, _, _) = NewVm();

        Assert.Equal("Steam 侧载助手", vm.AppName);
        Assert.Equal($"版本 v{AppInfo.VersionText}（{AppInfo.Channel}）", vm.VersionText);
        Assert.Contains("Beta", vm.VersionText);   // 1.0 之前一律标 Beta
        Assert.Contains("©", vm.CopyrightText);
    }

    [Fact]
    public void Links_OpenHelpAndRepositoryAndIssues()
    {
        var (vm, links, _, _) = NewVm();

        vm.OpenHelpCommand.Execute(null);
        vm.OpenRepositoryCommand.Execute(null);
        vm.OpenIssuesCommand.Execute(null);

        Assert.Equal(
            new[] { AppInfo.HelpUrl, AppInfo.RepositoryUrl, AppInfo.IssuesUrl },
            links.Opened);
    }

    [Fact]
    public async Task CheckUpdate_UpToDate_SaysAlreadyLatestWithoutDialog()
    {
        var (vm, links, dialogs, installer) = NewVm(new UpdateCheckResult(UpdateCheckStatus.UpToDate, "0.1.0"));

        await vm.CheckUpdateCommand.ExecuteAsync(null);

        Assert.Contains("已是最新", vm.UpdateStatus);
        Assert.Empty(dialogs.Confirms);
        Assert.Empty(links.Opened);
        Assert.Equal(0, installer.StageCount);
        Assert.False(vm.IsCheckingUpdate);
    }

    [Fact]
    public async Task CheckUpdate_WithPackage_StagesThenAsksToRestart()
    {
        var restarted = 0;
        var (vm, _, _, installer) = NewVm(
            UpdateWithPackage(),
            restartHandler: _ =>
            {
                restarted++;
                return Task.FromResult(true);
            });

        await vm.CheckUpdateCommand.ExecuteAsync(null);

        Assert.Equal(1, installer.StageCount);
        Assert.Equal(1, restarted);
        Assert.Contains("重启", vm.UpdateStatus);
        Assert.False(vm.IsUpdating);
        Assert.Equal(100d, vm.UpdateProgress);
    }

    [Fact]
    public async Task CheckUpdate_RestartDeclined_ReportsCancelledAndKeepsAppRunning()
    {
        var (vm, _, _, installer) = NewVm(UpdateWithPackage(), restartHandler: _ => Task.FromResult(false));

        await vm.CheckUpdateCommand.ExecuteAsync(null);

        Assert.Equal(1, installer.StageCount);
        Assert.Contains("已取消更新", vm.UpdateStatus);
        Assert.False(vm.IsUpdating);
    }

    [Fact]
    public async Task CheckUpdate_WithoutChecksum_NeverStagesAndOffersManualDownload()
    {
        // 没有 .sha256 就不能装：这是"不验证不安装"的硬约束。
        var (vm, links, _, installer) = NewVm(UpdateWithPackage(withChecksum: false));

        await vm.CheckUpdateCommand.ExecuteAsync(null);

        Assert.Equal(0, installer.StageCount);
        Assert.Contains("校验文件", vm.UpdateStatus);
        Assert.Contains(links.Opened, url => url.Contains("/releases", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CheckUpdate_WithoutMatchingAsset_DoesNotStage()
    {
        // 例如自包含用户但该版本只传了框架依赖包。
        var result = new UpdateCheckResult(
            UpdateCheckStatus.UpdateAvailable, "0.2.0", "https://github.com/o/r/releases/tag/v0.2.0",
            Assets: [new ReleaseAsset("SteamSideload-0.2.0-win-x64-selfcontained.zip", "https://example.com/x.zip", 1)]);

        var (vm, links, _, installer) = NewVm(result);

        await vm.CheckUpdateCommand.ExecuteAsync(null);

        Assert.Equal(0, installer.StageCount);
        Assert.Contains("缺少匹配", vm.UpdateStatus);
        Assert.Contains(links.Opened, url => url.Contains("/releases", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CheckUpdate_StageFailure_ShowsReasonAndStopsUpdating()
    {
        var installer = new FakeUpdateInstaller { ThrowOnStage = new InvalidOperationException("安装包校验不通过") };
        var restarted = 0;
        var (vm, _, _, _) = NewVm(
            UpdateWithPackage(),
            installer,
            _ =>
            {
                restarted++;
                return Task.FromResult(true);
            });

        await vm.CheckUpdateCommand.ExecuteAsync(null);

        Assert.Contains("更新失败", vm.UpdateStatus);
        Assert.Contains("校验不通过", vm.UpdateStatus);
        Assert.Equal(0, restarted);
        Assert.False(vm.IsUpdating);
    }

    [Fact]
    public async Task CheckUpdate_NewVersionDeclined_DoesNotStage()
    {
        var (vm, links, dialogs, installer) = NewVm(UpdateWithPackage());
        dialogs.ConfirmResult = false;

        await vm.CheckUpdateCommand.ExecuteAsync(null);

        Assert.Equal(0, installer.StageCount);
        Assert.Empty(links.Opened);
    }

    [Fact]
    public async Task CheckUpdate_ReleaseNotFound_NeverClaimsUpToDate()
    {
        // 私有仓库的 Releases API 返回 404。这种情况说"已是最新"就是骗人。
        var (vm, _, _, _) = NewVm(new UpdateCheckResult(UpdateCheckStatus.ReleaseNotFound));

        await vm.CheckUpdateCommand.ExecuteAsync(null);

        Assert.Contains("无法检查更新", vm.UpdateStatus);
        Assert.DoesNotContain("已是最新", vm.UpdateStatus);
    }

    [Fact]
    public async Task CheckUpdate_Failure_ShowsReason()
    {
        var (vm, _, _, _) = NewVm(new UpdateCheckResult(UpdateCheckStatus.Failed, Detail: "GitHub 返回 HTTP 403"));

        await vm.CheckUpdateCommand.ExecuteAsync(null);

        Assert.Contains("GitHub 返回 HTTP 403", vm.UpdateStatus);
        Assert.False(vm.IsCheckingUpdate);
    }

    [Fact]
    public void LinkFailure_ShowsDialogWithUrlSoUserCanCopyIt()
    {
        var (vm, links, dialogs, _) = NewVm();
        links.Throw = new InvalidOperationException("没有默认浏览器");

        vm.OpenHelpCommand.Execute(null);

        Assert.Single(dialogs.Infos);
        Assert.Contains("无法打开浏览器", dialogs.Infos[0]);
        Assert.Contains(AppInfo.HelpUrl, dialogs.Infos[0]);
    }
}
