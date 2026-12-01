using System.Collections.ObjectModel;
using System.Text;

namespace SteamSideload.Core.Services;

/// <summary>
/// 会话日志：内存集合（界面直接绑定）+ 按天落盘的文本文件。
/// 文件和配置一样放在程序目录下，整个文件夹可整体带走。
/// 写盘失败只吞掉异常——日志本身不能成为崩溃源。
/// </summary>
public sealed class LogSink : ILogSink
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly string _directory;
    private readonly TimeProvider _clock;
    private readonly int _retentionDays;
    private int _errorCount;

    /// <summary>本会话累计的错误条数，用于右下角错误提示。</summary>
    public int ErrorCount => Volatile.Read(ref _errorCount);

    public bool HasErrors => ErrorCount > 0;

    /// <summary>每写入一条 ERROR 触发一次，界面据此显示错误入口。</summary>
    public event EventHandler? ErrorAdded;

    /// <summary>日志被清空（含错误计数归零）时触发。</summary>
    public event EventHandler? Cleared;

    /// <summary>清空本次会话日志并把错误计数归零。</summary>
    public void Clear()
    {
        Lines.Clear();
        Interlocked.Exchange(ref _errorCount, 0);
        Cleared?.Invoke(this, EventArgs.Empty);
    }

    /// <param name="logDirectory">日志目录；默认 <c>&lt;程序目录&gt;\logs</c>。</param>
    /// <param name="clock">时间源；决定文件名与行时间戳，测试可注入。</param>
    /// <param name="retentionDays">保留天数，启动时清理更早的日志。</param>
    public LogSink(string? logDirectory = null, TimeProvider? clock = null, int retentionDays = 7)
    {
        _directory = string.IsNullOrWhiteSpace(logDirectory) ? DefaultDirectory() : logDirectory;
        _clock = clock ?? TimeProvider.System;
        _retentionDays = Math.Max(1, retentionDays);

        PurgeOldLogs();
    }

    /// <summary>日志目录的绝对路径，供界面/错误提示展示。</summary>
    public string DirectoryPath => _directory;

    /// <summary>本次会话的全部日志行，最近的在末尾。</summary>
    public ObservableCollection<string> Lines { get; } = new();

    public void Info(string message) => Write("INFO", message);

    public void Warn(string message) => Write("WARN", message);

    public void Error(string message)
    {
        Write("ERROR", message);
        Interlocked.Increment(ref _errorCount);
        ErrorAdded?.Invoke(this, EventArgs.Empty);
    }

    private void Write(string level, string message)
    {
        var now = _clock.GetLocalNow();
        var line = $"[{now:HH:mm:ss}] [{level}] {message}";

        Lines.Add(line);

        try
        {
            Directory.CreateDirectory(_directory);
            File.AppendAllText(Path.Combine(_directory, $"app-{now:yyyyMMdd}.log"), line + Environment.NewLine, Utf8NoBom);
        }
        catch
        {
            // 磁盘只读 / 权限不足时放弃落盘，界面仍然看得到。
        }
    }

    private void PurgeOldLogs()
    {
        try
        {
            if (!Directory.Exists(_directory))
                return;

            var cutoff = _clock.GetUtcNow().AddDays(-_retentionDays);
            foreach (var file in Directory.GetFiles(_directory, "app-*.log"))
            {
                if (File.GetLastWriteTimeUtc(file) < cutoff.UtcDateTime)
                    File.Delete(file);
            }
        }
        catch
        {
            // 清理失败不影响本次会话记录。
        }
    }

    private static string DefaultDirectory() =>
        Path.Combine(AppContext.BaseDirectory, "logs");
}
