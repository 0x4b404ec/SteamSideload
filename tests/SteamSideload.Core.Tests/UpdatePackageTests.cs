using System.Net;
using System.Net.Http;

using SteamSideload.Core.Models;
using SteamSideload.Core.Services;
using SteamSideload.Core.Tests.TestSupport;
using Xunit;

namespace SteamSideload.Core.Tests;

/// <summary>
/// 自动更新的挑包、校验与下载。这里最贵的一条：框架依赖包名是自包含包名的前缀，
/// 一旦用"包含"匹配，用户会白白下 66 MB。
/// </summary>
public class UpdatePackageTests
{
    private static List<ReleaseAsset> Assets(string version) =>
    [
        new($"SteamSideload-{version}-win-x64.zip", "https://example.com/ss-framework.zip", 3_000_000),
        new($"SteamSideload-{version}-win-x64.zip.sha256", "https://example.com/ss-framework.zip.sha256", 64),
        new($"SteamSideload-{version}-win-x64-selfcontained.zip", "https://example.com/ss-self.zip", 66_000_000),
        new($"SteamSideload-{version}-win-x64-selfcontained.zip.sha256", "https://example.com/ss-self.zip.sha256", 64),
    ];

    [Theory]
    [InlineData(UpdateInstallKind.FrameworkDependent, "https://example.com/ss-framework.zip")]
    [InlineData(UpdateInstallKind.SelfContained, "https://example.com/ss-self.zip")]
    public void Select_PicksExactArchiveForInstallKind(UpdateInstallKind kind, string expectedUrl)
    {
        var package = UpdatePackageSelector.Select(Assets("0.2.0"), "0.2.0", kind);

        Assert.NotNull(package);
        Assert.Equal(expectedUrl, package!.Archive.DownloadUrl);
        Assert.Equal(expectedUrl + ".sha256", package.Checksum!.DownloadUrl);
    }

    [Fact]
    public void Select_ReturnsNullWhenArchiveMissing()
    {
        var assets = Assets("0.2.0").Where(a => !a.Name.Contains("selfcontained")).ToList();

        Assert.Null(UpdatePackageSelector.Select(assets, "0.2.0", UpdateInstallKind.SelfContained));
    }

    [Fact]
    public void Select_ReturnsNullWhenVersionDoesNotMatchAssetNames()
    {
        Assert.Null(UpdatePackageSelector.Select(Assets("0.2.0"), "0.3.0", UpdateInstallKind.FrameworkDependent));
    }

    [Fact]
    public void Select_KeepsPackageWithoutChecksum()
    {
        var assets = Assets("0.2.0").Where(a => !a.Name.EndsWith(".sha256")).ToList();

        var package = UpdatePackageSelector.Select(assets, "0.2.0", UpdateInstallKind.FrameworkDependent);

        Assert.NotNull(package);
        Assert.Null(package!.Checksum);
    }

    [Fact]
    public void DetectKind_UsesPresenceOfAppDll()
    {
        using var withDll = new TempDirectory();
        File.WriteAllText(Path.Combine(withDll.Path, "SteamSideload.dll"), "");
        Assert.Equal(UpdateInstallKind.FrameworkDependent, UpdatePackageSelector.DetectKind(withDll.Path));

        using var withoutDll = new TempDirectory();
        File.WriteAllText(Path.Combine(withoutDll.Path, "SteamSideload.exe"), "");
        Assert.Equal(UpdateInstallKind.SelfContained, UpdatePackageSelector.DetectKind(withoutDll.Path));
    }

    [Theory]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
    [InlineData("0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF", "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef  SteamSideload-0.2.0-win-x64.zip", "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
    public void ParseSha256_AcceptsBareAndSha256SumFormats(string content, string expected) =>
        Assert.Equal(expected, UpdateIntegrity.ParseSha256(content));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-hash")]
    [InlineData("0123456789abcdef")]   // 长度不足
    public void ParseSha256_RejectsGarbage(string? content) =>
        Assert.Null(UpdateIntegrity.ParseSha256(content));

    [Fact]
    public async Task ComputeSha256_MatchesKnownContent()
    {
        using var dir = new TempDirectory();
        var path = Path.Combine(dir.Path, "payload.bin");
        await File.WriteAllTextAsync(path, "abc");

        Assert.Equal(
            "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
            await UpdateIntegrity.ComputeSha256Async(path, default));
    }

    [Fact]
    public void Matches_IsCaseInsensitive()
    {
        Assert.True(UpdateIntegrity.Matches("ABC123", "abc123"));
        Assert.False(UpdateIntegrity.Matches("abc123", "abc124"));
    }

    [Fact]
    public async Task DownloadAsync_WritesFileAndReportsCompletion()
    {
        using var dir = new TempDirectory();
        var destination = Path.Combine(dir.Path, "package.zip");
        var progress = new RecordingProgress();
        var client = new HttpClient(new StubHandler(HttpStatusCode.OK, "hello world"));

        await new HttpUpdateDownloader(client).DownloadAsync(
            "https://example.com/pkg.zip", destination, progress, default);

        Assert.Equal("hello world", await File.ReadAllTextAsync(destination));
        Assert.Equal(1d, progress.Values.Last());
    }

    [Fact]
    public async Task DownloadAsync_ThrowsOnHttpError()
    {
        using var dir = new TempDirectory();
        var client = new HttpClient(new StubHandler(HttpStatusCode.NotFound, "nope"));

        await Assert.ThrowsAsync<HttpRequestException>(() => new HttpUpdateDownloader(client)
            .DownloadAsync("https://example.com/pkg.zip", Path.Combine(dir.Path, "x.zip"), null, default));
    }

    private sealed class RecordingProgress : IProgress<double>
    {
        public List<double> Values { get; } = new();

        public void Report(double value) => Values.Add(value);
    }
}
