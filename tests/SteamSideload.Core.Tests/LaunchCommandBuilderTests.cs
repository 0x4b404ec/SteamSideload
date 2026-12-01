using SteamSideload.Core.Services;
using Xunit;

namespace SteamSideload.Core.Tests;

public class LaunchCommandBuilderTests
{
    [Fact]
    public void Build_WithoutArguments_AppendsCommandPlaceholder()
    {
        Assert.Equal(@"""D:\Games\a\game.exe"" %command%", LaunchCommandBuilder.Build(@"D:\Games\a\game.exe", null));
    }

    [Fact]
    public void Build_WithArguments_PutsThemBeforePlaceholder()
    {
        Assert.Equal(
            @"""D:\Games\a\game.exe"" -krqlv=uhd %command%",
            LaunchCommandBuilder.Build(@"D:\Games\a\game.exe", "  -krqlv=uhd  "));
    }

    [Fact]
    public void Build_KeepsChineseAndSpacePathIntact()
    {
        Assert.Equal(
            @"""D:\游戏\鸣潮\Wuthering Waves Game\Client.exe"" %command%",
            LaunchCommandBuilder.Build(@"D:\游戏\鸣潮\Wuthering Waves Game\Client.exe", ""));
    }

    [Fact]
    public void Build_ThrowsOnEmptyPath()
    {
        Assert.Throws<ArgumentException>(() => LaunchCommandBuilder.Build("  ", null));
    }
}
