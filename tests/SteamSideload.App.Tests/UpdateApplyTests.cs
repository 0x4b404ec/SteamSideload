using System.IO;

using SteamSideload.App.Infrastructure;
using SteamSideload.App.Tests.TestSupport;
using Xunit;

namespace SteamSideload.App.Tests;

/// <summary>
/// 更新器的文件替换：只覆盖新版本自带的文件，用户的 config/logs 必须原样保留——
/// 这条要是错了，用户更新一次就丢全部配置。
/// </summary>
public class UpdateApplyTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), "ss-apply-" + Guid.NewGuid().ToString("N")));

    public void Dispose()
    {
        try
        {
            _root.Delete(recursive: true);
        }
        catch
        {
            // 清理失败不影响结论。
        }
    }

    private string Staging => Path.Combine(_root.FullName, "staging");

    private string Target => Path.Combine(_root.FullName, "target");

    private static void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    [Fact]
    public void Merge_CopiesAppFilesKeepsUserDataAndBacksUp()
    {
        Write(Path.Combine(Staging, "SteamSideload.exe"), "new-exe");
        Write(Path.Combine(Staging, "SteamSideload.dll"), "new-dll");
        Write(Path.Combine(Staging, "logs", "should-not-copy.log"), "x");
        Write(Path.Combine(Staging, "config", "settings.json"), "{}");

        Write(Path.Combine(Target, "SteamSideload.exe"), "old-exe");
        Write(Path.Combine(Target, "config", "settings.json"), "user-settings");
        Write(Path.Combine(Target, "logs", "app.log"), "user-log");

        UpdateApplyCommand.Merge(Staging, Target, _ => { });

        Assert.Equal("new-exe", File.ReadAllText(Path.Combine(Target, "SteamSideload.exe")));
        Assert.Equal("new-dll", File.ReadAllText(Path.Combine(Target, "SteamSideload.dll")));

        // 用户数据必须原封不动
        Assert.Equal("user-settings", File.ReadAllText(Path.Combine(Target, "config", "settings.json")));
        Assert.Equal("user-log", File.ReadAllText(Path.Combine(Target, "logs", "app.log")));

        // 备份里留着被覆盖前的旧文件，出问题能手工恢复
        Assert.Equal("old-exe", File.ReadAllText(Path.Combine(Target, ".update-backup", "SteamSideload.exe")));
    }

    [Fact]
    public void TryParse_RequiresSwitchAndThreeArguments()
    {
        Directory.CreateDirectory(Staging);
        Directory.CreateDirectory(Target);

        Assert.True(UpdateApplyCommand.TryParse(
            [UpdateApplyCommand.Switch, Staging, Target, "1234"], out var request));
        Assert.Equal(Path.GetFullPath(Staging), request.StagingDirectory);
        Assert.Equal(1234, request.TargetProcessId);

        Assert.False(UpdateApplyCommand.TryParse([UpdateApplyCommand.Switch, Staging, Target], out _));
        Assert.False(UpdateApplyCommand.TryParse([UpdateApplyCommand.Switch, Staging, Target, "abc"], out _));
        Assert.False(UpdateApplyCommand.TryParse(["/something-else"], out _));

        // 目录不存在时（暂存区被清理了）不能继续
        Assert.False(UpdateApplyCommand.TryParse(
            [UpdateApplyCommand.Switch, Path.Combine(_root.FullName, "gone"), Target, "1"], out _));
    }
}
