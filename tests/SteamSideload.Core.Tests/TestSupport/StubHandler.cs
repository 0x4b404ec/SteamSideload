using System.Net;
using System.Net.Http;
using System.Text;

namespace SteamSideload.Core.Tests.TestSupport;

/// <summary>
/// 把 HTTP 请求映射到固定响应，或直接抛出异常，用于模拟 steamcmd API 的各种返回。
/// </summary>
public sealed class StubHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
    private int _callCount;

    public StubHandler(HttpStatusCode code, string body)
        : this(_ => new HttpResponseMessage(code)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        })
    {
    }

    public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

    public int CallCount => _callCount;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _callCount);
        return Task.FromResult(_responder(request));
    }
}
