using System.Text.RegularExpressions;
using SteamSideload.Core.Models;
using SteamSideload.Core.Services;
using SteamSideload.Core.Tests.TestSupport;
using SteamSideload.Core.Validation;
using Xunit;

namespace SteamSideload.Core.Tests;

/// <summary>
/// 评审修复批次的回归测试：ACF 转义、写入顺序、原子写、路径边界、启动命令引号。
/// </summary>
public class ReviewFixTests
{
    private static readonly AcfRequest Sample = new(
        "3513350", "3513351", "Wuthering Waves", "Wuthering Waves",
        "26726998", "7140971755236343187", "schinese",
        @"C:\Program Files (x86)\Steam\steam.exe", "76561198000000000");

    private static string Field(string acf, string key) =>
        Regex.Match(acf, "\"" + Regex.Escape(key) + "\"\\s+\"([^\"]*)\"").Groups[1].Value;

    // ── I1：所有字符串字段统一转义，而不是只转义路径 ──────────────────────────

    [Fact]
    public void Build_EscapesQuotesInDisplayName()
    {
        var acf = AcfContentBuilder.Build(Sample with { DisplayName = "鸣潮 \"特别版\"" });

        // 未转义时 Steam 会把 "name" "鸣潮 " 解析成截断值，并把后续内容当成新键。
        Assert.Contains("鸣潮 \\\"特别版\\\"", acf);
    }

    [Fact]
    public void Build_EscapesBackslashesInEveryStringField()
    {
        var acf = AcfContentBuilder.Build(Sample with { InstallDir = @"A\B", LastOwner = @"x\y" });

        Assert.Equal(@"A\\B", Field(acf, "installdir"));
        Assert.Equal(@"x\\y", Field(acf, "LastOwner"));
    }

    // ── I2：占位文件失败时不得留下半成品 ACF ──────────────────────────────────

    [Fact]
    public void Write_DoesNotLeaveAcfWhenPlaceholderCreationFails()
    {
        using var tmp = new TempDirectory();
        var steamApps = Path.Combine(tmp.Path, "steamapps");
        Directory.CreateDirectory(steamApps);
        var writer = new AppManifestWriter(new ManualTimeProvider());

        // "NUL" 是 Windows 保留名，创建目录必然失败（本机实测 DirectoryNotFoundException）。
        Assert.ThrowsAny<Exception>(
            () => writer.Write(Sample with { InstallDir = "NUL" }, tmp.Path, "a.exe", new WriteOptions(true, true)));

        Assert.False(File.Exists(Path.Combine(steamApps, "appmanifest_3513350.acf")));
    }

    // ── I3：原子写，不留 .tmp ─────────────────────────────────────────────────

    [Fact]
    public void Write_DoesNotLeaveTempFileBehind()
    {
        using var tmp = new TempDirectory();
        Directory.CreateDirectory(Path.Combine(tmp.Path, "steamapps"));
        var writer = new AppManifestWriter(new ManualTimeProvider());

        writer.Write(Sample, tmp.Path, "a.exe", new WriteOptions(true, true));

        Assert.Empty(Directory.GetFiles(Path.Combine(tmp.Path, "steamapps"), "*.tmp"));
    }

    // ── I4：安装目录名与占位路径的边界 ────────────────────────────────────────

    [Theory]
    [InlineData("..")]
    [InlineData(".")]
    [InlineData(@"a\b")]
    public void Ensure_RejectsInstallDirThatEscapesCommon(string installDir)
    {
        using var tmp = new TempDirectory();

        Assert.Throws<ArgumentException>(
            () => PlaceholderService.Ensure(tmp.Path, installDir, "a.exe"));
    }

    [Fact]
    public void Ensure_RejectsReservedInstallDir()
    {
        using var tmp = new TempDirectory();

        Assert.ThrowsAny<Exception>(
            () => PlaceholderService.Ensure(tmp.Path, "NUL", "a.exe"));
    }

    [Theory]
    [InlineData("CON.exe")]
    [InlineData("NUL.txt")]
    [InlineData("COM1")]
    [InlineData("NUL .exe")]      // 尾随空格：Windows 仍按保留名处理
    [InlineData("CON.1.2.exe")]   // 多扩展名：真实规则按第一段判断
    public void PlaceholderValidator_RejectsReservedNamesInAllForms(string name)
    {
        Assert.False(PlaceholderNameValidator.TryNormalize(name, out _, out _));
    }

    [Fact]
    public void TryValidateSingleDirectoryName_RejectsTraversalAndReservedNames()
    {
        Assert.True(PlaceholderNameValidator.TryValidateDirectoryName("Wuthering Waves", out _));
        Assert.False(PlaceholderNameValidator.TryValidateDirectoryName("..", out var traversal));
        Assert.Contains("..", traversal);
        Assert.False(PlaceholderNameValidator.TryValidateDirectoryName(@"a\b", out _));
        Assert.False(PlaceholderNameValidator.TryValidateDirectoryName("NUL", out _));
        Assert.False(PlaceholderNameValidator.TryValidateDirectoryName(" ", out _));
    }

    // ── I7：路径自带引号时不得重复加引号 ──────────────────────────────────────

    [Fact]
    public void Build_StripsSurroundingQuotesFromPath()
    {
        Assert.Equal(
            @"""D:\游戏\a.exe"" %command%",
            LaunchCommandBuilder.Build(@"""D:\游戏\a.exe""", null));
    }

    [Fact]
    public void Build_ThrowsWhenPathContainsInnerQuote()
    {
        Assert.Throws<ArgumentException>(() => LaunchCommandBuilder.Build(@"""D:\a""b.exe""", null));
    }
}
