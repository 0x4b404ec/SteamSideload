using SteamSideload.Core.Models;

namespace SteamSideload.Core.Services;

/// <summary>
/// 按「版本 + 安装形态」精确挑选要下载的资产。
/// 必须精确匹配文件名：框架依赖包名是自包含包名的前缀，
/// 用 Contains 会把 66 MB 的自包含包当成 3 MB 的框架依赖包下下来。
/// </summary>
public static class UpdatePackageSelector
{
    public const string ChecksumSuffix = ".sha256";

    /// <summary>CI 产出的资产名规则，改这里就要同步改 <c>.github/workflows/release.yml</c>。</summary>
    public static string ExpectedArchiveName(string version, UpdateInstallKind kind) =>
        kind == UpdateInstallKind.SelfContained
            ? $"SteamSideload-{version}-win-x64-selfcontained.zip"
            : $"SteamSideload-{version}-win-x64.zip";

    /// <summary>找不到对应 zip 时返回 null（例如该版本漏传了资产）。</summary>
    public static UpdatePackage? Select(
        IReadOnlyList<ReleaseAsset>? assets,
        string version,
        UpdateInstallKind kind)
    {
        if (assets is null || assets.Count == 0 || string.IsNullOrWhiteSpace(version))
            return null;

        var expected = ExpectedArchiveName(version.Trim(), kind);

        var archive = assets.FirstOrDefault(
            a => string.Equals(a.Name, expected, StringComparison.OrdinalIgnoreCase));
        if (archive is null)
            return null;

        var checksum = assets.FirstOrDefault(
            a => string.Equals(a.Name, expected + ChecksumSuffix, StringComparison.OrdinalIgnoreCase));

        return new UpdatePackage(kind, archive, checksum);
    }

    /// <summary>
    /// 判断安装形态：exe 旁边还有 <c>SteamSideload.dll</c> 就是框架依赖。
    /// 单文件自包含发布只有 exe，所以"没有 dll"即可判定。
    /// </summary>
    public static UpdateInstallKind DetectKind(string appDirectory) =>
        File.Exists(Path.Combine(appDirectory, "SteamSideload.dll"))
            ? UpdateInstallKind.FrameworkDependent
            : UpdateInstallKind.SelfContained;
}
