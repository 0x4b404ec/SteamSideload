using SteamSideload.Core.Models;

namespace SteamSideload.Core.Services;

/// <summary>
/// 把 <see cref="AcfRequest"/> 渲染为 Steam 的 AppState ACF 文本。
/// 纯函数，不触盘；落盘与编码由 <c>AppManifestWriter</c> 负责。
/// </summary>
public static class AcfContentBuilder
{
    private const string DefaultLanguage = "schinese";

    /// <summary>
    /// 生成 ACF 全文（CRLF 换行，行尾带换行符）。
    /// 必填字段为空白时抛 <see cref="ArgumentException"/>，参数名即字段名。
    /// </summary>
    public static string Build(AcfRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        Require(request.AppId, nameof(request.AppId));
        Require(request.DepotId, nameof(request.DepotId));
        Require(request.DisplayName, nameof(request.DisplayName));
        Require(request.InstallDir, nameof(request.InstallDir));
        Require(request.BuildId, nameof(request.BuildId));
        Require(request.Manifest, nameof(request.Manifest));
        Require(request.SteamExePath, nameof(request.SteamExePath));

        var appId = Escape(request.AppId);
        var depotId = Escape(request.DepotId);
        var displayName = Escape(request.DisplayName);
        var installDir = Escape(request.InstallDir);
        var buildId = Escape(request.BuildId);
        var manifest = Escape(request.Manifest);
        var lastOwner = Escape(request.LastOwner);
        var launcherPath = Escape(request.SteamExePath);
        var language = Escape(string.IsNullOrWhiteSpace(request.Language) ? DefaultLanguage : request.Language);

        // 与服务器对齐：TargetBuildID 指向当前 build，下载字节数取 depot manifest 的 download；
        // BytesDownloaded 必须等值，否则 Steam 会认为"要下 X、已下 0"，可能触发下载。
        var downloadBytes = Math.Max(0, request.DownloadBytes).ToString();

        var acf = $$"""
            "AppState"
            {
            	"appid"		"{{appId}}"
            	"universe"		"1"
            	"LauncherPath"		"{{launcherPath}}"
            	"name"		"{{displayName}}"
            	"StateFlags"		"4"
            	"installdir"		"{{installDir}}"
            	"LastUpdated"		"0"
            	"LastPlayed"		"0"
            	"SizeOnDisk"		"0"
            	"StagingSize"		"0"
            	"buildid"		"{{buildId}}"
            	"LastOwner"		"{{lastOwner}}"
            	"DownloadType"		"1"
            	"UpdateResult"		"0"
            	"BytesToDownload"		"{{downloadBytes}}"
            	"BytesDownloaded"		"{{downloadBytes}}"
            	"BytesToStage"		"0"
            	"BytesStaged"		"0"
            	"TargetBuildID"		"{{buildId}}"
            	"AutoUpdateBehavior"		"1"
            	"AllowOtherDownloadsWhileRunning"		"0"
            	"ScheduledAutoUpdate"		"0"
            	"InstalledDepots"
            	{
            		"{{depotId}}"
            		{
            			"manifest"		"{{manifest}}"
            			"size"		"0"
            		}
            	}
            	"SharedDepots"
            	{
            		"228989"		"228980"
            	}
            	"UserConfig"
            	{
            		"language"		"{{language}}"
            	}
            	"MountedConfig"
            	{
            		"language"		"{{language}}"
            	}
            }
            """;

        return ToCrLf(acf);
    }

    /// <summary>
    /// ACF 是带引号的 VDF 风格文本：任何字段里的 <c>\</c> 与 <c>"</c> 都必须转义，
    /// 否则 Steam 会解析出截断值，甚至把后续行当成新键——只转义路径是不够的。
    /// </summary>
    private static string Escape(string value) =>
        value.Trim().Replace("\\", "\\\\").Replace("\"", "\\\"");

    private static void Require(string? value, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException($"字段不能为空：{fieldName}", fieldName);
    }

    /// <summary>
    /// 源码换行取决于文件编码（LF/CRLF 都可能），ACF 必须是 CRLF，
    /// 因此统一规范化，避免不同 checkout 配置产出不同文件。
    /// </summary>
    private static string ToCrLf(string text)
    {
        var normalized = text.Replace("\r\n", "\n").Replace("\n", "\r\n");
        return normalized.EndsWith("\r\n", StringComparison.Ordinal) ? normalized : normalized + "\r\n";
    }
}
