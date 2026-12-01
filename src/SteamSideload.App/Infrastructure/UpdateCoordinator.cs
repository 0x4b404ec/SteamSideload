using SteamSideload.Core.Models;
using SteamSideload.Core.Services;

namespace SteamSideload.App.Infrastructure;

/// <summary>
/// 「有没有新版本」的唯一事实来源。侧栏的更新入口和设置页的检查按钮都读它，
/// 避免两处各自检查、结论互相矛盾。
/// </summary>
/// <remarks>
/// 检查可能在后台线程完成，<see cref="Changed"/> 会从该线程触发；
/// 界面订阅方必须自己切回 UI 线程。
/// </remarks>
public sealed class UpdateCoordinator
{
    private readonly IUpdateChecker _checker;

    public UpdateCoordinator(IUpdateChecker checker) => _checker = checker;

    /// <summary>远端最新版本号；只有确实有更新时才非 null（"已最新"与"查不到"都保持 null）。</summary>
    public string? LatestVersion { get; private set; }

    public bool HasUpdate => LatestVersion != null;

    /// <summary>有无更新的状态发生变化时触发。</summary>
    public event EventHandler? Changed;

    /// <summary>查一次并把结论记下来。失败不抛异常（与 <see cref="IUpdateChecker"/> 的约定一致）。</summary>
    public async Task<UpdateCheckResult> CheckAsync(CancellationToken ct)
    {
        var result = await _checker.CheckAsync(ct);
        Apply(result);
        return result;
    }

    /// <summary>
    /// 启动时的静默检查：只更新状态，不弹任何窗口、不写错误日志——
    /// 没网或 GitHub 抽风是常态，不该让用户一开程序就看到报错。
    /// </summary>
    public async Task CheckSilentlyAsync(CancellationToken ct)
    {
        try
        {
            await CheckAsync(ct);
        }
        catch
        {
            // 静默检查失败就当没这回事，下次启动再试。
        }
    }

    private void Apply(UpdateCheckResult result)
    {
        var latest = result.Status == UpdateCheckStatus.UpdateAvailable ? result.LatestVersion : null;
        if (string.Equals(latest, LatestVersion, StringComparison.Ordinal))
            return;

        LatestVersion = latest;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
