using System.Net;
using System.Net.Http;

using SteamSideload.Core.Services;
using SteamSideload.Core.Tests.TestSupport;
using Xunit;

namespace SteamSideload.Core.Tests;

public class GameIconCacheTests
{
    private const string Hash = "ff5f5a2eb168b2f1fa7c657f07af0871ba2fbf82";
    private const string HeaderPath = "1330f0dd3138c6b7aec979ec6dbe9b6e8e13a528/header_schinese.jpg";

    private static GameIconCache NewCache(TempDirectory tmp, HttpStatusCode code = HttpStatusCode.OK) =>
        new(new HttpClient(new StubHandler(code, "jpegbytes")), tmp.Path);

    [Fact]
    public async Task Ensure_DownloadsAndStoresIconUnderIconsFolder()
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

    [Fact]
    public async Task EnsureHeader_DownloadsIntoImagesFolder()
    {
        using var tmp = new TempDirectory();
        var cache = NewCache(tmp);

        var path = await cache.EnsureHeaderAsync("4162040", HeaderPath, default);

        Assert.NotNull(path);
        Assert.Equal(Path.Combine(tmp.Path, "images", "4162040-1330f0dd.jpg"), path);
        Assert.Equal("jpegbytes", File.ReadAllText(path!));
    }

    [Theory]
    [InlineData("")]
    [InlineData("header.jpg")]          // 缺哈希目录
    [InlineData("../evil/header.jpg")]  // 目录穿越
    public async Task EnsureHeader_RejectsInvalidRelativePath(string relativePath)
    {
        using var tmp = new TempDirectory();

        Assert.Null(await NewCache(tmp).EnsureHeaderAsync("4162040", relativePath, default));
    }

    [Fact]
    public async Task EnsureHeader_ReturnsNullOnNotFound()
    {
        using var tmp = new TempDirectory();

        Assert.Null(await NewCache(tmp, HttpStatusCode.NotFound).EnsureHeaderAsync("4162040", HeaderPath, default));
    }

    [Fact]
    public async Task Ensure_RetriesServerErrorThenSucceeds()
    {
        using var tmp = new TempDirectory();
        var handler = new SequenceHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.BadGateway, HttpStatusCode.OK);
        var cache = new GameIconCache(new HttpClient(handler), tmp.Path);

        var path = await cache.EnsureAsync("4162040", Hash, default);

        Assert.NotNull(path);
        Assert.Equal(3, handler.CallCount);
    }

    [Fact]
    public async Task Ensure_DoesNotPermanentlyFailOnServerError()
    {
        using var tmp = new TempDirectory();
        var handler = new SequenceHandler(HttpStatusCode.ServiceUnavailable);
        var cache = new GameIconCache(new HttpClient(handler), tmp.Path);

        Assert.Null(await cache.EnsureAsync("4162040", Hash, default));
        var afterFirst = handler.CallCount;
        Assert.Equal(3, afterFirst);   // 1 次 + 2 次重试

        // 5xx 不记入"永久失败"，下次打开还能再试
        Assert.Null(await cache.EnsureAsync("4162040", Hash, default));
        Assert.Equal(6, handler.CallCount);
    }

    /// <summary>按顺序返回预设状态码，用尽后重复最后一个（便于模拟持续 5xx）。</summary>
    private sealed class SequenceHandler : HttpMessageHandler
    {
        private readonly Queue<HttpStatusCode> _codes;
        private HttpStatusCode _last = HttpStatusCode.OK;

        public SequenceHandler(params HttpStatusCode[] codes) => _codes = new Queue<HttpStatusCode>(codes);

        public int CallCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            if (_codes.Count > 0)
                _last = _codes.Dequeue();

            return Task.FromResult(new HttpResponseMessage(_last)
            {
                Content = new StringContent("jpegbytes")
            });
        }
    }
}
