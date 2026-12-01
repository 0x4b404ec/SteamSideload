using System.Threading;

namespace SteamSideload.App.Infrastructure;

/// <summary>
/// 单实例守卫：互斥量保证同时只有一个进程；第二个实例通过命名事件通知第一个实例
/// 把窗口拉到前台，然后自己退出。
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    private readonly Mutex _mutex;
    private readonly EventWaitHandle _activateSignal;
    private Thread? _listener;
    private volatile bool _disposed;

    /// <summary>是否是第一个实例（false 时调用方应发信号并退出）。</summary>
    public bool IsFirstInstance { get; }

    /// <summary>另一个实例请求把本实例拉到前台。</summary>
    public event Action? ActivationRequested;

    /// <param name="instanceName">用于隔离测试的实例名，正式运行用默认值。</param>
    public SingleInstanceGuard(string? instanceName = null)
    {
        var name = string.IsNullOrWhiteSpace(instanceName) ? "SteamSideload" : instanceName;

        _mutex = new Mutex(initiallyOwned: true, $@"Local\{name}.SingleInstance", out var createdNew);
        IsFirstInstance = createdNew;

        _activateSignal = new EventWaitHandle(
            initialState: false,
            EventResetMode.AutoReset,
            name: $@"Local\{name}.Activate");

        if (IsFirstInstance)
        {
            _listener = new Thread(Listen) { IsBackground = true, Name = "SingleInstanceListener" };
            _listener.Start();
        }
    }

    /// <summary>第二个实例启动时调用：请求已运行的实例显示自己。</summary>
    public void SignalExistingInstance()
    {
        try
        {
            _activateSignal.Set();
        }
        catch
        {
            // 通知失败不影响"本方退出"这个主要目的。
        }
    }

    private void Listen()
    {
        while (!_disposed)
        {
            if (!_activateSignal.WaitOne(TimeSpan.FromMilliseconds(500)))
                continue;

            if (_disposed)
                return;

            ActivationRequested?.Invoke();
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _activateSignal.Set();          // 唤醒监听线程退出
        _listener?.Join(TimeSpan.FromSeconds(1));

        if (IsFirstInstance)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch
            {
                // 非持有线程释放会抛异常，这里忽略即可。
            }
        }

        _mutex.Dispose();
        _activateSignal.Dispose();
    }
}
