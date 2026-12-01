using System.Reflection;

namespace SteamSideload.App.Infrastructure;

/// <summary>
/// 程序自身信息与对外链接。集中一处，避免版本格式和 URL 散落在 XAML 与视图模型里。
/// 名称、版权取自程序集特性（Directory.Build.props 里的 Product / Copyright），
/// 改品牌只需改那一处。
/// </summary>
public static class AppInfo
{
    /// <summary><c>owner/repo</c>，更新检查与各个链接都基于它拼出来。</summary>
    public const string Repository = "0x4b404ec/SteamSideload";

    private static readonly Assembly Self = typeof(AppInfo).Assembly;

    /// <summary>程序集版本，发布时由 CI 用 tag 覆盖成 <c>0.1.0.0</c> 这类四段值。</summary>
    public static Version Version { get; } = Self.GetName().Version ?? new Version(0, 0, 0);

    /// <summary>三段式版本号，如 <c>0.1.0</c>，与发布 tag 一致。</summary>
    public static string VersionText => Version.ToString(3);

    /// <summary>1.0 之前一律标 Beta：功能仍在变，不该让人以为是稳定版。</summary>
    public static string Channel => Version.Major == 0 ? "Beta" : "正式版";

    public static string ProductName { get; } =
        Self.GetCustomAttribute<AssemblyProductAttribute>()?.Product ?? "Steam 侧载助手";

    public static string Copyright { get; } =
        Self.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright ?? "";

    public static string RepositoryUrl => $"https://github.com/{Repository}";

    /// <summary>帮助文档 = README 的「五步用起来」，用户最需要的就是那五步。</summary>
    public static string HelpUrl => $"{RepositoryUrl}#五步用起来";

    public static string IssuesUrl => $"{RepositoryUrl}/issues/new";

    public static string ReleasesUrl => $"{RepositoryUrl}/releases/latest";
}
