namespace SteamSideload.App.Infrastructure;

/// <summary>
/// 游戏信息区两个外链的地址规则。抽出来是为了能单测：
/// 页面上的按钮只负责取 AppID，再调用这里拼地址。
/// </summary>
public static class SteamDbLinks
{
    /// <summary>SteamDB 的 App 页面，形如 <c>https://steamdb.info/app/4162040/</c>。</summary>
    public static string AppPage(string appId) => $"https://steamdb.info/app/{appId.Trim()}/";

    /// <summary>SteamDB 的 extended 页——homepage 一行就在这一页。</summary>
    public static string ExtendedPage(string appId) => $"{AppPage(appId)}extended/";

    /// <summary>
    /// 游戏官网。取不到、或拿到的不是合法 http(s) 地址时回落到 SteamDB 的 extended 页，
    /// 保证按钮永远有去处，不会点了没反应。
    /// </summary>
    /// <remarks>
    /// homepage 来自远端数据，必须校验协议：<c>ShellExecute</c> 会把 <c>file:</c>
    /// 或自定义协议当成本地程序的启动入口。
    /// </remarks>
    public static string HomepageOrExtended(string appId, string? homepage) =>
        NormalizeHomepage(homepage) ?? ExtendedPage(appId);

    private static string? NormalizeHomepage(string? raw)
    {
        var value = (raw ?? "").Trim();
        if (value.Length == 0)
            return null;

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
            return null;

        return uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps
            ? uri.AbsoluteUri
            : null;
    }
}
