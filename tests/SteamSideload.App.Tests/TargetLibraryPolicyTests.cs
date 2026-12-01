using System.IO;

using SteamSideload.App.Tests.TestSupport;
using SteamSideload.Core.Models;
using Xunit;

namespace SteamSideload.App.Tests;

/// <summary>
/// 目标库统一走设置页：manifest 里旧的目标库覆盖值必须被清掉，
/// 否则生成会写到另一个库，用户却以为写的是设置里的那个。
/// </summary>
public class TargetLibraryPolicyTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), "ss-targetlib-" + Guid.NewGuid().ToString("N")));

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

    [Fact]
    public async Task OpeningPreset_ClearsLegacyTargetLibraryAndUsesSettingsPath()
    {
        var settings = new AppSettings
        {
            SteamInstallPath = @"C:\Steam",
            DefaultLibraryPath = @"D:\SteamLibrary",
            SteamId64 = "76561198000000000",
            CurrentPresetName = "绝区零",
            Presets =
            {
                new CustomManifestPreset
                {
                    Name = "绝区零",
                    AppId = "4162040",
                    TargetLibraryPath = @"E:\OldLibrary",   // 旧版本留下的覆盖值
                }
            }
        };
        var store = new FakeStore(settings);
        var vm = CustomManifestViewModelTests.NewVm(store: store);
        vm.LoadSettings();

        Assert.Equal(@"E:\OldLibrary", vm.TargetLibraryPath);

        await vm.RefreshForPresetAsync();

        Assert.Equal("", vm.TargetLibraryPath);
        Assert.Equal(@"D:\SteamLibrary", vm.ResolvedLibraryPath);
        Assert.True(string.IsNullOrEmpty(vm.SelectedPreset!.Model.TargetLibraryPath));
        // 清掉后不应该被当成"未保存改动"
        Assert.False(vm.IsDirty);
    }

    [Fact]
    public async Task NewPreset_HasNoTargetLibraryOverride()
    {
        var settings = new AppSettings
        {
            SteamInstallPath = @"C:\Steam",
            DefaultLibraryPath = @"D:\SteamLibrary",
            SteamId64 = "76561198000000000",
        };
        var vm = CustomManifestViewModelTests.NewVm(store: new FakeStore(settings));
        vm.LoadSettings();

        var preset = vm.CreatePreset();
        await vm.RefreshForPresetAsync();

        Assert.Equal("", preset.Model.TargetLibraryPath);
        Assert.Equal(@"D:\SteamLibrary", vm.ResolvedLibraryPath);
    }
}
