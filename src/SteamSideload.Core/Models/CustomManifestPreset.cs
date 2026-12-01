namespace SteamSideload.Core.Models;

/// <summary>
/// 一条自定义 Manifest 预设：一个游戏的全部登记参数。
/// 预设是唯一数据源，界面表单只是它在内存中的编辑副本。
/// </summary>
public sealed class CustomManifestPreset
{
    public string Name { get; set; } = "默认";
    public string AppId { get; set; } = "";
    public string DepotId { get; set; } = "";
    public string BuildId { get; set; } = "";
    public string Manifest { get; set; } = "";
    public string GameDisplayName { get; set; } = "";
    public string InstallDir { get; set; } = "";

    /// <summary>真实游戏 exe 完整路径，用于拼接启动命令。</summary>
    public string GameExecutablePath { get; set; } = "";

    /// <summary>
    /// 旧版本的「游戏启动器」路径。界面已移除该功能，字段保留仅为兼容既有 settings.json
    /// （删掉字段会让旧配置在下次保存时丢失这个值）。
    /// </summary>
    public string LauncherExecutablePath { get; set; } = "";

    /// <summary>启动参数（可空），拼接在 exe 之后、<c>%command%</c> 之前。</summary>
    public string LaunchArguments { get; set; } = "";

    /// <summary>Steam 占位文件名，相对 <c>common\&lt;安装目录名&gt;</c>。</summary>
    public string PlaceholderFileName { get; set; } = "";

    public string Language { get; set; } = "schinese";

    /// <summary>
    /// 旧版本的「目标库」覆盖值。界面已移除「目标库」卡片，生成时统一使用设置页的默认库；
    /// 字段保留仅为兼容既有 settings.json。
    /// </summary>
    public string TargetLibraryPath { get; set; } = "";

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.Now;
}
