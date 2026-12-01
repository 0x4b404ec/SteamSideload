using SteamSideload.App.Tests.TestSupport;
using SteamSideload.App.ViewModels;
using SteamSideload.Core.Models;
using Xunit;

namespace SteamSideload.App.Tests;

public class SettingsViewModelTests
{
    [Fact]
    public void Detect_FillsCandidatesFromLocator()
    {
        var locator = new FakeLocator(new SteamEnvironment(
            @"C:\Steam",
            @"C:\Steam\steam.exe",
            new[] { new LibraryInfo(@"C:\Steam", @"C:\Steam\steamapps") }));
        var vm = new SettingsViewModel(new FakeStore(), locator, new FakeDialogs());

        vm.DetectCommand.Execute(null);

        Assert.Equal(@"C:\Steam", vm.SteamInstallPath);
        Assert.Equal(@"C:\Steam", vm.DefaultLibraryPath);
        Assert.Single(vm.LibraryCandidates);
    }

    [Theory]
    [InlineData("", @"D:\Lib", "76561198000000000", "Steam 安装路径")]
    [InlineData(@"C:\Steam", "", "76561198000000000", "默认库路径")]
    [InlineData(@"C:\Steam", @"D:\Lib", "123", "17 位")]
    public void Validate_ReportsFirstProblem(string install, string library, string id, string expectedFragment)
    {
        var vm = new SettingsViewModel(new FakeStore(), new FakeLocator(), new FakeDialogs())
        {
            SteamInstallPath = install,
            DefaultLibraryPath = library,
            SteamId64 = id
        };

        var error = vm.Validate();

        Assert.NotNull(error);
        Assert.Contains(expectedFragment, error);
    }
}
