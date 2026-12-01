using SteamSideload.Core.Services;
using SteamSideload.Core.Tests.TestSupport;
using Xunit;

namespace SteamSideload.Core.Tests;

public class PlaceholderServiceTests
{
    [Fact]
    public void Ensure_CreatesDirectoryAndEmptyFile()
    {
        using var tmp = new TempDirectory();

        var result = PlaceholderService.Ensure(tmp.Path, "Wuthering Waves", "launcher.exe");

        Assert.True(result.DirCreated);
        Assert.True(result.ExeCreated);
        Assert.True(Directory.Exists(result.GameDirPath));
        Assert.Equal(0, new FileInfo(result.ExePath).Length);
    }

    [Fact]
    public void Ensure_CreatesSubdirectoriesForNestedName()
    {
        using var tmp = new TempDirectory();

        var result = PlaceholderService.Ensure(tmp.Path, "Game", @"Sub\Deep\Launcher.exe");

        Assert.True(File.Exists(result.ExePath));
        Assert.Equal(result.GameDirPath + @"\Sub\Deep", Path.GetDirectoryName(result.ExePath));
    }

    [Fact]
    public void Ensure_DoesNotOverwriteExistingFile()
    {
        using var tmp = new TempDirectory();
        var dir = Path.Combine(tmp.Path, "steamapps", "common", "Game");
        Directory.CreateDirectory(dir);
        var exe = Path.Combine(dir, "launcher.exe");
        File.WriteAllText(exe, "REAL");
        var before = File.GetLastWriteTimeUtc(exe);

        var result = PlaceholderService.Ensure(tmp.Path, "Game", "launcher.exe");

        Assert.False(result.ExeCreated);
        Assert.Equal("REAL", File.ReadAllText(exe));
        Assert.Equal(before, File.GetLastWriteTimeUtc(exe));
    }

    [Fact]
    public void Ensure_RejectsEscapingExePath()
    {
        using var tmp = new TempDirectory();

        Assert.Throws<ArgumentException>(
            () => PlaceholderService.Ensure(tmp.Path, "Game", @"..\..\evil.exe"));
    }
}
