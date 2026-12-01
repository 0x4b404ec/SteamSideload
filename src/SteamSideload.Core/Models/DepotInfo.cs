namespace SteamSideload.Core.Models;

/// <summary>
/// 从 steamcmd API 汇总出的 App 信息。
/// <paramref name="DefaultExecutable"/> 缺失时为空串（不是 null）：调用方据此决定
/// "保留用户已填的占位名"而不是清空。
/// </summary>
public sealed record DepotInfo(
    string AppName,
    string InstallDir,
    string DefaultExecutable,
    string BuildId,
    string Manifest);
