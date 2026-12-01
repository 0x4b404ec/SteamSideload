using System.Diagnostics;

namespace SteamSideload.App.Infrastructure;

public interface IUrlLauncher
{
    /// <summary>
    /// 用系统默认浏览器打开 <paramref name="url"/>。
    /// 只接受 https 绝对地址；不合法或启动失败时抛异常，由调用方决定怎么提示。
    /// </summary>
    void Open(string url);
}

/// <summary>走 <c>ShellExecute</c>，即交给系统默认浏览器。</summary>
public sealed class ShellUrlLauncher : IUrlLauncher
{
    public void Open(string url)
    {
        // 只放行 http/https：这些地址可能来自远端数据（游戏官网），而 ShellExecute
        // 会把 file: 或自定义协议当成本地程序的启动入口。
        // （Uri.UriSchemeHttps 是 static readonly，不能写进模式匹配，只能逐个比较。）
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            throw new ArgumentException($"不是合法的 http/https 地址：{url}", nameof(url));
        }

        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    }
}
