namespace SteamSideload.Core.Models;

/// <summary>
/// 当前安装的形态，决定自动更新该下哪个包。
/// </summary>
public enum UpdateInstallKind
{
    /// <summary>框架依赖：exe 旁边有 <c>SteamSideload.dll</c> 与 WPF UI 等依赖（约 3 MB）。</summary>
    FrameworkDependent,

    /// <summary>自包含单文件：目录里只有 exe（约 66 MB）。</summary>
    SelfContained
}

/// <summary>选中待安装的包。</summary>
/// <param name="Kind">安装形态，与选中的包一致。</param>
/// <param name="Archive">要下载的 zip。</param>
/// <param name="Checksum">同名 <c>.sha256</c> 资产；缺失时为 null（此时不允许自动更新）。</param>
public sealed record UpdatePackage(UpdateInstallKind Kind, ReleaseAsset Archive, ReleaseAsset? Checksum);
