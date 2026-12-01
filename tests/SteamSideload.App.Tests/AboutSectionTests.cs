using SteamSideload.App.Infrastructure;
using SteamSideload.App.Tests.TestSupport;
using SteamSideload.App.ViewModels;
using SteamSideload.Core.Models;
using SteamSideload.Core.Services;
using Xunit;

namespace SteamSideload.App.Tests;

/// <summary>
/// 设置页「关于」：链接指向正确，更新检查的每种结局都要说人话——
/// 尤其是"查不到"绝不能显示成"已是最新"。
/// </summary>
public class AboutSectionTests
{
    private static (SettingsViewModel Vm, FakeUrlLauncher Links, FakeDialogs Dialogs) NewVm(
        UpdateCheckResult? result = null)
    {
        var links = new FakeUrlLauncher();
        var dialogs = new FakeDialogs();
        var updates = new FakeUpdateChecker
        {
            Result = result ?? new UpdateCheckResult(UpdateCheckStatus.UpToDate, "0.1.0")
        };

        var vm = new SettingsViewModel(
            new SettingsCoordinator(new FakeStore()), new FakeLocator(), dialogs,
            new UpdateCoordinator(updates), links);

        return (vm, links, dialogs);
    }

    [Fact]
    public void AboutText_ShowsProductNameVersionAndCopyright()
    {
        var (vm, _, _) = NewVm();

        Assert.Equal("Steam 侧载助手", vm.AppName);
        Assert.Equal($"版本 v{AppInfo.VersionText}（{AppInfo.Channel}）", vm.VersionText);
        Assert.Contains("Beta", vm.VersionText);   // 1.0 之前一律标 Beta
        Assert.Contains("©", vm.CopyrightText);
    }

    [Fact]
    public void Links_OpenHelpAndRepositoryAndIssues()
    {
        var (vm, links, _) = NewVm();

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
        var (vm, links, dialogs) = NewVm(new UpdateCheckResult(UpdateCheckStatus.UpToDate, "0.1.0"));

        await vm.CheckUpdateCommand.ExecuteAsync(null);

        Assert.Contains("已是最新", vm.UpdateStatus);
        Assert.Empty(dialogs.Confirms);
        Assert.Empty(links.Opened);
        Assert.False(vm.IsCheckingUpdate);
    }

    [Fact]
    public async Task CheckUpdate_NewVersion_AsksAndOpensReleasePage()
    {
        var (vm, links, dialogs) = NewVm(new UpdateCheckResult(
            UpdateCheckStatus.UpdateAvailable, "0.2.0", "https://github.com/o/r/releases/tag/v0.2.0"));
        dialogs.ConfirmResult = true;

        await vm.CheckUpdateCommand.ExecuteAsync(null);

        Assert.Contains("0.2.0", vm.UpdateStatus);
        Assert.Single(dialogs.Confirms);
        Assert.Equal("https://github.com/o/r/releases/tag/v0.2.0", Assert.Single(links.Opened));
    }

    [Fact]
    public async Task CheckUpdate_NewVersionDeclined_DoesNotOpenBrowser()
    {
        var (vm, links, dialogs) = NewVm(new UpdateCheckResult(
            UpdateCheckStatus.UpdateAvailable, "0.2.0", "https://github.com/o/r/releases/tag/v0.2.0"));
        dialogs.ConfirmResult = false;

        await vm.CheckUpdateCommand.ExecuteAsync(null);

        Assert.Contains("0.2.0", vm.UpdateStatus);
        Assert.Empty(links.Opened);
    }

    [Fact]
    public async Task CheckUpdate_ReleaseNotFound_NeverClaimsUpToDate()
    {
        // 私有仓库的 Releases API 返回 404。这种情况说"已是最新"就是骗人。
        var (vm, _, _) = NewVm(new UpdateCheckResult(UpdateCheckStatus.ReleaseNotFound));

        await vm.CheckUpdateCommand.ExecuteAsync(null);

        Assert.Contains("无法检查更新", vm.UpdateStatus);
        Assert.DoesNotContain("已是最新", vm.UpdateStatus);
    }

    [Fact]
    public async Task CheckUpdate_Failure_ShowsReason()
    {
        var (vm, _, _) = NewVm(new UpdateCheckResult(UpdateCheckStatus.Failed, Detail: "GitHub 返回 HTTP 403"));

        await vm.CheckUpdateCommand.ExecuteAsync(null);

        Assert.Contains("GitHub 返回 HTTP 403", vm.UpdateStatus);
        Assert.False(vm.IsCheckingUpdate);
    }

    [Fact]
    public void LinkFailure_ShowsDialogWithUrlSoUserCanCopyIt()
    {
        var (vm, links, dialogs) = NewVm();
        links.Throw = new InvalidOperationException("没有默认浏览器");

        vm.OpenHelpCommand.Execute(null);

        Assert.Single(dialogs.Infos);
        Assert.Contains("无法打开浏览器", dialogs.Infos[0]);
        Assert.Contains(AppInfo.HelpUrl, dialogs.Infos[0]);
    }
}
