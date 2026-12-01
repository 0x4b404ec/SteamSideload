using SteamSideload.Core.Services;
using SteamSideload.Core.Tests.TestSupport;
using Xunit;

namespace SteamSideload.Core.Tests;

public class LogSinkTests
{
    [Fact]
    public void Info_AppendsLineWithTimestampAndLevel()
    {
        using var tmp = new TempDirectory();
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 1, 9, 30, 0, TimeSpan.Zero));
        var sink = new LogSink(tmp.Path, clock);
        // 日志时间戳用本地时间（用户看的是本机时钟），因此期望值必须按本地时区换算，
        // 不能直接写死 09:30:00，否则在 UTC+8 的机器上必然失败。
        var expectedStamp = clock.GetLocalNow().ToString("HH:mm:ss");

        sink.Info("生成完成");

        Assert.Contains($"[{expectedStamp}] [INFO] 生成完成", sink.Lines[0]);

        var logFile = Assert.Single(Directory.GetFiles(tmp.Path, "app-*.log"));
        Assert.Contains("生成完成", File.ReadAllText(logFile));
    }

    [Fact]
    public void Error_UsesErrorLevel()
    {
        using var tmp = new TempDirectory();
        var sink = new LogSink(tmp.Path, new ManualTimeProvider());

        sink.Error("失败");

        Assert.Contains("[ERROR] 失败", sink.Lines[0]);
    }

    [Fact]
    public void DefaultDirectory_IsLogsFolderUnderProgramDirectory()
    {
        var sink = new LogSink();

        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "logs"), sink.DirectoryPath);
    }

    [Fact]
    public void Error_TracksCountAndRaisesEvent()
    {
        using var tmp = new TempDirectory();
        var sink = new LogSink(tmp.Path, new ManualTimeProvider());
        var raised = 0;
        sink.ErrorAdded += (_, _) => raised++;

        sink.Info("正常");
        sink.Warn("警告");
        Assert.Equal(0, sink.ErrorCount);
        Assert.False(sink.HasErrors);

        sink.Error("失败一");
        sink.Error("失败二");

        Assert.Equal(2, sink.ErrorCount);
        Assert.True(sink.HasErrors);
        Assert.Equal(2, raised);

        var cleared = 0;
        sink.Cleared += (_, _) => cleared++;
        sink.Clear();

        Assert.Equal(0, sink.ErrorCount);
        Assert.False(sink.HasErrors);
        Assert.Empty(sink.Lines);
        Assert.Equal(1, cleared);
    }

    [Fact]
    public void WritesToDailyFileAndDeletesOldLogs()
    {
        using var tmp = new TempDirectory();
        var old = Path.Combine(tmp.Path, "app-2026-11-01.log");
        File.WriteAllText(old, "old");
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-30));

        var sink = new LogSink(tmp.Path, new ManualTimeProvider(), retentionDays: 7);
        sink.Info("x");

        Assert.False(File.Exists(old));
        Assert.Single(Directory.GetFiles(tmp.Path, "app-*.log"));
    }
}
