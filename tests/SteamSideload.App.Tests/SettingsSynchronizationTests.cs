using SteamSideload.App.Tests.TestSupport;
using SteamSideload.App.ViewModels;
using SteamSideload.Core.Models;
using SteamSideload.Core.Services;
using Xunit;

namespace SteamSideload.App.Tests;

/// <summary>
/// 评审 C1/C2：全局设置必须只有一个真源，两个页面之间要即时同步，
/// 且保存预设不能把设置页刚保存的全局项回滚。
/// </summary>
public class SettingsSynchronizationTests
{
    private static CustomManifestViewModel LoadedVm(SettingsCoordinator coordinator)
    {
        var vm = CustomManifestViewModelTests.NewVm(settings: coordinator);
        vm.LoadSettings();
        return vm;
    }

    private static void FillValidForm(CustomManifestViewModel vm)
    {
        vm.AppId = "3513350";
        vm.DepotId = "3513351";
        vm.BuildId = "26726998";
        vm.Manifest = "7140971755236343187";
        vm.DisplayName = "Wuthering Waves";
        vm.InstallDir = "Wuthering Waves";
        vm.PlaceholderFileName = "launcher.exe";
    }

    [Fact]
    public void SettingsSavedElsewhere_EnablesGenerateImmediately()
    {
        var coordinator = new SettingsCoordinator(new FakeStore());
        var vm = LoadedVm(coordinator);
        FillValidForm(vm);

        Assert.False(vm.CanGenerate);   // 还没有 Steam 全局配置

        coordinator.Save(new AppSettings
        {
            SteamInstallPath = @"C:\Steam",
            DefaultLibraryPath = @"D:\SteamLibrary",
            SteamId64 = "76561198000000000"
        });

        Assert.True(vm.CanGenerate);
        Assert.Equal(@"D:\SteamLibrary", vm.ResolvedLibraryPath);
    }

    [Fact]
    public void SaveCurrent_KeepsGlobalsSavedBySettingsPage()
    {
        var store = new FakeStore(new AppSettings
        {
            SteamInstallPath = @"C:\Steam",
            DefaultLibraryPath = @"D:\SteamLibrary",
            SteamId64 = "76561198000000000",
            Presets = { new CustomManifestPreset { Name = "默认" } }
        });
        var coordinator = new SettingsCoordinator(store);
        var vm = LoadedVm(coordinator);

        // 模拟设置页把 SteamID64 改掉并保存
        var settings = coordinator.Current;
        settings.SteamId64 = "76561198999999999";
        coordinator.Save(settings);

        vm.SaveCurrentCommand.Execute(null);

        Assert.Equal("76561198999999999", store.Load().SteamId64);
        Assert.Equal(@"D:\SteamLibrary", store.Load().DefaultLibraryPath);
    }
}
