using System.Net;
using System.Net.Http;

using SteamSideload.Core.Services;
using SteamSideload.Core.Tests.TestSupport;
using Xunit;

namespace SteamSideload.Core.Tests;

public class GameIconCacheTests
{
    private const string Hash = "ff5f5a2eb168b2f1fa7c657f07af0871ba2fbf82";

    private static GameIconCache NewCache(TempDirectory tmp, HttpStatusCode code = HttpStatusCode.OK) =>
        new(new HttpClient(new StubHandler(code, "jpegbytes")), tmp.Path);

    [Fact]
    public async Task Ensure_DownloadsAndStoresUnderIconsFolder()
    {
        using var tmp = new TempDirectory();
        var cache = NewCache(tmp);

        var path = await cache.EnsureAsync("4162040", Hash, default);

        Assert.NotNull(path);
        Assert.True(File.Exists(path));
        Assert.Equal(Path.Combine(tmp.Path, "icons", $"4162040-{Hash[..8]}.jpg"), path);
        Assert.Equal("jpegbytes", File.ReadAllText(path!));
    }

    [Fact]
    public async Task Ensure_ReusesExistingFileWithoutRequest()
    {
        using var tmp = new TempDirectory();
        var handler = new StubHandler(HttpStatusCode.OK, "jpegbytes");
        var cache = new GameIconCache(new HttpClient(handler), tmp.Path);

        await cache.EnsureAsync("4162040", Hash, default);
        await cache.EnsureAsync("4162040", Hash, default);

        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task Ensure_ReturnsNullOnNotFoundAndDoesNotRetry()
    {
        using var tmp = new TempDirectory();
        var handler = new StubHandler(HttpStatusCode.NotFound, "");
        var cache = new GameIconCache(new HttpClient(handler), tmp.Path);

        Assert.Null(await cache.EnsureAsync("1", Hash, default));
        Assert.Null(await cache.EnsureAsync("1", Hash, default));

        Assert.Equal(1, handler.CallCount);   // 失败后不再反复请求
    }

    [Fact]
    public void TryGetLocal_ReturnsNullBeforeDownload()
    {
        using var tmp = new TempDirectory();
        Assert.Null(NewCache(tmp).TryGetLocal("4162040", Hash));
    }

    [Theory]
    [InlineData("", Hash)]
    [InlineData("4162040", "")]
    [InlineData("4162040", "short")]
    public void TryGetLocal_ReturnsNullForIncompleteInput(string appId, string hash)
    {
        using var tmp = new TempDirectory();
        Assert.Null(NewCache(tmp).TryGetLocal(appId, hash));
    }

    [Fact]
    public async Task Ensure_UsesHashInFileNameSoNewIconsReplaceOldOnes()
    {
        using var tmp = new TempDirectory();
        var cache = NewCache(tmp);

        var first = await cache.EnsureAsync("4162040", Hash, default);
        var second = await cache.EnsureAsync("4162040", "0123456789abcdef0123456789abcdef", default);

        Assert.NotEqual(first, second);
        Assert.True(File.Exists(first));
        Assert.True(File.Exists(second));
    }
}
