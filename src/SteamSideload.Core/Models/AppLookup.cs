namespace SteamSideload.Core.Models;

/// <summary>
/// 一个 depot 候选。同一声明里常混着主内容、语言包、其他平台和 DLC，
/// 界面需要把它们列出来让用户手改。
/// </summary>
/// <param name="DepotId">Steam depot id。</param>
/// <param name="SizeBytes">该 depot 当前 manifest 的体积；未知为 0。</param>
/// <param name="Language">语言包标识（如 schinese）；主内容为空。</param>
/// <param name="OsList">平台限制（如 windows）；无限制为空。</param>
/// <param name="ManifestGid">public 分支的 manifest gid；缺失为空串。</param>
public sealed record DepotCandidate(
    string DepotId,
    long SizeBytes,
    string Language,
    string OsList,
    string ManifestGid,
    long DownloadBytes = 0)
{
    /// <summary>候选下拉的展示文本，例如 <c>221 · 主内容 · 5.1 GB</c>。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Display
    {
        get
        {
            var kind = Language.Length > 0
                ? $"语言 {Language}"
                : OsList.Length > 0
                    ? OsList
                    : "主内容";
            return $"{DepotId} · {kind} · {SizeText}";
        }
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public string SizeText => SizeBytes > 0
        ? SizeBytes >= 1024L * 1024 * 1024
            ? $"{SizeBytes / 1024d / 1024d / 1024d:F1} GB"
            : $"{SizeBytes / 1024d / 1024d:F0} MB"
        : "体积未知";
}

/// <summary>
/// 只用一个 AppID 就够的一次查询结果：SteamDB 能直接给出的全部字段。
/// </summary>
/// <param name="AppName">common.name，即库里的显示名。</param>
/// <param name="InstallDir">config.installdir，即 common 下的目录名。</param>
/// <param name="DefaultExecutable">config.launch 里首个可执行文件名；缺失为空串。</param>
/// <param name="BuildId">public 分支 buildid。</param>
/// <param name="Depots">全部可用 depot 候选，按推荐顺序排列（第一个为自动选中项）。</param>
/// <param name="Homepage">游戏官网，取自 <c>extended.homepage</c>；缺失为空串。</param>
public sealed record AppLookup(
    string AppName,
    string InstallDir,
    string DefaultExecutable,
    string BuildId,
    IReadOnlyList<DepotCandidate> Depots,
    string ClientIconHash = "",
    IReadOnlyDictionary<string, string>? HeaderImages = null,
    string Homepage = "")
{
    /// <summary>
    /// 按语言取商店头图相对路径（形如 <c>{hash}/header_schinese.jpg</c>）。
    /// 优先请求的语言，其次英文，再退到任意一个。
    /// </summary>
    public string HeaderImageFor(string? language)
    {
        if (HeaderImages == null || HeaderImages.Count == 0)
            return "";

        var lang = (language ?? "").Trim();
        if (lang.Length > 0 && HeaderImages.TryGetValue(lang, out var exact))
            return exact;

        if (HeaderImages.TryGetValue("english", out var english))
            return english;

        return HeaderImages.Values.FirstOrDefault() ?? "";
    }
    /// <summary>自动选中的 depot；没有候选时为 null。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public DepotCandidate? PrimaryDepot => Depots.Count > 0 ? Depots[0] : null;

    [System.Text.Json.Serialization.JsonIgnore]
    public string PrimaryDepotId => PrimaryDepot?.DepotId ?? "";

    [System.Text.Json.Serialization.JsonIgnore]
    public string PrimaryManifest => PrimaryDepot?.ManifestGid ?? "";

    /// <summary>按 depot 取 manifest；该 depot 不在候选里时回落到推荐项。</summary>
    public string ManifestFor(string depotId)
    {
        var match = Depots.FirstOrDefault(d => d.DepotId == (depotId ?? "").Trim());
        return match?.ManifestGid is { Length: > 0 } gid ? gid : PrimaryManifest;
    }
}
