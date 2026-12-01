using SteamSideload.Core.Services;
using SteamSideload.Core.Tests.TestSupport;
using Xunit;

namespace SteamSideload.Core.Tests;

public class SteamLocatorTests
{
    [Fact]
    public void ParseLibraryFoldersVdf_ReadsAllPathsAndUnescapes()
    {
        const string vdf = """
            "libraryfolders"
            {
            	"0"
            	{
            		"path"		"C:\\Program Files (x86)\\Steam"
            	}
            	"1"
            	{
            		"path"		"D:\\SteamLibrary"
            	}
            	"2"
            	{
            		"path"		"E:\\游戏\\Steam"
            	}
            }
            """;

        var paths = SteamLocator.ParseLibraryFoldersVdf(vdf);

        Assert.Equal(
            new[] { @"C:\Program Files (x86)\Steam", @"D:\SteamLibrary", @"E:\游戏\Steam" },
            paths);
    }

    [Fact]
    public void ParseLibraryFoldersVdf_ReturnsEmptyOnGarbage()
    {
        Assert.Empty(SteamLocator.ParseLibraryFoldersVdf("not a vdf"));
        Assert.Empty(SteamLocator.ParseLibraryFoldersVdf(""));
    }

    [Fact]
    public void Detect_ReturnsConsistentEnvironmentOnThisMachine()
    {
        var environment = new SteamLocator().Detect();

        // 本机未装 Steam 时没有可断言的探测结果；装了就必须自洽。
        if (environment.SteamInstallPath == null)
            return;

        Assert.True(File.Exists(environment.SteamExePath), $"steam.exe 不存在：{environment.SteamExePath}");
        Assert.NotEmpty(environment.Libraries);
        Assert.All(environment.Libraries, l => Assert.True(Directory.Exists(l.SteamAppsPath)));
    }

    [Fact]
    public void IsValidLibrary_RequiresSteamAppsDirectory()
    {
        using var tmp = new TempDirectory();

        Assert.False(SteamLocator.IsValidLibrary(tmp.Path));

        Directory.CreateDirectory(Path.Combine(tmp.Path, "steamapps"));
        Assert.True(SteamLocator.IsValidLibrary(tmp.Path));

        Assert.False(SteamLocator.IsValidLibrary(Path.Combine(tmp.Path, "missing")));
        Assert.False(SteamLocator.IsValidLibrary("   "));
    }
}
