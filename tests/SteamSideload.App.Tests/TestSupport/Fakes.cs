using SteamSideload.App.Infrastructure;
using SteamSideload.Core.Models;
using SteamSideload.Core.Services;

namespace SteamSideload.App.Tests.TestSupport;

public sealed class FakeStore : IPresetStore
{
    private AppSettings _settings;

    public FakeStore(AppSettings? settings = null) => _settings = settings ?? new AppSettings();

    public string SettingsFilePath => "memory://settings.json";

    public int SaveCount { get; private set; }

    /// <summary>模拟配置目录不可写（例如程序装在 Program Files）。</summary>
    public Exception? ThrowOnSave { get; set; }

    public AppSettings Load() => _settings;

    public void Save(AppSettings settings)
    {
        if (ThrowOnSave != null)
            throw ThrowOnSave;

        _settings = settings;
        SaveCount++;
    }
}

public sealed class FakeLocator : ISteamLocator
{
    private readonly SteamEnvironment _environment;

    public FakeLocator(SteamEnvironment? environment = null) =>
        _environment = environment ?? new SteamEnvironment(null, string.Empty, Array.Empty<LibraryInfo>());

    public SteamEnvironment Detect() => _environment;
}

public sealed class FakeDialogs : IDialogService
{
    public bool ConfirmResult { get; set; } = true;
    public string? PromptResult { get; set; }
    public List<string> Infos { get; } = new();
    public List<string> Confirms { get; } = new();
    public List<string> Prompts { get; } = new();

    public void Info(string title, string message) => Infos.Add($"{title}|{message}");

    public bool Confirm(string title, string message, string primaryText = "确定", string closeText = "取消")
    {
        Confirms.Add($"{title}|{message}");
        return ConfirmResult;
    }

    public string? Prompt(string title, string defaultText)
    {
        Prompts.Add($"{title}|{defaultText}");
        return PromptResult;
    }
}
