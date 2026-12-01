using SteamSideload.Core.Services;
using SteamSideload.Core.Tests.TestSupport;
using Xunit;

namespace SteamSideload.Core.Tests;

public class LaunchOptionsStoreTests
{
    private const string Sample = """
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
        					"440"
        					{
        						"LaunchOptions"		"-novid %command%"
        					}
        					"4162040"
        					{
        						"4162040_eula_0"		"3"
        						"LastPlayed"		"1796040101"
        					}
        				}
        			}
        		}
        	}
        }
        """;

    private static string WriteSample(TempDirectory tmp)
    {
        var path = Path.Combine(tmp.Path, "localconfig.vdf");
        File.WriteAllText(path, Sample.Replace("\r\n", "\n"));
        return path;
    }

    [Fact]
    public void Read_ReturnsExistingValue()
    {
        using var tmp = new TempDirectory();
        var path = WriteSample(tmp);

        Assert.Equal("-novid %command%", new LaunchOptionsStore().Read(path, "440"));
    }

    [Fact]
    public void Read_ReturnsNullWhenAppHasNoLaunchOptions()
    {
        using var tmp = new TempDirectory();

        Assert.Null(new LaunchOptionsStore().Read(WriteSample(tmp), "4162040"));
    }

    [Fact]
    public void Write_ReplacesExistingValueOnly()
    {
        using var tmp = new TempDirectory();
        var path = WriteSample(tmp);

        var result = new LaunchOptionsStore().Write(path, "440", @"C:\Game\a.exe %command%");

        Assert.Equal(@"C:\Game\a.exe %command%", new LaunchOptionsStore().Read(path, "440"));
        Assert.False(result.AppBlockCreated);
        Assert.True(File.Exists(result.BackupPath));
        // 其它内容原样保留
        var text = File.ReadAllText(path);
        Assert.Contains("\"4162040_eula_0\"", text);
        Assert.Contains("\"LastPlayed\"", text);
    }

    [Fact]
    public void Write_InsertsIntoExistingAppBlock()
    {
        using var tmp = new TempDirectory();
        var path = WriteSample(tmp);

        var result = new LaunchOptionsStore().Write(path, "4162040", @"""D:\Game\zzz.exe"" %command%");

        Assert.False(result.AppBlockCreated);
        Assert.Equal(@"""D:\Game\zzz.exe"" %command%", new LaunchOptionsStore().Read(path, "4162040"));
        Assert.Contains("4162040_eula_0", File.ReadAllText(path));
    }

    [Fact]
    public void Write_CreatesAppBlockWhenMissing()
    {
        using var tmp = new TempDirectory();
        var path = WriteSample(tmp);

        var result = new LaunchOptionsStore().Write(path, "4783780", @"D:\Other\game.exe %command%");

        Assert.True(result.AppBlockCreated);
        Assert.Equal(@"D:\Other\game.exe %command%", new LaunchOptionsStore().Read(path, "4783780"));
        // 原有条目不受影响
        Assert.Equal("-novid %command%", new LaunchOptionsStore().Read(path, "440"));
        Assert.Contains("\"4162040_eula_0\"", File.ReadAllText(path));
    }

    [Fact]
    public void Write_EscapesBackslashesAndQuotes()
    {
        using var tmp = new TempDirectory();
        var path = WriteSample(tmp);

        var value = @"""D:\游戏\鸣潮\Client.exe"" -krqlv=uhd %command%";
        new LaunchOptionsStore().Write(path, "440", value);

        // 文件里必须是转义形式
        var raw = File.ReadAllText(path);
        Assert.Contains(@"\\", raw);
        Assert.Contains("\\\"", raw);
        // 读回来是原值
        Assert.Equal(value, new LaunchOptionsStore().Read(path, "440"));
    }

    [Fact]
    public void Write_KeepsFileStructureBalanced()
    {
        using var tmp = new TempDirectory();
        var path = WriteSample(tmp);
        new LaunchOptionsStore().Write(path, "4783780", "x %command%");

        var text = File.ReadAllText(path);
        Assert.Equal(text.Count(c => c == '{'), text.Count(c => c == '}'));
    }

    [Fact]
    public void Write_ThrowsWhenAppsSectionMissing()
    {
        using var tmp = new TempDirectory();
        var path = Path.Combine(tmp.Path, "localconfig.vdf");
        File.WriteAllText(path, "\"UserLocalConfigStore\" { }");

        Assert.Throws<InvalidOperationException>(() => new LaunchOptionsStore().Write(path, "1", "x"));
    }

    [Fact]
    public void Write_ThrowsWhenFileMissing()
    {
        using var tmp = new TempDirectory();

        Assert.Throws<FileNotFoundException>(
            () => new LaunchOptionsStore().Write(Path.Combine(tmp.Path, "nope.vdf"), "1", "x"));
    }

    [Fact]
    public void SteamUserData_ConvertsBetweenAccountIdAndSteamId64()
    {
        Assert.Equal("139765598", SteamUserData.ToAccountId("76561198100053528"));
        Assert.Equal("76561198100053528", SteamUserData.ToSteamId64("139765598"));
        Assert.Null(SteamUserData.ToAccountId("123"));
        Assert.Null(SteamUserData.ToAccountId(""));
    }

    [Fact]
    public void SteamUserData_FindsAccountsUnderUserdata()
    {
        using var tmp = new TempDirectory();
        var userdata = Path.Combine(tmp.Path, "userdata");
        foreach (var (account, hasConfig) in new[] { ("139765598", true), ("1280147404", false), ("not-a-number", true) })
        {
            var config = Path.Combine(userdata, account, "config");
            Directory.CreateDirectory(config);
            if (hasConfig)
                File.WriteAllText(Path.Combine(config, "localconfig.vdf"), "x");
        }

        var accounts = SteamUserData.FindAccounts(tmp.Path);

        var account1 = Assert.Single(accounts);
        Assert.Equal("139765598", account1.AccountId);
        Assert.Equal("76561198100053528", account1.SteamId64);
    }

    [Fact]
    public void SteamUserData_PrefersMatchingAccountButFallsBackToSingle()
    {
        using var tmp = new TempDirectory();
        var userdata = Path.Combine(tmp.Path, "userdata");
        foreach (var account in new[] { "139765598", "1280147404" })
        {
            var config = Path.Combine(userdata, account, "config");
            Directory.CreateDirectory(config);
            File.WriteAllText(Path.Combine(config, "localconfig.vdf"), "x");
        }

        // 两个账号：按 SteamID64 精确匹配
        Assert.Equal("1280147404", SteamUserData.FindAccount(tmp.Path, SteamUserData.ToSteamId64("1280147404"))!.AccountId);
        // 配置里的 ID 对不上任何本机账号 → 多账号时返回 null（不猜）
        Assert.Null(SteamUserData.FindAccount(tmp.Path, "76561198100031326"));
    }
}
