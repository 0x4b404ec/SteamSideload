using System.Text.RegularExpressions;
using SteamSideload.Core.Models;
using SteamSideload.Core.Services;
using Xunit;

namespace SteamSideload.Core.Tests;

public class AcfContentBuilderTests
{
    private static string Field(string acf, string key) =>
        Regex.Match(acf, "\"" + Regex.Escape(key) + "\"\\s+\"([^\"]*)\"").Groups[1].Value;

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

    [Fact]
    public void Build_FillsEveryField()
    {
        var acf = AcfContentBuilder.Build(Sample);

        Assert.StartsWith("\"AppState\"", acf);
        Assert.Equal("3513350", Field(acf, "appid"));
        Assert.Equal("1", Field(acf, "universe"));
        Assert.Equal("Wuthering Waves", Field(acf, "name"));
        Assert.Equal("4", Field(acf, "StateFlags"));
        Assert.Equal("26726998", Field(acf, "buildid"));
        Assert.Equal("76561198000000000", Field(acf, "LastOwner"));
        Assert.Equal("7140971755236343187", Field(acf, "manifest"));
        Assert.Equal("228980", Field(acf, "228989"));
        Assert.Equal(2, Regex.Matches(acf, "\"language\"").Count);
    }

    [Fact]
    public void Build_EscapesBackslashesInLauncherPath()
    {
        var acf = AcfContentBuilder.Build(Sample);

        Assert.Equal(@"C:\\Program Files (x86)\\Steam\\steam.exe", Field(acf, "LauncherPath"));
    }

    [Fact]
    public void Build_UsesCrLfOnlyAndEndsWithClosingBrace()
    {
        var acf = AcfContentBuilder.Build(Sample);

        Assert.Contains("\r\n", acf);
        Assert.DoesNotContain("\n", acf.Replace("\r\n", string.Empty));
        Assert.EndsWith("}\r\n", acf);
    }

    [Fact]
    public void Build_AlignsTargetBuildIdAndDownloadBytesWithServer()
    {
        var acf = AcfContentBuilder.Build(Sample with { BuildId = "26726998", DownloadBytes = 378932336 });

        Assert.Equal("26726998", Field(acf, "TargetBuildID"));
        Assert.Equal("378932336", Field(acf, "BytesToDownload"));
        // 两者必须一致，否则 Steam 认为下载未完成。
        Assert.Equal("378932336", Field(acf, "BytesDownloaded"));
    }

    [Fact]
    public void Build_DefaultsDownloadBytesToZero()
    {
        var acf = AcfContentBuilder.Build(Sample);

        Assert.Equal("0", Field(acf, "BytesToDownload"));
        Assert.Equal("26726998", Field(acf, "TargetBuildID"));
    }

    [Theory]
    [InlineData("appid")]
    [InlineData("name")]
    [InlineData("installDir")]
    public void Build_ThrowsOnEmptyRequiredField(string field)
    {
        var broken = field switch
        {
            "appid" => Sample with { AppId = " " },
            "name" => Sample with { DisplayName = "" },
            _ => Sample with { InstallDir = "" }
        };

        Assert.Throws<ArgumentException>(() => AcfContentBuilder.Build(broken));
    }
}
