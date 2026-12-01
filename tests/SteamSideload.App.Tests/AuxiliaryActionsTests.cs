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
        vm.LoadSettings();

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
    public async Task Fetch_KeepsUserPlaceholderWhenExecutableMissing()
    {
        var db = new FakeSteamDb(new DepotInfo("Tool", "Tool", "", "5", "9"));
        var vm = CustomManifestViewModelTests.NewVm(steamDb: db);
        vm.LoadSettings();

        vm.AppId = "1";
        vm.DepotId = "2";
        vm.PlaceholderFileName = "my.exe";

        await vm.FetchFromSteamDbCommand.ExecuteAsync(null);

        // 名字必须保留，且不能因此永久判红（评审 C3）。
        Assert.Equal("my.exe", vm.PlaceholderFileName);
        Assert.False(vm.VisibleFieldErrors.ContainsKey("PlaceholderFileName"));
    }

    [Fact]
    public async Task Fetch_WithoutExecutableAndEmptyPlaceholder_AsksForManualEntry()
    {
        var db = new FakeSteamDb(new DepotInfo("Tool", "Tool", "", "5", "9"));
        var vm = CustomManifestViewModelTests.NewVm(steamDb: db);
        vm.LoadSettings();

        vm.AppId = "1";
        vm.DepotId = "2";

        await vm.FetchFromSteamDbCommand.ExecuteAsync(null);

        Assert.Contains("手填", vm.VisibleFieldErrors["PlaceholderFileName"]);
        Assert.False(vm.CanGenerate);
    }

    [Fact]
    public async Task Fetch_TypingPlaceholderAfterMissingExecutable_ReEnablesGenerate()
    {
        var settings = new AppSettings
        {
            SteamInstallPath = @"C:\Steam",
            DefaultLibraryPath = @"D:\SteamLibrary",
            SteamId64 = "76561198000000000"
        };
        var db = new FakeSteamDb(new DepotInfo("Tool", "Tool", "", "5", "9"));
        var vm = CustomManifestViewModelTests.NewVm(
            store: new FakeStore(settings), steamDb: db);
        vm.LoadSettings();

        vm.AppId = "1";
        vm.DepotId = "2";
        vm.InstallDir = "Tool";
        vm.DisplayName = "Tool";
        await vm.FetchFromSteamDbCommand.ExecuteAsync(null);
        Assert.False(vm.CanGenerate);

        vm.PlaceholderFileName = "launcher.exe";

        Assert.False(vm.FieldErrors.ContainsKey("PlaceholderFileName"));
        Assert.True(vm.CanGenerate);
    }

    [Theory]
    [InlineData("..", "..")]
    [InlineData(@"a\b", "分隔符")]
    [InlineData("NUL", "保留名")]
    public void InstallDir_RejectsUnsafeNames(string installDir, string expectedFragment)
    {
        var vm = CustomManifestViewModelTests.NewVm();
        vm.LoadSettings();

        vm.InstallDir = installDir;

        Assert.Contains(expectedFragment, vm.FieldErrors["InstallDir"]);
    }

    [Theory]
    [InlineData("３５１３３５０")]
    [InlineData("35a13350")]
    public void AppId_RejectsFullWidthAndNonAsciiDigits(string appId)
    {
        var vm = CustomManifestViewModelTests.NewVm();
        vm.LoadSettings();

        vm.AppId = appId;

        Assert.Contains("数字", vm.FieldErrors["AppId"]);
    }

    [Fact]
    public void DisplayName_RejectsOverlongValue()
    {
        var vm = CustomManifestViewModelTests.NewVm();
        vm.LoadSettings();

        vm.DisplayName = new string('X', 101);

        Assert.Contains("100", vm.FieldErrors["DisplayName"]);
    }

    [Fact]
    public async Task Fetch_AsksBeforeOverwritingFilledFields()
    {
        var dialogs = new FakeDialogs { ConfirmResult = false };
        var db = new FakeSteamDb(new DepotInfo("New", "New", "n.exe", "5", "9"));
        var vm = CustomManifestViewModelTests.NewVm(steamDb: db, dialogs: dialogs);
        vm.LoadSettings();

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
        vm.LoadSettings();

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
        vm.LoadSettings();

        vm.CopyLaunchCommandCommand.Execute(null);

        Assert.Null(clipboard.Text);
    }
}
