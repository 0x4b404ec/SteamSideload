using SteamSideload.App.Tests.TestSupport;
using SteamSideload.App.ViewModels;
using SteamSideload.Core.Models;
using SteamSideload.Core.Services;
using Xunit;

namespace SteamSideload.App.Tests;

public class CustomManifestViewModelTests
{
    internal static CustomManifestViewModel NewVm(
        FakeStore? store = null,
        FakeDialogs? dialogs = null,
        FakeWriter? writer = null,
        FakeScanner? scanner = null,
        FakeGuard? guard = null,
        ISteamDbClient? steamDb = null,
        FakeClipboard? clipboard = null,
        SettingsCoordinator? settings = null,
        FakeSteamDbCache? cache = null,
        FakeGameIconCache? icons = null)
    {
        return new CustomManifestViewModel(
            settings ?? new SettingsCoordinator(store ?? new FakeStore()),
            dialogs ?? new FakeDialogs(),
            new FakeFiles(),
            clipboard ?? new FakeClipboard(),
            writer ?? new FakeWriter(),
            scanner ?? new FakeScanner(),
            guard ?? new FakeGuard(),
            steamDb ?? new FakeSteamDb(),
            cache ?? new FakeSteamDbCache(),
            icons ?? new FakeGameIconCache(),
            new FakeLogSink(),
            new ManualTimeProvider());
    }

    [Fact]
    public void LoadSettings_CreatesDefaultPresetWhenEmpty()
    {
        var vm = NewVm(store: new FakeStore(new AppSettings()));

        vm.LoadSettings();

        Assert.Single(vm.Presets);
        Assert.Equal("默认", vm.Presets[0].Name);
        Assert.Same(vm.Presets[0], vm.SelectedPreset);
    }

    [Fact]
    public void TrySwitchPreset_WhenDirtyAndUserCancels_KeepsSelection()
    {
        var settings = new AppSettings();
        settings.Presets.Add(new CustomManifestPreset { Name = "A", AppId = "1" });
        settings.Presets.Add(new CustomManifestPreset { Name = "B", AppId = "2" });
        var vm = NewVm(store: new FakeStore(settings), dialogs: new FakeDialogs { ConfirmResult = false });
        vm.LoadSettings();

        vm.AppId = "999";   // 弄脏表单

        Assert.False(vm.TrySwitchPreset(vm.Presets[1]));
        Assert.Equal("A", vm.SelectedPreset!.Name);
        Assert.Equal("999", vm.AppId);
    }

    [Fact]
    public void FieldErrors_RejectsNonNumericAppId()
    {
        var vm = NewVm();
        vm.LoadSettings();

        vm.AppId = "abc";

        Assert.Contains("数字", vm.FieldErrors["AppId"]);
        Assert.False(vm.CanGenerate);
    }

    [Fact]
    public void CreatePreset_RejectsDuplicateNameCaseInsensitively()
    {
        var vm = NewVm();
        vm.LoadSettings();   // 默认预设名叫「默认」

        vm.CreatePreset();

        Assert.Equal(2, vm.Presets.Count);
        Assert.Equal("新 Manifest", vm.Presets[1].Name);
    }
}
