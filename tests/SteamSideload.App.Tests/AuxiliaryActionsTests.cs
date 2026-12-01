using SteamSideload.App.Tests.TestSupport;
using SteamSideload.App.ViewModels;
using SteamSideload.Core.Models;
using Xunit;

namespace SteamSideload.App.Tests;

public class AuxiliaryActionsTests
{
    [Fact]
    public async Task Fetch_FillsFiveFields()
    {
        var db = new FakeSteamDb(new DepotInfo(
            "Wuthering Waves", "Wuthering Waves", "launcher.exe", "26726998", "7140971755236343187"));
        var vm = CustomManifestViewModelTests.NewVm(steamDb: db);
        vm.LoadSettings(new AppSettings());

        vm.AppId = "3513350";
        vm.DepotId = "3513351";
        await vm.FetchFromSteamDbCommand.ExecuteAsync(null);

        Assert.Equal("Wuthering Waves", vm.DisplayName);
        Assert.Equal("Wuthering Waves", vm.InstallDir);
        Assert.Equal("launcher.exe", vm.PlaceholderFileName);
        Assert.Equal("26726998", vm.BuildId);
        Assert.Equal("7140971755236343187", vm.Manifest);
    }

    [Fact]
    public async Task Fetch_KeepsPlaceholderWhenExecutableMissing()
    {
        var db = new FakeSteamDb(new DepotInfo("Tool", "Tool", "", "5", "9"));
        var vm = CustomManifestViewModelTests.NewVm(steamDb: db);
        vm.LoadSettings(new AppSettings());

        vm.AppId = "1";
        vm.DepotId = "2";
        vm.PlaceholderFileName = "my.exe";

        await vm.FetchFromSteamDbCommand.ExecuteAsync(null);

        Assert.Equal("my.exe", vm.PlaceholderFileName);
        Assert.Contains("手填", vm.VisibleFieldErrors["PlaceholderFileName"]);
    }

    [Fact]
    public async Task Fetch_AsksBeforeOverwritingFilledFields()
    {
        var dialogs = new FakeDialogs { ConfirmResult = false };
        var db = new FakeSteamDb(new DepotInfo("New", "New", "n.exe", "5", "9"));
        var vm = CustomManifestViewModelTests.NewVm(steamDb: db, dialogs: dialogs);
        vm.LoadSettings(new AppSettings());

        vm.AppId = "1";
        vm.DepotId = "2";
        vm.DisplayName = "旧名字";

        await vm.FetchFromSteamDbCommand.ExecuteAsync(null);

        Assert.Equal("旧名字", vm.DisplayName);
        Assert.Single(dialogs.Confirms);
    }

    [Fact]
    public void CopyLaunchCommand_PutsQuotedCommandInClipboard()
    {
        var clipboard = new FakeClipboard();
        var vm = CustomManifestViewModelTests.NewVm(clipboard: clipboard);
        vm.LoadSettings(new AppSettings());

        vm.GameExecutablePath = @"D:\Game\a.exe";
        vm.LaunchArguments = "-krqlv=uhd";

        vm.CopyLaunchCommandCommand.Execute(null);

        Assert.Equal(@"""D:\Game\a.exe"" -krqlv=uhd %command%", clipboard.Text);
    }

    [Fact]
    public void CopyLaunchCommand_DoesNothingWithoutExecutable()
    {
        var clipboard = new FakeClipboard();
        var vm = CustomManifestViewModelTests.NewVm(clipboard: clipboard);
        vm.LoadSettings(new AppSettings());

        vm.CopyLaunchCommandCommand.Execute(null);

        Assert.Null(clipboard.Text);
    }
}
