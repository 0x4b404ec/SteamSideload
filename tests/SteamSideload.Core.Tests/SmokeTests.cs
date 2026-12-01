using Xunit;

namespace SteamSideload.Core.Tests;

public class SmokeTests
{
    [Fact]
    public void CoreAssembly_Loads() =>
        Assert.NotNull(typeof(SteamSideload.Core.Models.AcfRequest).Assembly);
}
