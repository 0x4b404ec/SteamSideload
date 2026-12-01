using System.Net;
using System.Net.Http;

using SteamSideload.Core.Services;
using SteamSideload.Core.Tests.TestSupport;
using Xunit;

namespace SteamSideload.Core.Tests;

public class SteamDbClientTests
{
    private static SteamDbClient Client(string body, HttpStatusCode code = HttpStatusCode.OK) =>
        new(new HttpClient(new StubHandler(code, body)));

    [Fact]
    public async Task FetchAsync_MapsAllFields()
    {
        const string body = """
            {"status":"success","data":{"3513350":{
              "common":{"name":"Wuthering Waves"},
              "config":{"installdir":"Wuthering Waves","launch":{"0":{"executable":"launcher.exe"}}},
              "depots":{"branches":{"public":{"buildid":"26726998"}},
                        "3513351":{"manifests":{"public":{"gid":"7140971755236343187"}}}}}}}
            """;

        var info = await Client(body).FetchAsync("3513350", "3513351", default);

        Assert.NotNull(info);
        Assert.Equal("Wuthering Waves", info!.AppName);
        Assert.Equal("Wuthering Waves", info.InstallDir);
        Assert.Equal("launcher.exe", info.DefaultExecutable);
        Assert.Equal("26726998", info.BuildId);
        Assert.Equal("7140971755236343187", info.Manifest);
    }

    [Fact]
    public async Task FetchAsync_ReturnsEmptyExecutableWhenLaunchMissing()
    {
        const string body = """
            {"status":"success","data":{"1":{"common":{"name":"Tool"},"config":{"installdir":"Tool"},
              "depots":{"branches":{"public":{"buildid":"5"}},"2":{"manifests":{"public":{"gid":"9"}}}}}}}
            """;

        var info = await Client(body).FetchAsync("1", "2", default);

        Assert.NotNull(info);
        Assert.Equal("", info!.DefaultExecutable);
        Assert.Equal("5", info.BuildId);
        Assert.Equal("9", info.Manifest);
    }

    [Theory]
    [InlineData("{\"status\":\"error\"}", HttpStatusCode.OK)]
    [InlineData("not json", HttpStatusCode.OK)]
    [InlineData("{}", HttpStatusCode.InternalServerError)]
    public async Task FetchAsync_ReturnsNullOnBadResponse(string body, HttpStatusCode code)
    {
        Assert.Null(await Client(body, code).FetchAsync("1", "2", default));
    }

    [Fact]
    public async Task FetchAsync_ReturnsNullOnTimeout()
    {
        var http = new HttpClient(new StubHandler(_ => throw new TaskCanceledException()));

        Assert.Null(await new SteamDbClient(http).FetchAsync("1", "2", default));
    }
}
