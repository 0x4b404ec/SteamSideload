using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;

using SteamSideload.Core.Models;
using SteamSideload.Core.Services;

namespace SteamSideload.App.Infrastructure;

/// <summary>已下载并解压到暂存区的新版本。</summary>
/// <param name="RootDirectory">本次更新的临时根目录，重启后由新版本清理。</param>
/// <param name="StagingDirectory">解压出来的程序目录，更新器从这里读取文件。</param>
/// <param name="ExecutablePath">暂存区里的新 exe，运行它即进入 <c>--apply-update</c>。</param>
public sealed record StagedUpdate(string RootDirectory, string StagingDirectory, string ExecutablePath);

public interface IUpdateInstaller
{
    /// <summary>下载 → 校验 → 解压到暂存区。任何一步失败都抛异常，且不在目标目录留下改动。</summary>
    Task<StagedUpdate> StageAsync(UpdatePackage package, IProgress<double>? progress, CancellationToken ct);

    /// <summary>启动暂存区里的新版本作为更新器，然后调用方应立即退出。</summary>
    void LaunchUpdater(StagedUpdate staged, string targetDirectory, int currentProcessId);
}

public sealed class UpdateInstaller : IUpdateInstaller
{
    private const long MaxPackageBytes = 512L * 1024 * 1024;

    private readonly IUpdateDownloader _download;

    public UpdateInstaller(IUpdateDownloader download) => _download = download;

    public async Task<StagedUpdate> StageAsync(
        UpdatePackage package,
        IProgress<double>? progress,
        CancellationToken ct)
    {
        if (package.Checksum is null)
        {
            // 没有校验文件的版本不放行：宁可让用户手动下载，也不能装一个无法验证来源的包。
            throw new InvalidOperationException("该版本未提供校验文件（.sha256），无法自动更新。请到 Release 页面手动下载。");
        }

        if (package.Archive.SizeBytes > MaxPackageBytes)
            throw new InvalidOperationException($"安装包体积异常（{package.Archive.SizeBytes} 字节），已中止。");

        var root = Path.Combine(
            Path.GetTempPath(),
            "SteamSideload-update-" + Guid.NewGuid().ToString("N")[..8]);

        Directory.CreateDirectory(root);
        var archivePath = Path.Combine(root, "package.zip");

        await _download.DownloadAsync(package.Archive.DownloadUrl, archivePath, progress, ct);

        var expected = UpdateIntegrity.ParseSha256(
            await _download.ReadTextAsync(package.Checksum.DownloadUrl, ct));

        if (expected is null)
            throw new InvalidOperationException("校验文件内容无法解析，已中止更新（未改动任何文件）。");

        var actual = await UpdateIntegrity.ComputeSha256Async(archivePath, ct);
        if (!UpdateIntegrity.Matches(expected, actual))
            throw new InvalidOperationException("安装包校验不通过（可能传输损坏或被篡改），已中止更新（未改动任何文件）。");

        var staging = Path.Combine(root, "app");
        ZipFile.ExtractToDirectory(archivePath, staging);

        var executable = Path.Combine(staging, "SteamSideload.exe");
        if (!File.Exists(executable))
            throw new InvalidOperationException("安装包里没有 SteamSideload.exe，已中止更新（未改动任何文件）。");

        return new StagedUpdate(root, staging, executable);
    }

    public void LaunchUpdater(StagedUpdate staged, string targetDirectory, int currentProcessId)
    {
        var startInfo = new ProcessStartInfo(staged.ExecutablePath)
        {
            UseShellExecute = false,
            WorkingDirectory = staged.StagingDirectory
        };

        startInfo.ArgumentList.Add(UpdateApplyCommand.Switch);
        startInfo.ArgumentList.Add(staged.StagingDirectory);
        startInfo.ArgumentList.Add(targetDirectory);
        startInfo.ArgumentList.Add(currentProcessId.ToString(CultureInfo.InvariantCulture));

        Process.Start(startInfo);
    }
}
