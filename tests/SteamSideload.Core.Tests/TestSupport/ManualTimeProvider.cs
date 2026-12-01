namespace SteamSideload.Core.Tests.TestSupport;

/// <summary>
/// 可控时间源：备份文件命名与日志轮转依赖时间，测试必须能推进时钟。
/// 默认起点固定为 2026-12-01 09:00 UTC，保证用例可重复。
/// </summary>
public sealed class ManualTimeProvider : TimeProvider
{
    private static readonly DateTimeOffset DefaultStart =
        new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private DateTimeOffset _now;

    public ManualTimeProvider(DateTimeOffset? start = null) => _now = start ?? DefaultStart;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan delta) => _now = _now.Add(delta);
}
