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

        sink.Info("生成完成");

        Assert.Contains("[09:30:00] [INFO] 生成完成", sink.Lines[0]);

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
