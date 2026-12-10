using SteamSideload.App.Infrastructure;
using SteamSideload.App.Tests.TestSupport;
using SteamSideload.App.ViewModels;
using SteamSideload.Core.Models;
using SteamSideload.Core.Services;
using Xunit;

namespace SteamSideload.App.Tests;

public class SettingsViewModelTests
{
    private static SettingsViewModel NewVm(FakeStore? store = null, FakeLocator? locator = null, FakeDialogs? dialogs = null) =>
        new(new SettingsCoordinator(store ?? new FakeStore()),
            locator ?? new FakeLocator(),
            dialogs ?? new FakeDialogs(),
            new UpdateCoordinator(new FakeUpdateChecker()),
            new FakeUrlLauncher(),
            new FakeUpdateInstaller());

    [Fact]
    public void Detect_FillsCandidatesFromLocator()
    {
        var locator = new FakeLocator(new SteamEnvironment(
            @"C:\Steam",
            @"C:\Steam\steam.exe",
            new[] { new LibraryInfo(@"C:\Steam", @"C:\Steam\steamapps") }));

        var vm = NewVm(locator: locator);
        vm.DetectCommand.Execute(null);

        Assert.Equal(@"C:\Steam", vm.SteamInstallPath);
        Assert.Equal(@"C:\Steam", vm.DefaultLibraryPath);
        Assert.Single(vm.LibraryCandidates);
    }

    [Fact]
    public void Validate_ReportsMissingInstallPath()
    {
        var vm = NewVm();
        vm.SteamInstallPath = "";
        Assert.Contains("Steam 安装路径", vm.Validate());
    }

    [Fact]
    public void Validate_RejectsLibraryWithoutSteamApps()
    {
        var vm = NewVm();
        vm.SteamInstallPath = @"C:\Steam";
        vm.DefaultLibraryPath = @"Z:\stale-drive";
        vm.SteamId64 = "76561198000000000";

        Assert.Contains("默认库路径", vm.Validate());
    }

    [Theory]
    [InlineData("123")]
    [InlineData("７６５６１１９８０００００００００")]   // 全角数字
    public void Validate_RejectsBadSteamId(string id)
    {
        using var lib = new TempDir(withSteamApps: true);
        var vm = NewVm();
        vm.SteamInstallPath = @"C:\Steam";
        vm.DefaultLibraryPath = lib.Path;
        vm.SteamId64 = id;

        Assert.Contains("17 位", vm.Validate());
    }

    [Fact]
    public void StoragePath_PointsAtTheStoreFile()
    {
        var vm = NewVm();
        Assert.EndsWith("settings.json", vm.StoragePath);
    }

    [Fact]
    public void Save_PersistsIntoCoordinatorSoCustomPageSeesIt()
    {
        using var lib = new TempDir(withSteamApps: true);
        var coordinator = new SettingsCoordinator(new FakeStore());
        var vm = new SettingsViewModel(coordinator, new FakeLocator(), new FakeDialogs(),
            new UpdateCoordinator(new FakeUpdateChecker()), new FakeUrlLauncher(), new FakeUpdateInstaller());

        vm.SteamInstallPath = @"C:\Steam";
        vm.DefaultLibraryPath = lib.Path;
        vm.SteamId64 = "76561198000000000";
        vm.SaveCommand.Execute(null);

        Assert.Equal(@"C:\Steam", coordinator.Current.SteamInstallPath);
        Assert.Equal(lib.Path, coordinator.Current.DefaultLibraryPath);
    }
}
