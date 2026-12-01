using System.IO;

using SteamSideload.App.Tests.TestSupport;
using SteamSideload.App.ViewModels;
using SteamSideload.Core.Models;
using Xunit;

namespace SteamSideload.App.Tests;

public class GenerateFlowTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), "ss-gen-" + Guid.NewGuid().ToString("N")));

    private readonly DirectoryInfo _altLibrary;

    public GenerateFlowTests()
    {
        Directory.CreateDirectory(Path.Combine(_root.FullName, "steamapps"));
        _altLibrary = Directory.CreateDirectory(
            Path.Combine(Path.GetTempPath(), "ss-alt-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(Path.Combine(_altLibrary.FullName, "steamapps"));
    }

    public void Dispose()
    {
        try
        {
            _root.Delete(recursive: true);
            _altLibrary.Delete(recursive: true);
        }
        catch
        {
            // 临时目录清理失败不影响测试结论。
        }
    }

    private AppSettings ValidSettings() => new()
    {
        SteamInstallPath = @"C:\Steam",
        DefaultLibraryPath = _root.FullName,
        SteamId64 = "76561198000000000",
        Presets =
        {
            new CustomManifestPreset
            {
                Name = "鸣潮",
                AppId = "3513350",
                DepotId = "3513351",
                BuildId = "26726998",
                Manifest = "7140971755236343187",
                GameDisplayName = "Wuthering Waves",
                InstallDir = "Wuthering Waves",
                GameExecutablePath = @"D:\Game\Client-Win64-Shipping.exe",
                PlaceholderFileName = "launcher.exe",
            }
        }
    };

    private CustomManifestViewModel LoadedVm(
        FakeWriter? writer = null,
        FakeScanner? scanner = null,
        FakeGuard? guard = null,
        FakeDialogs? dialogs = null,
        AppSettings? settings = null)
    {
        var effective = settings ?? ValidSettings();
        var vm = CustomManifestViewModelTests.NewVm(
            store: new FakeStore(effective),
            dialogs: dialogs,
            writer: writer,
            scanner: scanner,
            guard: guard);
        vm.LoadSettings(effective);
        return vm;
    }

    [Fact]
    public async Task Generate_BlocksWhenSteamRunningAndUserDeclines()
    {
        var writer = new FakeWriter();
        var vm = LoadedVm(writer: writer, guard: new FakeGuard(running: true),
            dialogs: new FakeDialogs { ConfirmResult = false });

        await vm.GenerateCommand.ExecuteAsync(null);

        Assert.Null(writer.LastCall);
        Assert.Contains(vm.LogLines, l => l.Contains("Steam"));
    }

    [Fact]
    public async Task Generate_WritesAcfAndPlaceholderWhenClean()
    {
        var writer = new FakeWriter();
        var vm = LoadedVm(writer: writer, guard: new FakeGuard(running: false));

        await vm.GenerateCommand.ExecuteAsync(null);

        Assert.NotNull(writer.LastCall);
        Assert.Equal(_root.FullName, writer.LastCall!.Value.LibraryPath);
        Assert.Equal("launcher.exe", writer.LastCall.Value.PlaceholderRelPath);
        Assert.Equal("3513350", writer.LastCall.Value.Request.AppId);
        Assert.Equal(@"C:\Steam\steam.exe", writer.LastCall.Value.Request.SteamExePath);
        Assert.Contains(vm.LogLines, l => l.Contains("appmanifest_3513350.acf"));
    }

    [Fact]
    public async Task Generate_AsksBeforeOverwritingExistingAppId()
    {
        var scanner = new FakeScanner(new[]
        {
            new InstalledApp("3513350", "Wuthering Waves",
                Path.Combine(_root.FullName, "steamapps", "appmanifest_3513350.acf"))
        });
        var dialogs = new FakeDialogs { ConfirmResult = false };
        var writer = new FakeWriter();
        var vm = LoadedVm(writer: writer, scanner: scanner, dialogs: dialogs);

        await vm.GenerateCommand.ExecuteAsync(null);

        Assert.Null(writer.LastCall);
        Assert.Contains(dialogs.Confirms, c => c.Contains("Wuthering Waves"));
    }

    [Fact]
    public async Task Generate_UsesPresetLibraryOverride()
    {
        var writer = new FakeWriter();
        var vm = LoadedVm(writer: writer);

        vm.TargetLibraryPath = _altLibrary.FullName;
        await vm.GenerateCommand.ExecuteAsync(null);

        Assert.Equal(_altLibrary.FullName, writer.LastCall!.Value.LibraryPath);
    }

    [Fact]
    public async Task Generate_DefaultsPlaceholderNameFromDisplayName()
    {
        var settings = ValidSettings();
        settings.Presets[0].PlaceholderFileName = "";
        var writer = new FakeWriter();
        var vm = LoadedVm(writer: writer, settings: settings);

        await vm.GenerateCommand.ExecuteAsync(null);

        Assert.Equal("Wuthering Waves.exe", writer.LastCall!.Value.PlaceholderRelPath);
    }

    [Fact]
    public async Task Generate_RejectsInvalidLibraryAndWritesNothing()
    {
        var settings = ValidSettings();
        settings.DefaultLibraryPath = @"Z:\does-not-exist";
        var writer = new FakeWriter();
        var vm = LoadedVm(writer: writer, settings: settings);

        await vm.GenerateCommand.ExecuteAsync(null);

        Assert.Null(writer.LastCall);
        Assert.Contains(vm.LogLines, l => l.Contains("目标库无效"));
    }
}
