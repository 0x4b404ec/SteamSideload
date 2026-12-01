using System.IO;

namespace SteamSideload.App.Tests.TestSupport;

/// <summary>测试用临时目录（含可选的 steamapps 子目录），Dispose 时递归删除。</summary>
public sealed class TempDir : IDisposable
{
    public TempDir(bool withSteamApps = false)
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ss-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);

        if (withSteamApps)
            Directory.CreateDirectory(System.IO.Path.Combine(Path, "steamapps"));
    }

    public string Path { get; }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, recursive: true);
        }
        catch
        {
            // 清理失败不影响结论。
        }
    }
}
