namespace SteamSideload.Core.Models;

/// <summary>
/// 持久化到 <c>settings.json</c> 的全部状态。
/// <see cref="SchemaVersion"/> 用于后续结构迁移；v1 写入 1。
/// </summary>
public sealed class AppSettings
{
    public int SchemaVersion { get; set; } = 1;
    public string SteamInstallPath { get; set; } = "";
    public string DefaultLibraryPath { get; set; } = "";
    public string SteamId64 { get; set; } = "";
    public string CurrentPresetName { get; set; } = "";
    public List<CustomManifestPreset> Presets { get; set; } = new();
}
