using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace SteamSideload.App.Infrastructure;

/// <param name="StagingDirectory">新版本解压后的目录，同时也是更新器自己的运行目录。</param>
/// <param name="TargetDirectory">要被覆盖的安装目录。</param>
/// <param name="TargetProcessId">等待退出的旧进程。</param>
internal sealed record UpdateApplyRequest(
    string StagingDirectory,
    string TargetDirectory,
    int TargetProcessId);

/// <summary>
/// <c>--apply-update</c>：由「暂存区里的新版本」执行的更新器逻辑。
/// </summary>
/// <remarks>
/// 为什么由新版本自己当更新器：暂存区在 <c>%TEMP%</c>，目标目录里没有任何文件被这个进程锁住，
/// 所以可以放心覆盖 exe 与 dll；同时不需要额外携带运行时或生成批处理脚本。
/// 这条路径必须在单实例守卫之前处理，否则会被当成"第二个实例"。
/// </remarks>
internal static class UpdateApplyCommand
{
    public const string Switch = "--apply-update";

    /// <summary>重启后要清理的目录名（相对目标目录）。</summary>
    private const string BackupDirectoryName = ".update-backup";

    /// <summary>旧进程最多等这么久；超时说明它没退干净，宁可放弃也不覆盖。</summary>
    private static readonly TimeSpan WaitForExitTimeout = TimeSpan.FromSeconds(30);

    public static bool TryParse(string[] args, out UpdateApplyRequest request)
    {
        request = null!;

        var index = Array.IndexOf(args, Switch);
        if (index < 0 || index + 3 >= args.Length)
            return false;

        var staging = args[index + 1];
        var target = args[index + 2];

        if (!int.TryParse(args[index + 3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var pid))
            return false;

        if (!Directory.Exists(staging) || !Directory.Exists(target))
            return false;

        request = new UpdateApplyRequest(Path.GetFullPath(staging), Path.GetFullPath(target), pid);
        return true;
    }

    /// <summary>返回 0 表示成功替换并已拉起新版本；其它值表示失败（错误已写进日志）。</summary>
    public static int Run(UpdateApplyRequest request)
    {
        var logPath = Path.Combine(request.TargetDirectory, "logs", "update.log");
        var log = new List<string>();
        void Trace(string message) => log.Add($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}");

        try
        {
            Trace($"更新器启动：staging={request.StagingDirectory} target={request.TargetDirectory} pid={request.TargetProcessId}");

            if (!WaitForTargetExit(request.TargetProcessId, out var waitNote))
            {
                Trace(waitNote);
                WriteLog(logPath, log);
                return 2;
            }

            Trace(waitNote);
            Merge(request.StagingDirectory, request.TargetDirectory, Trace);
            WriteLog(logPath, log);

            // 替换完成后再启动新版本；启动失败要留下记录，但不回滚（文件已经是新的）。
            var exe = Path.Combine(request.TargetDirectory, "SteamSideload.exe");
            Process.Start(new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                WorkingDirectory = request.TargetDirectory
            });

            Trace("已拉起新版本");
            WriteLog(logPath, log);
            return 0;
        }
        catch (Exception ex)
        {
            Trace($"失败：{ex}");
            WriteLog(logPath, log);
            return 3;
        }
    }

    private static bool WaitForTargetExit(int processId, out string note)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            if (process.WaitForExit(WaitForExitTimeout))
            {
                note = $"旧进程 {processId} 已退出";
                return true;
            }

            note = $"等待旧进程 {processId} 超时，放弃更新";
            return false;
        }
        catch (ArgumentException)
        {
            // 进程已经不存在，正是我们想要的。
            note = "旧进程已不存在，直接开始替换";
            return true;
        }
    }

    /// <summary>备份 → 覆盖 → 失败回滚。抽成独立方法便于直接测文件替换逻辑。</summary>
    internal static void Merge(string stagingDirectory, string targetDirectory, Action<string> trace)
    {
        var backupRoot = Path.Combine(targetDirectory, BackupDirectoryName);
        DeleteDirectoryQuietly(backupRoot);
        Directory.CreateDirectory(backupRoot);

        var files = CollectMergeFiles(stagingDirectory);
        trace($"待覆盖 {files.Count} 个文件");

        var backedUp = new List<string>();
        try
        {
            // 先全部备份，再开始覆盖：中途失败时能回到改动前的状态。
            foreach (var relative in files)
            {
                var target = Path.Combine(targetDirectory, relative);
                if (!File.Exists(target))
                    continue;

                var backup = Path.Combine(backupRoot, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                File.Copy(target, backup, overwrite: true);
                backedUp.Add(relative);
            }

            foreach (var relative in files)
            {
                var source = Path.Combine(stagingDirectory, relative);
                var target = Path.Combine(targetDirectory, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(source, target, overwrite: true);
            }

            trace($"覆盖完成（备份 {backedUp.Count} 个）");
        }
        catch (Exception ex)
        {
            trace($"覆盖失败，开始回滚：{ex.Message}");
            foreach (var relative in backedUp)
            {
                try
                {
                    var backup = Path.Combine(backupRoot, relative);
                    var target = Path.Combine(targetDirectory, relative);
                    File.Copy(backup, target, overwrite: true);
                }
                catch (Exception restoreError)
                {
                    // 回滚也失败时必须留下可人工恢复的线索。
                    trace($"回滚 {relative} 失败：{restoreError.Message}（备份在 {backupRoot}）");
                }
            }

            throw;
        }
    }

    /// <summary>
    /// 只覆盖新版本自带的文件；用户数据（配置、日志）与本次的备份目录一律跳过。
    /// 这样即使新版本删掉了某个旧文件，也不会误删用户的东西。
    /// </summary>
    private static List<string> CollectMergeFiles(string stagingDirectory)
    {
        var result = new List<string>();

        foreach (var file in Directory.EnumerateFiles(stagingDirectory, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(stagingDirectory, file);
            var firstSegment = relative.Split(Path.DirectorySeparatorChar, '/')[0];

            if (IsProtected(firstSegment))
                continue;

            result.Add(relative);
        }

        return result;
    }

    private static bool IsProtected(string firstSegment) =>
        string.Equals(firstSegment, "config", StringComparison.OrdinalIgnoreCase)
        || string.Equals(firstSegment, "logs", StringComparison.OrdinalIgnoreCase)
        || firstSegment.StartsWith(".update", StringComparison.OrdinalIgnoreCase);

    private static void DeleteDirectoryQuietly(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch
        {
            // 删不掉旧备份不影响本次更新，后面还会再建。
        }
    }

    private static void WriteLog(string path, IEnumerable<string> lines)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.AppendAllLines(path, lines);
        }
        catch
        {
            // 日志写不进去也不能让更新失败。
        }
    }
}
