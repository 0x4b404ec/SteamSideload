using System.Diagnostics;

namespace SteamSideload.Core.Services;

public interface ISteamProcessGuard
{
    /// <summary>steam.exe 是否在运行。</summary>
    bool IsSteamRunning();
}

/// <summary>
/// 检测 Steam 是否正在运行。Steam 退出时会把内存中的 AppState 回写到 ACF，
/// 运行期间写盘等于白写，因此生成前必须检查。
/// 检测本身失败（权限/进程枚举异常）时返回 false：宁可让用户继续，也不误拦。
/// </summary>
public sealed class SteamProcessGuard : ISteamProcessGuard
{
    private readonly Func<IEnumerable<string>> _processNameProvider;

    public SteamProcessGuard()
        : this(SystemSteamProcessNames)
    {
    }

    /// <param name="processNameProvider">测试注入；返回当前运行的进程名集合。</param>
    public SteamProcessGuard(Func<IEnumerable<string>> processNameProvider) =>
        _processNameProvider = processNameProvider;

    public bool IsSteamRunning()
    {
        try
        {
            // 只认进程名恰好为 steam 的进程：steamwebhelper / steamerrorreporter 不算，
            // 它们可能在主客户端退出后短暂残留。
            return _processNameProvider()
                .Any(name => string.Equals(name, "steam", StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return false;
        }
    }

    private static IEnumerable<string> SystemSteamProcessNames()
    {
        foreach (var process in Process.GetProcessesByName("steam"))
        {
            using (process)
            {
                yield return process.ProcessName;
            }
        }
    }
}
