using System.Windows;

namespace SteamSideload.App.Infrastructure;

public interface IClipboardService
{
    /// <summary>写入剪贴板。剪贴板被其他进程占用时内部重试，最终失败抛异常。</summary>
    void SetText(string text);
}

public sealed class ClipboardService : IClipboardService
{
    private const int MaxAttempts = 5;

    public void SetText(string text)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                // copy: true 让数据在程序退出后仍可粘贴；SetDataObject 内部已处理部分占用场景。
                Clipboard.SetDataObject(text, copy: true);
                return;
            }
            catch (Exception) when (attempt < MaxAttempts)
            {
                // 剪贴板被其他程序短暂锁住是常见现象，稍等重试即可。
                Thread.Sleep(40);
            }
        }
    }
}
