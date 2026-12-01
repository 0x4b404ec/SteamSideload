namespace SteamSideload.Core.Tests.TestSupport;

/// <summary>
/// 测试用临时目录：构造时创建唯一的空目录，Dispose 时递归删除。
/// 删除失败时静默忽略（临时目录由系统清理），避免掩盖测试真实失败。
/// </summary>
public sealed class TempDirectory : IDisposable
{
    public string Path { get; }

    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ss-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, recursive: true);
        }
        catch
        {
            // 临时目录清理失败不应影响测试结果。
        }
    }
}
