using SteamSideload.App.Infrastructure;
using SteamSideload.App.Tests.TestSupport;
using SteamSideload.Core.Models;
using SteamSideload.Core.Services;
using Xunit;

namespace SteamSideload.App.Tests;

/// <summary>
/// 侧栏更新入口的唯一事实来源：只有"确实有更新"才允许亮起来。
/// 查不到、网络失败都必须是"没有更新"，否则用户会看到点进去却提示已是最新的入口。
/// </summary>
public class UpdateCoordinatorTests
{
    private static (UpdateCoordinator Coordinator, FakeUpdateChecker Checker) New(UpdateCheckResult? result = null)
    {
        var checker = new FakeUpdateChecker
        {
            Result = result ?? new UpdateCheckResult(UpdateCheckStatus.UpToDate, "0.1.0")
        };

        return (new UpdateCoordinator(checker), checker);
    }

    [Fact]
    public async Task NewerVersion_RaisesChangedAndExposesVersion()
    {
        var (coordinator, _) = New(new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, "0.2.0"));
        var changes = 0;
        coordinator.Changed += (_, _) => changes++;

        await coordinator.CheckAsync(default);

        Assert.True(coordinator.HasUpdate);
        Assert.Equal("0.2.0", coordinator.LatestVersion);
        Assert.Equal(1, changes);
    }

    [Fact]
    public async Task UpToDate_KeepsEntryHidden()
    {
        var (coordinator, _) = New(new UpdateCheckResult(UpdateCheckStatus.UpToDate, "0.1.0"));

        await coordinator.CheckAsync(default);

        Assert.False(coordinator.HasUpdate);
        Assert.Null(coordinator.LatestVersion);
    }

    [Theory]
    [InlineData(UpdateCheckStatus.ReleaseNotFound)]
    [InlineData(UpdateCheckStatus.Failed)]
    public async Task InconclusiveCheck_NeverCountsAsUpdate(UpdateCheckStatus status)
    {
        var (coordinator, _) = New(new UpdateCheckResult(status, null, null, "细节"));

        await coordinator.CheckAsync(default);

        Assert.False(coordinator.HasUpdate);
    }

    [Fact]
    public async Task SecondCheckWithoutUpdate_ClearsExistingEntry()
    {
        var (coordinator, checker) = New(new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, "0.2.0"));
        await coordinator.CheckAsync(default);
        Assert.True(coordinator.HasUpdate);

        // 用户在设置页点检查，这次 GitHub 说已是最新（例如刚更新完）。
        checker.Result = new UpdateCheckResult(UpdateCheckStatus.UpToDate, "0.2.0");
        await coordinator.CheckAsync(default);

        Assert.False(coordinator.HasUpdate);
    }

    [Fact]
    public async Task SilentCheck_RaisesChangedForNewVersion()
    {
        var (coordinator, _) = New(new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, "0.3.0"));

        await coordinator.CheckSilentlyAsync(default);

        Assert.True(coordinator.HasUpdate);
        Assert.Equal("0.3.0", coordinator.LatestVersion);
    }

    [Fact]
    public async Task SilentCheck_SwallowsCheckerFailure()
    {
        var coordinator = new UpdateCoordinator(new ThrowingChecker());

        // 启动时的检查失败不该让程序崩，也不该留下更新入口。
        await coordinator.CheckSilentlyAsync(default);

        Assert.False(coordinator.HasUpdate);
    }

    private sealed class ThrowingChecker : IUpdateChecker
    {
        public Task<UpdateCheckResult> CheckAsync(CancellationToken ct) =>
            throw new InvalidOperationException("网络炸了");
    }
}
