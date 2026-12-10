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
{    public bool ConfirmResult { get; set; } = true;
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

/// <summary>可控的更新检查桩：直接给出预设结局，不碰网络。</summary>
public sealed class FakeUpdateChecker : IUpdateChecker
{
    public UpdateCheckResult Result { get; set; } = new(UpdateCheckStatus.UpToDate, "0.1.0");

    public int CallCount { get; private set; }

    public Task<UpdateCheckResult> CheckAsync(CancellationToken ct)
    {
        CallCount++;
        return Task.FromResult(Result);
    }
}

/// <summary>记录被打开的链接，可在测试里断言打开的是哪一个。</summary>
public sealed class FakeUrlLauncher : IUrlLauncher
{
    public List<string> Opened { get; } = new();

    /// <summary>模拟没有默认浏览器 / ShellExecute 失败。</summary>
    public Exception? Throw { get; set; }

    public void Open(string url)
    {
        if (Throw != null)
            throw Throw;

        Opened.Add(url);
    }
}

/// <summary>更新安装器桩：不碰网络与磁盘。</summary>
public sealed class FakeUpdateInstaller : IUpdateInstaller
{
    public StagedUpdate Staged { get; set; } =
        new("memory://root", "memory://staging", "memory://staging/SteamSideload.exe");

    public Exception? ThrowOnStage { get; set; }

    public int StageCount { get; private set; }

    public UpdatePackage? LastPackage { get; private set; }

    public IProgress<double>? LastProgress { get; private set; }

    public List<StagedUpdate> Launched { get; } = new();

    public Task<StagedUpdate> StageAsync(UpdatePackage package, IProgress<double>? progress, CancellationToken ct)
    {
        StageCount++;
        LastPackage = package;
        LastProgress = progress;

        return ThrowOnStage != null
            ? Task.FromException<StagedUpdate>(ThrowOnStage)
            : Task.FromResult(Staged);
    }

    public void LaunchUpdater(StagedUpdate staged, string targetDirectory, int currentProcessId) =>
        Launched.Add(staged);
}
