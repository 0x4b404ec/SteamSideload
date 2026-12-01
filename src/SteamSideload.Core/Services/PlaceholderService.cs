using SteamSideload.Core.Validation;

namespace SteamSideload.Core.Services;

/// <summary>
/// <see cref="PlaceholderService.Ensure"/> 的结果，供调用方写日志。
/// </summary>
/// <param name="GameDirPath">common\&lt;安装目录名&gt; 的完整路径。</param>
/// <param name="ExePath">占位可执行文件的完整路径。</param>
/// <param name="DirCreated">是否新建了游戏目录或其子目录。</param>
/// <param name="ExeCreated">是否新建了占位文件；false 表示已存在并跳过。</param>
public sealed record PlaceholderOutcome(
    string GameDirPath,
    string ExePath,
    bool DirCreated,
    bool ExeCreated);

/// <summary>
/// 在 Steam 库中准备游戏目录与占位可执行文件。
/// 占位文件只用于让 Steam 判定"已安装"，绝不覆盖用户的真实文件。
/// </summary>
public static class PlaceholderService
{
    /// <summary>
    /// 确保 <c>steamapps\common\&lt;installDir&gt;\&lt;exeRelPath&gt;</c> 存在。
    /// <paramref name="installDir"/> 必须是单段目录名（防止 <c>..</c> 把文件写到库根目录），
    /// <paramref name="exeRelPath"/> 允许子目录，但解析后必须仍在 common 之下。
    /// </summary>
    public static PlaceholderOutcome Ensure(string libraryPath, string installDir, string exeRelPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(libraryPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(installDir);
        ArgumentException.ThrowIfNullOrWhiteSpace(exeRelPath);

        if (!PlaceholderNameValidator.TryValidateDirectoryName(installDir, out var dirError))
            throw new ArgumentException(dirError, nameof(installDir));

        var commonDir = Path.GetFullPath(Path.Combine(libraryPath, "steamapps", "common"));
        var gameDir = Path.GetFullPath(Path.Combine(commonDir, installDir));
        var exePath = Path.GetFullPath(Path.Combine(gameDir, exeRelPath));

        // 边界以 common 为基准，而不是以 gameDir 为基准：后者等于让 installDir 自己决定边界。
        var boundary = commonDir + Path.DirectorySeparatorChar;
        if (!exePath.StartsWith(boundary, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("占位文件路径必须位于 steamapps\\common 之下。", nameof(exeRelPath));

        var dirCreated = false;
        if (!Directory.Exists(gameDir))
        {
            Directory.CreateDirectory(gameDir);
            dirCreated = true;
        }

        var exeParent = Path.GetDirectoryName(exePath)!;
        if (!Directory.Exists(exeParent))
        {
            Directory.CreateDirectory(exeParent);
            dirCreated = true;
        }

        var exeCreated = false;
        if (!File.Exists(exePath))
        {
            using var _ = File.Create(exePath);
            exeCreated = true;
        }

        return new PlaceholderOutcome(gameDir, exePath, dirCreated, exeCreated);
    }
}
