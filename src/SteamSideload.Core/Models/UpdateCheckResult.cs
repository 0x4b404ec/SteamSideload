namespace SteamSideload.Core.Models;

/// <summary>
/// 检查更新的四种结局。界面对每一种必须给不同措辞：
/// 「查不到」和「已是最新」是两件事，合并会让人以为自己在用最新版。
/// </summary>
public enum UpdateCheckStatus
{
    /// <summary>远端版本不高于当前版本。</summary>
    UpToDate,

    /// <summary>远端版本高于当前版本。</summary>
    UpdateAvailable,

    /// <summary>
    /// 发布页返回 404。GitHub 对私有仓库的匿名请求一律 404，
    /// 也可能是仓库还没有任何 Release——两种情况界面都给"暂时无法检查"。
    /// </summary>
    ReleaseNotFound,

    /// <summary>网络失败、超时、非 2xx、返回体不是预期 JSON 或版本号无法解析。</summary>
    Failed
}

/// <summary>一次更新检查的结果。</summary>
/// <param name="Status">结局，决定界面文案。</param>
/// <param name="LatestVersion">远端版本号（已去掉 v 前缀、去掉预发布后缀），不可用时为 null。</param>
/// <param name="ReleaseUrl">远端 Release 页面地址，用于"打开下载页"。</param>
/// <param name="Detail">失败原因（HTTP 状态、异常消息等），供提示用；成功时为 null。</param>
public sealed record UpdateCheckResult(
    UpdateCheckStatus Status,
    string? LatestVersion = null,
    string? ReleaseUrl = null,
    string? Detail = null);
