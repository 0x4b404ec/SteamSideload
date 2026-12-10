using System.IO;

using SteamSideload.App.Infrastructure;
using SteamSideload.App.Tests.TestSupport;
using SteamSideload.App.ViewModels;
using SteamSideload.Core.Models;
using SteamSideload.Core.Services;
using Xunit;

namespace SteamSideload.App.Tests;

/// <summary>
/// 「写入 Steam 启动选项」：不碰真实配置，全部在临时目录里跑。
/// </summary>
public class LaunchOptionsFlowTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), "ss-launchopt-" + Guid.NewGuid().ToString("N")));

    private const string LocalConfig = """
        "UserLocalConfigStore"
        {
        	"Software"
        	{
        		"Valve"
        		{
        			"Steam"
        			{
        				"apps"
        				{
        					"4162040"
        					{
        						"4162040_eula_0"		"3"
        					}
        				}
        			}
        		}
        	}
        }
        """;

    public LaunchOptionsFlowTests()
    {
        var configDir = Path.Combine(_root.FullName, "userdata", "12345678", "config");
        Directory.CreateDirectory(configDir);
        File.WriteAllText(Path.Combine(configDir, "localconfig.vdf"), LocalConfig.Replace("\r\n", "\n"));
    }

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

    private AppSettings Settings() => new()
    {
        SteamInstallPath = _root.FullName,
        DefaultLibraryPath = _root.FullName,
        SteamId64 = "76561197972611406",   // 对应 userdata\12345678
        Presets =
        {
            new CustomManifestPreset
            {
                Name = "绝区零",
                AppId = "4162040",
                DepotId = "4162041",
                BuildId = "26537137",
                Manifest = "4369774232959751264",
                GameDisplayName = "Zenless Zone Zero",
                InstallDir = "Zenless Zone Zero",
                GameExecutablePath = @"D:\Game\ZenlessZoneZero.exe",
            }
        }
    };

    private string ConfigPath => Path.Combine(_root.FullName, "userdata", "12345678", "config", "localconfig.vdf");

    [Fact]
    public async Task WritesLaunchOptionsIntoLocalConfig()
    {
        var dialogs = new FakeDialogs();
        var settings = Settings();
        var vm = CustomManifestViewModelTests.NewVm(store: new FakeStore(settings), dialogs: dialogs);
        vm.LoadSettings();

        await vm.WriteLaunchOptionsCommand.ExecuteAsync(null);

        var written = new LaunchOptionsStore().Read(ConfigPath, "4162040");
        Assert.Equal(@"""D:\Game\ZenlessZoneZero.exe"" %command%", written);
        Assert.Contains(dialogs.Infos, i => i.Contains("写入成功"));
        // 原有内容保留
        Assert.Contains("4162040_eula_0", File.ReadAllText(ConfigPath));
    }

    [Fact]
    public async Task AbortsWhenSteamRunningAndUserDeclines()
    {
        var dialogs = new FakeDialogs { ConfirmResult = false };
        var settings = Settings();
        var vm = CustomManifestViewModelTests.NewVm(
            store: new FakeStore(settings), dialogs: dialogs, guard: new FakeGuard(running: true));
        vm.LoadSettings();

        await vm.WriteLaunchOptionsCommand.ExecuteAsync(null);

        Assert.Null(new LaunchOptionsStore().Read(ConfigPath, "4162040"));
    }

    [Fact]
    public async Task ExplainsWhenAccountCannotBeFound()
    {
        var dialogs = new FakeDialogs();
        var settings = Settings();
        settings.SteamInstallPath = Path.Combine(_root.FullName, "no-steam-here");
        var vm = CustomManifestViewModelTests.NewVm(store: new FakeStore(settings), dialogs: dialogs);
        vm.LoadSettings();

        await vm.WriteLaunchOptionsCommand.ExecuteAsync(null);

        Assert.Contains(dialogs.Infos, i => i.Contains("无法定位") || i.Contains("账号"));
    }

    [Fact]
    public void Detect_AutoCorrectsSteamIdFromLocalAccount()
    {
        var locator = new FakeLocator(new SteamEnvironment(
            _root.FullName,
            Path.Combine(_root.FullName, "steam.exe"),
            new[] { new LibraryInfo(_root.FullName, Path.Combine(_root.FullName, "steamapps")) }));
        var dialogs = new FakeDialogs();
        var vm = new SettingsViewModel(new SettingsCoordinator(new FakeStore()), locator, dialogs,
            new UpdateCoordinator(new FakeUpdateChecker()), new FakeUrlLauncher(), new FakeUpdateInstaller())
        {
            SteamId64 = "76561198000000000"   // 错误值
        };

        vm.DetectCommand.Execute(null);

        Assert.Equal("76561197972611406", vm.SteamId64);
        Assert.Contains(dialogs.Infos, i => i.Contains("已校正"));
    }
}
