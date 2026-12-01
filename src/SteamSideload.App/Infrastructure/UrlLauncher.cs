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
        // 只放行 https：这些地址来自常量，但这条校验挡住将来有人把用户输入传进来的情况
        // （例如 file:// 或自定义协议会被 ShellExecute 当成可执行入口）。
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new ArgumentException($"不是合法的 https 地址：{url}", nameof(url));

        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    }
}
