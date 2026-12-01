using SteamSideload.Core.Models;
using SteamSideload.Core.Services;
using SteamSideload.Core.Tests.TestSupport;
using Xunit;

namespace SteamSideload.Core.Tests;

public class SettingsCoordinatorTests
{
    private sealed class MemoryStore : IPresetStore
    {
        private AppSettings _current;

        public MemoryStore(AppSettings? initial = null) => _current = initial ?? new AppSettings();

        public string SettingsFilePath => "memory://settings.json";

        public AppSettings Load() => _current;

        public void Save(AppSettings settings) => _current = settings;
    }

    [Fact]
    public void Constructor_LoadsCurrentFromStore()
    {
        var store = new MemoryStore(new AppSettings { SteamId64 = "76561198000000000" });

        var coordinator = new SettingsCoordinator(store);

        Assert.Equal("76561198000000000", coordinator.Current.SteamId64);
    }

    [Fact]
    public void Save_PersistsAndRaisesChanged()
    {
        var store = new MemoryStore();
        var coordinator = new SettingsCoordinator(store);
        var raised = 0;
        coordinator.Changed += (_, _) => raised++;

        coordinator.Save(new AppSettings { DefaultLibraryPath = @"D:\SteamLibrary" });

        Assert.Equal(1, raised);
        Assert.Equal(@"D:\SteamLibrary", store.Load().DefaultLibraryPath);
        Assert.Equal(@"D:\SteamLibrary", coordinator.Current.DefaultLibraryPath);
    }
}
