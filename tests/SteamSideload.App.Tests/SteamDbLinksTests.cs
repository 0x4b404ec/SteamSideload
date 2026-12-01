using SteamSideload.App.Infrastructure;
using Xunit;

namespace SteamSideload.App.Tests;

/// <summary>
/// 游戏信息区两个外链的地址规则：SteamDB 页面固定拼，官网来自远端数据必须校验协议，
/// 拿不到就回落到 extended 页——按钮永远有去处。
/// </summary>
public class SteamDbLinksTests
{
    [Fact]
    public void AppPage_BuildsSteamDbUrl()
    {
        Assert.Equal("https://steamdb.info/app/4162040/", SteamDbLinks.AppPage("4162040"));
        Assert.Equal("https://steamdb.info/app/4162040/", SteamDbLinks.AppPage(" 4162040 "));
    }

    [Fact]
    public void ExtendedPage_IsChildOfAppPage()
    {
        Assert.Equal("https://steamdb.info/app/4162040/extended/", SteamDbLinks.ExtendedPage("4162040"));
    }

    [Theory]
    [InlineData("https://zenless.hoyoverse.com/", "https://zenless.hoyoverse.com/")]
    [InlineData("  http://example.com/game  ", "http://example.com/game")]
    public void HomepageOrExtended_UsesValidHomepage(string homepage, string expected) =>
        Assert.Equal(expected, SteamDbLinks.HomepageOrExtended("4162040", homepage));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("zenless.hoyoverse.com")]        // 没有协议，ShellExecute 会当成相对路径
    [InlineData("file:///C:/Windows/system32/calc.exe")]
    [InlineData("javascript:alert(1)")]
    public void HomepageOrExtended_FallsBackWhenHomepageIsUnusable(string? homepage) =>
        Assert.Equal(
            "https://steamdb.info/app/4162040/extended/",
            SteamDbLinks.HomepageOrExtended("4162040", homepage));
}
