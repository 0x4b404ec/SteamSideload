namespace SteamSideload.Core.Models;

/// <summary>
/// 生成 <c>appmanifest_&lt;AppID&gt;.acf</c> 所需的全部参数。
/// 字段与 ACF 模板一一对应；<see cref="Language"/> 为空时按 <c>schinese</c> 处理。
/// </summary>
public sealed record AcfRequest(
    string AppId,
    string DepotId,
    string DisplayName,
    string InstallDir,
    string BuildId,
    string Manifest,
    string Language,
    string SteamExePath,
    string LastOwner,
    long DownloadBytes = 0);
