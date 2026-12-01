using SteamSideload.App.Tests.TestSupport;
using SteamSideload.App.ViewModels;
using SteamSideload.Core.Models;
using Xunit;

namespace SteamSideload.App.Tests;

public class AuxiliaryActionsTests
{
    private static AppLookup Lookup(
        string executable = "launcher.exe",
        string depotId = "3513351",
        string manifest = "7140971755236343187") =>
        new(
            "Wuthering Waves",
            "Wuthering Waves",
            executable,
            "26726998",
            new[]
            {
                new DepotCandidate(depotId, 847_340_685, "", "", manifest),
                new DepotCandidate("3513352", 120_000_000, "schinese", "", "999"),
            });

    [Fact]
    public async Task Fetch_FillsFieldsFromAppIdOnly()
    {
        var vm = CustomManifestViewModelTests.NewVm(steamDb: new FakeSteamDb(Lookup()));
        vm.LoadSettings();
        vm.AppId = "3513350";

        await vm.FetchAppInfoCommand.ExecuteAsync(null);

        Assert.Equal("3513351", vm.DepotId);
        Assert.Equal("Wuthering Waves", vm.DisplayName);
        Assert.Equal("Wuthering Waves", vm.InstallDir);
        Assert.Equal("launcher.exe", vm.PlaceholderFileName);
        Assert.Equal("26726998", vm.BuildId);
        Assert.Equal("7140971755236343187", vm.Manifest);
        Assert.Equal(2, vm.DepotCandidates.Count);
    }

    [Fact]
    public async Task Fetch_KeepsUserPlaceholderWhenExecutableMissing()
    {
        var vm = CustomManifestViewModelTests.NewVm(steamDb: new FakeSteamDb(Lookup(executable: "")));
        vm.LoadSettings();
        vm.AppId = "1";
        vm.PlaceholderFileName = "my.exe";

        await vm.FetchAppInfoCommand.ExecuteAsync(null);

        Assert.Equal("my.exe", vm.PlaceholderFileName);
        Assert.False(vm.VisibleFieldErrors.ContainsKey("PlaceholderFileName"));
    }

    [Fact]
    public async Task Fetch_WithoutExecutableAndEmptyPlaceholder_AsksForManualEntry()
    {
        var vm = CustomManifestViewModelTests.NewVm(steamDb: new FakeSteamDb(Lookup(executable: "")));
        vm.LoadSettings();
        vm.AppId = "1";

        await vm.FetchAppInfoCommand.ExecuteAsync(null);

        Assert.Contains("手填", vm.VisibleFieldErrors["PlaceholderFileName"]);
        Assert.False(vm.CanGenerate);
    }

    [Fact]
    public async Task Fetch_AsksBeforeOverwritingFilledFields()
    {
        var dialogs = new FakeDialogs { ConfirmResult = false };
        var vm = CustomManifestViewModelTests.NewVm(steamDb: new FakeSteamDb(Lookup()), dialogs: dialogs);
        vm.LoadSettings();
        vm.AppId = "3513350";
        vm.DisplayName = "旧名字";

        await vm.FetchAppInfoCommand.ExecuteAsync(null);

        Assert.Equal("旧名字", vm.DisplayName);
        Assert.Single(dialogs.Confirms);
    }

    [Fact]
    public async Task Fetch_FailureKeepsExistingValues()
    {
        var vm = CustomManifestViewModelTests.NewVm(steamDb: new FakeSteamDb(null));
        vm.LoadSettings();
        vm.AppId = "3513350";
        vm.DepotId = "3513351";
        vm.DisplayName = "保留";

        await vm.FetchAppInfoCommand.ExecuteAsync(null);

        Assert.Equal("3513351", vm.DepotId);
        Assert.Equal("保留", vm.DisplayName);
    }

    [Fact]
    public void ApplyDepot_SwitchesDepotAndManifest()
    {
        var vm = CustomManifestViewModelTests.NewVm();
        vm.LoadSettings();

        vm.ApplyDepot(new DepotCandidate("3513352", 1, "schinese", "", "999"));

        Assert.Equal("3513352", vm.DepotId);
        Assert.Equal("999", vm.Manifest);
    }

    [Fact]
    public void CreatePreset_AutoNamesWithoutPrompt()
    {
        var dialogs = new FakeDialogs();
        var vm = CustomManifestViewModelTests.NewVm(dialogs: dialogs);
        vm.LoadSettings();

        var first = vm.CreatePreset();
        var second = vm.CreatePreset();

        Assert.Equal("新 Manifest", first.Name);
        Assert.Equal("新 Manifest 2", second.Name);
        Assert.Same(second, vm.SelectedPreset);
        Assert.Empty(dialogs.Prompts);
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
}
