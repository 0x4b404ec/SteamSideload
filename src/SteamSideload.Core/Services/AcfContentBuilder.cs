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

        // ACF 内的 Windows 路径必须写成双反斜杠，Steam 才能正确解析。
        var launcherPath = request.SteamExePath.Replace("\\", "\\\\");
        var language = string.IsNullOrWhiteSpace(request.Language) ? DefaultLanguage : request.Language.Trim();

        var acf = $$"""
            "AppState"
            {
            	"appid"		"{{request.AppId.Trim()}}"
            	"universe"		"1"
            	"LauncherPath"		"{{launcherPath}}"
            	"name"		"{{request.DisplayName.Trim()}}"
            	"StateFlags"		"4"
            	"installdir"		"{{request.InstallDir.Trim()}}"
            	"LastUpdated"		"0"
            	"LastPlayed"		"0"
            	"SizeOnDisk"		"0"
            	"StagingSize"		"0"
            	"buildid"		"{{request.BuildId.Trim()}}"
            	"LastOwner"		"{{request.LastOwner.Trim()}}"
            	"DownloadType"		"1"
            	"UpdateResult"		"0"
            	"BytesToDownload"		"0"
            	"BytesDownloaded"		"0"
            	"BytesToStage"		"0"
            	"BytesStaged"		"0"
            	"TargetBuildID"		"0"
            	"AutoUpdateBehavior"		"1"
            	"AllowOtherDownloadsWhileRunning"		"0"
            	"ScheduledAutoUpdate"		"0"
            	"InstalledDepots"
            	{
            		"{{request.DepotId.Trim()}}"
            		{
            			"manifest"		"{{request.Manifest.Trim()}}"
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
