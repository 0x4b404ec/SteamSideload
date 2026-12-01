namespace SteamSideload.Core.Models;

/// <summary>
/// 一个 Steam 库：<paramref name="RootPath"/> 为库根目录（含 steamapps），
/// <paramref name="SteamAppsPath"/> 为 ACF 所在目录。
/// </summary>
public sealed record LibraryInfo(string RootPath, string SteamAppsPath);

/// <summary>
/// Steam 环境探测结果。探测失败的项以空值表达，不抛异常：
/// 用户可能装的是非标准路径，或注册表被清理过。
/// </summary>
/// <param name="SteamInstallPath">Steam 安装目录；未探测到时为 null。</param>
/// <param name="SteamExePath">steam.exe 完整路径；未探测到时为空串。</param>
/// <param name="Libraries">可用库列表，按探测顺序去重。</param>
public sealed record SteamEnvironment(
    string? SteamInstallPath,
    string SteamExePath,
    IReadOnlyList<LibraryInfo> Libraries);

/// <summary>
/// 库中已存在的一个 ACF 条目，用于生成前检测 AppID 冲突。
/// </summary>
public sealed record InstalledApp(string AppId, string Name, string AcfPath);
