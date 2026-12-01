using SteamSideload.Core.Models;
using SteamSideload.Core.Services;
using SteamSideload.Core.Tests.TestSupport;
using Xunit;

namespace SteamSideload.Core.Tests;

public class PresetStoreTests
{
    [Fact]
    public void SaveAndLoad_RoundTripsAllFields()
    {
        using var tmp = new TempDirectory();
        var store = new PresetStore(tmp.Path);
        var settings = new AppSettings
        {
            SteamId64 = "76561198000000000",
            DefaultLibraryPath = @"D:\SteamLibrary"
        };
        settings.Presets.Add(new CustomManifestPreset
        {
            Name = "鸣潮",
            AppId = "3513350",
            LaunchArguments = "-krqlv=uhd",
            TargetLibraryPath = @"E:\Lib"
        });

        store.Save(settings);
        var loaded = store.Load();

        Assert.Equal("76561198000000000", loaded.SteamId64);
        Assert.Equal(@"D:\SteamLibrary", loaded.DefaultLibraryPath);
        var preset = Assert.Single(loaded.Presets);
        Assert.Equal("鸣潮", preset.Name);
        Assert.Equal("-krqlv=uhd", preset.LaunchArguments);
        Assert.Equal(@"E:\Lib", preset.TargetLibraryPath);
    }

    [Fact]
    public void Load_ReturnsEmptyWhenFileMissing()
    {
        using var tmp = new TempDirectory();
        Assert.Empty(new PresetStore(tmp.Path).Load().Presets);
    }

    [Fact]
    public void Load_BacksUpCorruptFileAndReturnsEmpty()
    {
        using var tmp = new TempDirectory();
        File.WriteAllText(Path.Combine(tmp.Path, "settings.json"), "{ broken");
        var log = new FakeLogSink();

        var settings = new PresetStore(tmp.Path, log).Load();

        Assert.Empty(settings.Presets);
        Assert.Single(log.Errors);
        Assert.Single(Directory.GetFiles(tmp.Path, "settings.json.corrupt-*"));
    }

    [Fact]
    public void IsPortable_TrueOnlyWhenSettingsBesideExe()
    {
        using var tmp = new TempDirectory();

        Assert.False(PresetStore.IsPortable(tmp.Path));

        File.WriteAllText(Path.Combine(tmp.Path, "settings.json"), "{}");
        Assert.True(PresetStore.IsPortable(tmp.Path));
    }

    [Fact]
    public void Save_WritesUtf8WithoutBom()
    {
        using var tmp = new TempDirectory();

        new PresetStore(tmp.Path).Save(new AppSettings());

        var bytes = File.ReadAllBytes(Path.Combine(tmp.Path, "settings.json"));
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
    }
}
