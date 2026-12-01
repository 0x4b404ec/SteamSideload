using SteamSideload.Core.Services;
using SteamSideload.Core.Tests.TestSupport;
using Xunit;

namespace SteamSideload.Core.Tests;

public class LibraryScannerTests
{
    [Fact]
    public void Scan_ReadsAppIdAndName()
    {
        using var tmp = new TempDirectory();
        File.WriteAllText(
            Path.Combine(tmp.Path, "appmanifest_3513350.acf"),
            "\"AppState\"\r\n{\r\n\t\"appid\"\t\t\"3513350\"\r\n\t\"name\"\t\t\"Wuthering Waves\"\r\n}\r\n");
        var log = new FakeLogSink();

        var apps = new LibraryScanner(log).Scan(tmp.Path);

        var app = Assert.Single(apps);
        Assert.Equal("3513350", app.AppId);
        Assert.Equal("Wuthering Waves", app.Name);
        Assert.Empty(log.Warnings);
    }

    [Fact]
    public void Scan_SkipsCorruptFileAndWarns()
    {
        using var tmp = new TempDirectory();
        File.WriteAllText(Path.Combine(tmp.Path, "appmanifest_1.acf"), "\"AppState\" { \"appid\" \"1\" \"name\" \"");
        File.WriteAllText(Path.Combine(tmp.Path, "appmanifest_2.acf"), "\"AppState\" { \"name\" \"OK\" }");
        var log = new FakeLogSink();

        var apps = new LibraryScanner(log).Scan(tmp.Path);

        Assert.Single(apps);
        Assert.Equal("2", apps[0].AppId);
        Assert.Equal("OK", apps[0].Name);
        Assert.Single(log.Warnings);
    }

    [Fact]
    public void Scan_MissingDirectoryReturnsEmpty()
    {
        Assert.Empty(new LibraryScanner(new FakeLogSink()).Scan(@"Z:\nope\steamapps"));
    }
}
