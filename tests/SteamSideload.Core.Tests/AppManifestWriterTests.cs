using SteamSideload.Core.Models;
using SteamSideload.Core.Services;
using SteamSideload.Core.Tests.TestSupport;
using Xunit;

namespace SteamSideload.Core.Tests;

public class AppManifestWriterTests
{
    private static readonly AcfRequest Sample = new(
        "3513350",
        "3513351",
        "Wuthering Waves",
        "Wuthering Waves",
        "26726998",
        "7140971755236343187",
        "schinese",
        @"C:\Program Files (x86)\Steam\steam.exe",
        "76561198000000000");

    private static (AppManifestWriter Writer, TempDirectory Tmp) NewWriter()
    {
        var tmp = new TempDirectory();
        Directory.CreateDirectory(Path.Combine(tmp.Path, "steamapps"));
        return (new AppManifestWriter(new ManualTimeProvider()), tmp);
    }

    [Fact]
    public void Write_CreatesAcfAndPlaceholder()
    {
        var (writer, tmp) = NewWriter();
        using (tmp)
        {
            var outcome = writer.Write(Sample, tmp.Path, "launcher.exe", new WriteOptions(false, true));

            Assert.True(File.Exists(outcome.AcfPath));
            Assert.EndsWith(@"steamapps\appmanifest_3513350.acf", outcome.AcfPath);
            Assert.Null(outcome.BackupPath);
            Assert.False(outcome.Overwritten);
            Assert.True(outcome.Placeholder.ExeCreated);
            Assert.Equal("\"AppState\"", File.ReadAllLines(outcome.AcfPath)[0]);
        }
    }

    [Fact]
    public void Write_BacksUpExistingAcfAndOverwrites()
    {
        var (writer, tmp) = NewWriter();
        using (tmp)
        {
            writer.Write(Sample, tmp.Path, "a.exe", new WriteOptions(false, true));

            var outcome = writer.Write(Sample with { BuildId = "999" }, tmp.Path, "a.exe", new WriteOptions(true, true));

            Assert.True(outcome.Overwritten);
            Assert.NotNull(outcome.BackupPath);
            Assert.True(File.Exists(outcome.BackupPath));
            Assert.Contains("\"999\"", File.ReadAllText(outcome.AcfPath));
        }
    }

    [Fact]
    public void Write_ThrowsWhenOverwriteDisabledAndAcfExists()
    {
        var (writer, tmp) = NewWriter();
        using (tmp)
        {
            writer.Write(Sample, tmp.Path, "a.exe", new WriteOptions(false, true));

            Assert.Throws<InvalidOperationException>(
                () => writer.Write(Sample, tmp.Path, "a.exe", new WriteOptions(false, false)));
        }
    }

    [Fact]
    public void Write_KeepsOnlyFiveBackups()
    {
        var (writer, tmp) = NewWriter();
        using (tmp)
        {
            for (var i = 0; i < 8; i++)
                writer.Write(Sample with { BuildId = i.ToString() }, tmp.Path, "a.exe", new WriteOptions(true, true));

            Assert.Equal(5, Directory.GetFiles(Path.Combine(tmp.Path, "steamapps"), "*.bak.*").Length);
        }
    }

    [Fact]
    public void Write_LeavesOriginalIntactWhenTargetIsLocked()
    {
        var (writer, tmp) = NewWriter();
        using (tmp)
        {
            var first = writer.Write(Sample, tmp.Path, "a.exe", new WriteOptions(false, true));
            var original = File.ReadAllText(first.AcfPath);

            using (File.Open(first.AcfPath, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Assert.ThrowsAny<IOException>(
                    () => writer.Write(Sample with { BuildId = "1" }, tmp.Path, "a.exe", new WriteOptions(true, true)));
            }

            Assert.Equal(original, File.ReadAllText(first.AcfPath));
        }
    }

    [Fact]
    public void Write_ThrowsWhenSteamAppsMissing()
    {
        using var tmp = new TempDirectory();
        var writer = new AppManifestWriter(new ManualTimeProvider());

        Assert.Throws<DirectoryNotFoundException>(
            () => writer.Write(Sample, tmp.Path, "a.exe", new WriteOptions(false, true)));
    }
}
