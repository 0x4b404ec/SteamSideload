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

    /// <summary>半条命 2 的真实结构：221 主内容 / 222 Windows / 231 简中 / 228989 共享运行库。</summary>
    private const string HalfLife2 = """
        {"status":"success","data":{"220":{
          "common":{"name":"Half-Life 2","clienticon":"324b323045b09bace182f928f4104dfcd93cb7f3"},
          "config":{"installdir":"Half-Life 2","launch":{"0":{"executable":"hl2.exe"}}},
          "depots":{"branches":{"public":{"buildid":"19307283"}},
            "228989":{"manifests":{"public":{"gid":"1","size":"0"}}},
            "221":{"manifests":{"public":{"gid":"4622516436473900521","size":"5437140737"}}},
            "222":{"config":{"oslist":"windows"},"manifests":{"public":{"gid":"6432688940779947022","size":"333424562"}}},
            "231":{"config":{"language":"schinese"},"manifests":{"public":{"gid":"6094809064806846880","size":"777664596"}}}
          },
          "extended":{"developer":"Valve","homepage":"https://www.half-life.com/"}}}}
        """;

    [Fact]
    public async Task FetchByApp_ReadsHomepageFromExtendedSection()
    {
        // 官网只在 extended.homepage 里，common 下面没有这个字段。
        var lookup = await Client(HalfLife2).FetchByAppAsync("220", default);

        Assert.Equal("https://www.half-life.com/", lookup!.Homepage);
    }

    [Fact]
    public async Task FetchByApp_HomepageIsEmptyWhenExtendedMissing()
    {
        const string minimal = """
            {"status":"success","data":{"1":{
              "common":{"name":"X","clienticon":"h"},
              "config":{"installdir":"X"},
              "depots":{"branches":{"public":{"buildid":"1"}},
                "10":{"manifests":{"public":{"gid":"2","size":"3"}}}}
            }}}
            """;

        var lookup = await Client(minimal).FetchByAppAsync("1", default);

        Assert.Equal("", lookup!.Homepage);
    }

    [Fact]
    public async Task FetchByApp_MapsCommonFields()
    {
        var lookup = await Client(HalfLife2).FetchByAppAsync("220", default);

        Assert.NotNull(lookup);
        Assert.Equal("Half-Life 2", lookup!.AppName);
        Assert.Equal("Half-Life 2", lookup.InstallDir);
        Assert.Equal("hl2.exe", lookup.DefaultExecutable);
        Assert.Equal("19307283", lookup.BuildId);
    }

    [Fact]
    public async Task FetchByApp_ReadsClientIconHash()
    {
        var lookup = await Client(HalfLife2).FetchByAppAsync("220", default);

        Assert.Equal("324b323045b09bace182f928f4104dfcd93cb7f3", lookup!.ClientIconHash);
    }

    [Fact]
    public async Task FetchByApp_PrefersBaseContentDepot()
    {
        var lookup = await Client(HalfLife2).FetchByAppAsync("220", default);

        // 221 无语言/平台限定且体积最大，应当排在首位并自动选中。
        Assert.Equal("221", lookup!.PrimaryDepotId);
        Assert.Equal("4622516436473900521", lookup.PrimaryManifest);
        Assert.Equal(3, lookup.Depots.Count);
    }

    [Fact]
    public async Task FetchByApp_ExcludesSharedRedistributables()
    {
        var lookup = await Client(HalfLife2).FetchByAppAsync("220", default);

        Assert.DoesNotContain(lookup!.Depots, d => d.DepotId == "228989");
    }

    [Fact]
    public async Task FetchByApp_OrdersCandidatesForUi()
    {
        var lookup = await Client(HalfLife2).FetchByAppAsync("220", default);

        Assert.Equal("221", lookup!.Depots[0].DepotId);
        // 有平台/语言限制的排在后面，且保留语言标识供界面展示。
        Assert.Contains(lookup.Depots, d => d.DepotId == "231" && d.Language == "schinese");
        Assert.Contains(lookup.Depots, d => d.DepotId == "222" && d.OsList == "windows");
    }

    [Fact]
    public async Task FetchByApp_ReturnsNullWhenNoDepots()
    {
        const string body = """
            {"status":"success","data":{"1":{"common":{"name":"Tool"},"config":{"installdir":"Tool"},
              "depots":{"branches":{"public":{"buildid":"5"}}}}}}
            """;

        Assert.Null(await Client(body).FetchByAppAsync("1", default));
    }

    [Theory]
    [InlineData("{\"status\":\"error\"}", HttpStatusCode.OK)]
    [InlineData("not json", HttpStatusCode.OK)]
    [InlineData("{}", HttpStatusCode.InternalServerError)]
    public async Task FetchByApp_ReturnsNullOnBadResponse(string body, HttpStatusCode code)
    {
        Assert.Null(await Client(body, code).FetchByAppAsync("1", default));
    }

    [Fact]
    public async Task FetchByApp_ReturnsNullOnTimeout()
    {
        var http = new HttpClient(new StubHandler(_ => throw new TaskCanceledException()));

        Assert.Null(await new SteamDbClient(http).FetchByAppAsync("1", default));
    }
}
