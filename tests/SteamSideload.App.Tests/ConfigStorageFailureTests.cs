using System.IO;

using SteamSideload.App.Infrastructure;
using SteamSideload.App.Tests.TestSupport;
using SteamSideload.App.ViewModels;
using SteamSideload.Core.Models;
using SteamSideload.Core.Services;
using Xunit;

namespace SteamSideload.App.Tests;

/// <summary>
/// 配置固定存在 &lt;程序目录&gt;\config，程序可能被放在不可写目录（Program Files）。
/// 这类失败必须变成可操作的提示，而不是"看着保存成功、重启全丢"。
/// </summary>
public class ConfigStorageFailureTests
{
    [Fact]
    public void SettingsSave_WhenDirectoryNotWritable_ShowsActionableDialog()
    {
        var store = new FakeStore { ThrowOnSave = new IOException("无法写入配置目录：C:\\Program Files\\SteamSideload\\config") };
        var dialogs = new FakeDialogs();
        var vm = new SettingsViewModel(new SettingsCoordinator(store), new FakeLocator(), dialogs,
            new UpdateCoordinator(new FakeUpdateChecker()), new FakeUrlLauncher(), new FakeUpdateInstaller());

        vm.SteamInstallPath = @"C:\Steam";
        vm.DefaultLibraryPath = @"C:\Steam";
        vm.SteamId64 = "76561198000000000";
        vm.SaveCommand.Execute(null);

        Assert.Contains(dialogs.Infos, info => info.Contains("无法保存") || info.Contains("无法写入配置目录"));
        Assert.Equal(0, store.SaveCount);
    }

    [Fact]
    public void PresetSave_WhenDirectoryNotWritable_LogsAndWarnsOnce()
    {
        var settings = new AppSettings { Presets = { new CustomManifestPreset { Name = "默认" } } };
        var store = new FakeStore(settings) { ThrowOnSave = new IOException("无法写入配置目录：C:\\Program Files") };
        var dialogs = new FakeDialogs();
        var vm = CustomManifestViewModelTests.NewVm(store: store, dialogs: dialogs);
        vm.LoadSettings();

        vm.CreatePreset();
        vm.CreatePreset();

        Assert.Contains(vm.LogLines, line => line.Contains("保存失败"));
        // 只提示一次，避免每点一下就弹窗。
        Assert.Single(dialogs.Infos);
    }
}
