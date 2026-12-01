using SteamSideload.Core.Models;

namespace SteamSideload.Core.Services;

/// <summary>
/// 写入策略。<paramref name="OverwriteExisting"/> 为 false 时，目标 ACF 已存在即抛异常；
/// <paramref name="BackupExisting"/> 为 true 时，覆盖前先复制一份 <c>.bak.&lt;时间戳&gt;</c>。
/// </summary>
public sealed record WriteOptions(bool BackupExisting, bool OverwriteExisting);

/// <summary>
/// <see cref="IAppManifestWriter.Write"/> 的结果。
/// </summary>
/// <param name="AcfPath">写出的 ACF 完整路径。</param>
/// <param name="BackupPath">覆盖前生成的备份路径；未覆盖或未备份时为 null。</param>
/// <param name="Overwritten">目标文件此前已存在（本次被替换）。</param>
/// <param name="Placeholder">占位目录/文件的结果。</param>
public sealed record WriteOutcome(
    string AcfPath,
    string? BackupPath,
    bool Overwritten,
    PlaceholderOutcome Placeholder);

public interface IAppManifestWriter
{
    /// <summary>
    /// 写出 ACF 并准备占位文件。
    /// 前置条件（Steam 已退出、用户已确认覆盖）由调用方保证。
    /// </summary>
    WriteOutcome Write(AcfRequest request, string libraryPath, string placeholderRelPath, WriteOptions options);
}

/// <summary>
/// ACF 落盘实现。备份失败时抛出且不触碰原文件，避免"备份没成但已覆盖"。
/// </summary>
public sealed class AppManifestWriter : IAppManifestWriter
{
    private static readonly System.Text.UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly TimeProvider _clock;
    private readonly int _backupRetention;

    /// <param name="clock">备份时间戳来源；测试注入 <c>ManualTimeProvider</c>。</param>
    /// <param name="backupRetention">保留的备份份数，超出的从最旧开始删除。</param>
    public AppManifestWriter(TimeProvider? clock = null, int backupRetention = 5)
    {
        _clock = clock ?? TimeProvider.System;
        _backupRetention = Math.Max(0, backupRetention);
    }

    public WriteOutcome Write(AcfRequest request, string libraryPath, string placeholderRelPath, WriteOptions options)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(libraryPath);

        var steamAppsPath = Path.Combine(libraryPath, "steamapps");
        if (!Directory.Exists(steamAppsPath))
            throw new DirectoryNotFoundException($"Steam 库缺少 steamapps 目录：{steamAppsPath}");

        var acfPath = Path.Combine(steamAppsPath, $"appmanifest_{request.AppId.Trim()}.acf");
        var existed = File.Exists(acfPath);

        if (existed && !options.OverwriteExisting)
            throw new InvalidOperationException($"配置文件已存在且未允许覆盖：{acfPath}");

        string? backupPath = null;
        if (existed && options.BackupExisting)
        {
            // 先备份后写入：备份失败直接抛出，原文件保持原样。
            backupPath = CopyToBackup(acfPath);
        }

        File.WriteAllText(acfPath, AcfContentBuilder.Build(request), Utf8NoBom);

        var placeholder = PlaceholderService.Ensure(libraryPath, request.InstallDir, placeholderRelPath);

        if (existed)
            PurgeOldBackups(acfPath);

        return new WriteOutcome(acfPath, backupPath, existed, placeholder);
    }

    private string CopyToBackup(string acfPath)
    {
        var stamp = _clock.GetUtcNow().ToString("yyyyMMddHHmmss");
        var candidate = $"{acfPath}.bak.{stamp}";
        for (var i = 1; File.Exists(candidate); i++)
            candidate = $"{acfPath}.bak.{stamp}-{i}";

        File.Copy(acfPath, candidate, overwrite: false);
        return candidate;
    }

    private void PurgeOldBackups(string acfPath)
    {
        if (_backupRetention <= 0)
        {
            foreach (var file in Directory.GetFiles(Path.GetDirectoryName(acfPath)!, Path.GetFileName(acfPath) + ".bak.*"))
                File.Delete(file);
            return;
        }

        var backups = Directory
            .GetFiles(Path.GetDirectoryName(acfPath)!, Path.GetFileName(acfPath) + ".bak.*")
            .OrderBy(File.GetLastWriteTimeUtc)
            .ThenBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var stale in backups.Take(Math.Max(0, backups.Count - _backupRetention)))
            File.Delete(stale);
    }
}
