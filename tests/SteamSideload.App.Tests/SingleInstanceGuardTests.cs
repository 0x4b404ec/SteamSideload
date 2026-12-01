using SteamSideload.App.Infrastructure;
using Xunit;

namespace SteamSideload.App.Tests;

public class SingleInstanceGuardTests
{
    [Fact]
    public void SecondGuard_IsNotFirstInstance()
    {
        var name = "SteamSideloadTests." + Guid.NewGuid().ToString("N");

        using var first = new SingleInstanceGuard(name);
        Assert.True(first.IsFirstInstance);

        using var second = new SingleInstanceGuard(name);
        Assert.False(second.IsFirstInstance);
    }

    [Fact]
    public void AfterFirstDisposed_NewGuardBecomesFirst()
    {
        var name = "SteamSideloadTests." + Guid.NewGuid().ToString("N");

        var first = new SingleInstanceGuard(name);
        Assert.True(first.IsFirstInstance);
        first.Dispose();

        using var second = new SingleInstanceGuard(name);
        Assert.True(second.IsFirstInstance);
    }

    [Fact]
    public void SignalExistingInstance_RaisesActivationOnFirst()
    {
        var name = "SteamSideloadTests." + Guid.NewGuid().ToString("N");
        using var first = new SingleInstanceGuard(name);
        using var second = new SingleInstanceGuard(name);

        var raised = new ManualResetEventSlim(false);
        first.ActivationRequested += () => raised.Set();

        second.SignalExistingInstance();

        Assert.True(raised.Wait(TimeSpan.FromSeconds(3)), "第一个实例没有收到激活通知");
    }
}
