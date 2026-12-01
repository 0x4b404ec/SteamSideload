using SteamSideload.Core.Services;
using Xunit;

namespace SteamSideload.Core.Tests;

public class SteamProcessGuardTests
{
    [Fact]
    public void IsSteamRunning_TrueWhenSteamProcessPresent() =>
        Assert.True(new SteamProcessGuard(() => new[] { "explorer", "steam" }).IsSteamRunning());

    [Fact]
    public void IsSteamRunning_FalseOtherwise() =>
        Assert.False(new SteamProcessGuard(() => new[] { "explorer", "steamwebhelper" }).IsSteamRunning());

    [Fact]
    public void IsSteamRunning_FalseWhenProviderThrows() =>
        Assert.False(new SteamProcessGuard(() => throw new InvalidOperationException()).IsSteamRunning());
}
