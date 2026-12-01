using System.Net;
using System.Net.Http;

using SteamSideload.Core.Models;
using SteamSideload.Core.Services;
using SteamSideload.Core.Tests.TestSupport;
using Xunit;

namespace SteamSideload.Core.Tests;

/// <summary>
/// 更新检查的四种结局必须严格区分：把"查不到"当成"已是最新"会让人以为自己在用最新版。
/// </summary>
public class UpdateCheckerTests
{
    private static readonly Version Current = new(0, 1, 0, 0);

    private static GithubUpdateChecker Checker(HttpMessageHandler handler) =>
        new(new HttpClient(handler), "owner/repo", Current);

    /// <summary>GitHub Releases API 的返回体只取 tag_name 与 html_url 两个字段。</summary>
    private static string ReleaseJson(string tag, string url = "https://github.com/owner/repo/releases/tag/x") =>
        $$"""{"tag_name":"{{tag}}","html_url":"{{url}}"}""";

    [Theory]
    [InlineData("v0.2.0", true)]
    [InlineData("0.2.0", true)]
    [InlineData("v0.2", true)]          // 缺段按 0 补齐，否则 Version 会把缺失段当 -1 判成"更新"
    [InlineData("v1.0.0", true)]
    [InlineData("v0.1.0", false)]
    [InlineData("v0.0.9", false)]
    [InlineData("v0.1.1-beta.1", true)] // 后缀只用于展示，比较的是核心版本 0.1.1
    public async Task TagComparingToCurrent_ProducesExpectedStatus(string tag, bool expectNewer)
    {
        var result = await Checker(new StubHandler(HttpStatusCode.OK, ReleaseJson(tag))).CheckAsync(default);

        Assert.Equal(expectNewer ? UpdateCheckStatus.UpdateAvailable : UpdateCheckStatus.UpToDate, result.Status);
    }

    [Fact]
    public async Task NewerRelease_ReturnsVersionAndPageUrl()
    {
        var result = await Checker(new StubHandler(HttpStatusCode.OK,
            ReleaseJson("v0.2.0", "https://github.com/owner/repo/releases/tag/v0.2.0"))).CheckAsync(default);

        Assert.Equal(UpdateCheckStatus.UpdateAvailable, result.Status);
        Assert.Equal("0.2.0", result.LatestVersion);
        Assert.Equal("https://github.com/owner/repo/releases/tag/v0.2.0", result.ReleaseUrl);
        Assert.Null(result.Detail);
    }

    [Fact]
    public async Task PrivateRepository_ReturnsReleaseNotFound()
    {
        // GitHub 对私有仓库的匿名请求就是 404；必须报"找不到发布页"，不能当成已最新。
        var result = await Checker(new StubHandler(HttpStatusCode.NotFound, """{"message":"Not Found"}"""))
            .CheckAsync(default);

        Assert.Equal(UpdateCheckStatus.ReleaseNotFound, result.Status);
    }

    [Fact]
    public async Task ServerError_ReturnsFailedWithStatusCode()
    {
        var result = await Checker(new StubHandler(HttpStatusCode.InternalServerError, "{}")).CheckAsync(default);

        Assert.Equal(UpdateCheckStatus.Failed, result.Status);
        Assert.Contains("500", result.Detail);
    }

    [Fact]
    public async Task MalformedJson_ReturnsFailed()
    {
        var result = await Checker(new StubHandler(HttpStatusCode.OK, "not json")).CheckAsync(default);

        Assert.Equal(UpdateCheckStatus.Failed, result.Status);
    }

    [Fact]
    public async Task MissingTagName_ReturnsFailed()
    {
        var result = await Checker(new StubHandler(HttpStatusCode.OK, """{"html_url":"https://example.com"}"""))
            .CheckAsync(default);

        Assert.Equal(UpdateCheckStatus.Failed, result.Status);
        Assert.Contains("tag_name", result.Detail);
    }

    [Fact]
    public async Task NetworkFailure_ReturnsFailedInsteadOfThrowing()
    {
        var result = await Checker(new StubHandler(_ => throw new HttpRequestException("连接被重置")))
            .CheckAsync(default);

        Assert.Equal(UpdateCheckStatus.Failed, result.Status);
        Assert.Contains("连接被重置", result.Detail);
    }

    [Fact]
    public async Task Cancellation_ReturnsFailedWithTimeoutMessage()
    {
        // 界面用 CancellationToken 控制超时；取消必须变成"失败"，不能一直转圈。
        var result = await Checker(new StubHandler(_ => throw new OperationCanceledException()))
            .CheckAsync(default);

        Assert.Equal(UpdateCheckStatus.Failed, result.Status);
        Assert.Contains("超时", result.Detail!);
    }

    [Theory]
    [InlineData("v0.2.0", "0.2.0")]
    [InlineData("V1.2.3", "1.2.3")]
    [InlineData("0.2", "0.2.0")]
    [InlineData("v0.2.0-beta.1", "0.2.0")]
    [InlineData("v0.2.0+build.5", "0.2.0")]
    public void ParseTagVersion_NormalizesTag(string tag, string expected)
    {
        Assert.Equal(expected, GithubUpdateChecker.ParseTagVersion(tag)!.ToString(3));
    }

    [Theory]
    [InlineData("")]
    [InlineData("latest")]
    [InlineData("v")]
    [InlineData("v0.x.0")]
    [InlineData("v0.1.0.0.1")]
    public void ParseTagVersion_RejectsUnparsableTags(string tag) =>
        Assert.Null(GithubUpdateChecker.ParseTagVersion(tag));
}
