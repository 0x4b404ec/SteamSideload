using System.IO;

using SteamSideload.App.Infrastructure;
using SteamSideload.Core.Models;
using SteamSideload.Core.Services;

namespace SteamSideload.App.Tests.TestSupport;

public sealed class FakeWriter : IAppManifestWriter
{
    public List<(AcfRequest Request, string LibraryPath, string PlaceholderRelPath, WriteOptions Options)> Calls { get; } = new();

    public (AcfRequest Request, string LibraryPath, string PlaceholderRelPath, WriteOptions Options)? LastCall =>
        Calls.Count == 0 ? null : Calls[^1];

    public Exception? ThrowOnWrite { get; set; }

    public WriteOutcome Write(AcfRequest request, string libraryPath, string placeholderRelPath, WriteOptions options)
    {
        if (ThrowOnWrite != null)
            throw ThrowOnWrite;

        Calls.Add((request, libraryPath, placeholderRelPath, options));
        return new WriteOutcome(
            Path.Combine(libraryPath, "steamapps", $"appmanifest_{request.AppId}.acf"),
            null,
            false,
            new PlaceholderOutcome(
                Path.Combine(libraryPath, "steamapps", "common", request.InstallDir),
                Path.Combine(libraryPath, "steamapps", "common", request.InstallDir, placeholderRelPath),
                true,
                true));
    }
}

public sealed class FakeScanner : ILibraryScanner
{
    private readonly IReadOnlyList<InstalledApp> _apps;

    public FakeScanner(IReadOnlyList<InstalledApp>? apps = null) => _apps = apps ?? Array.Empty<InstalledApp>();

    public IReadOnlyList<InstalledApp> Scan(string steamAppsPath) => _apps;
}

public sealed class FakeGuard : ISteamProcessGuard
{
    private readonly bool _running;

    public FakeGuard(bool running = false) => _running = running;

    public bool IsSteamRunning() => _running;
}

public sealed class FakeSteamDb : ISteamDbClient
{
    private readonly DepotInfo? _info;

    public FakeSteamDb(DepotInfo? info = null) => _info = info;

    public int CallCount { get; private set; }

    public Task<DepotInfo?> FetchAsync(string appId, string depotId, CancellationToken ct)
    {
        CallCount++;
        return Task.FromResult(_info);
    }
}

public sealed class FakeClipboard : IClipboardService
{
    public string? Text { get; private set; }

    public void SetText(string text) => Text = text;
}
