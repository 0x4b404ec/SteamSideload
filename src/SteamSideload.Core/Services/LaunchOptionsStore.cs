using System.Text;
using System.Text.RegularExpressions;

namespace SteamSideload.Core.Services;

public sealed record LaunchOptionsWriteResult(
    string ConfigPath,
    string? BackupPath,
    bool AppBlockCreated,
    string LaunchOptions);

/// <summary>
/// 读写 Steam 的 <c>localconfig.vdf</c> 里的启动选项
/// （<c>Software\Valve\Steam\apps\[AppID]\LaunchOptions</c>）。
///
/// 设计约束：
/// <list type="bullet">
/// <item>只做文本级"外科手术"——定位目标 AppID 的块，替换/插入一行，不重新序列化整个文件；
///       1.5 万行的私有格式，整体重写风险太高。</item>
/// <item>写前必备份、写后回读校验，不一致就还原。</item>
/// <item>Steam 运行时会在退出时用内存态覆盖该文件，调用方必须先确认 Steam 已退出。</item>
/// </list>
/// </summary>
public sealed class LaunchOptionsStore
{
    private static readonly Regex AppsLine = new("^\\s*\"apps\"\\s*$", RegexOptions.Multiline);

    private readonly ILogSink? _log;

    public LaunchOptionsStore(ILogSink? log = null) => _log = log;

    /// <summary>读取某 AppID 当前的启动选项；没有返回 null。</summary>
    public string? Read(string configPath, string appId)
    {
        if (!File.Exists(configPath))
            return null;

        var text = File.ReadAllText(configPath);
        return TryFindAppBlock(text, appId, out var blockStart, out var blockEnd)
            ? ExtractLaunchOptions(text, blockStart, blockEnd)?.Unescape()
            : null;
    }

    /// <summary>
    /// 写入启动选项：已存在则替换值，App 块存在但没有该项则插入，整块不存在则新建。
    /// 失败抛异常且不改动原文件。
    /// </summary>
    public LaunchOptionsWriteResult Write(string configPath, string appId, string launchOptions)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(appId);
        ArgumentException.ThrowIfNullOrWhiteSpace(launchOptions);

        if (!File.Exists(configPath))
            throw new FileNotFoundException("找不到 Steam 的 localconfig.vdf", configPath);

        var original = File.ReadAllText(configPath);
        var newline = original.Contains("\r\n") ? "\r\n" : "\n";
        var escaped = launchOptions.Escape();

        string updated;
        bool appBlockExisted;

        if (TryFindAppBlock(original, appId, out var blockStart, out var blockEnd))
        {
            appBlockExisted = true;
            updated = UpsertInExistingBlock(original, blockStart, blockEnd, escaped, newline);
        }
        else
        {
            appBlockExisted = false;
            updated = InsertNewAppBlock(original, appId, escaped, newline);
        }

        var backupPath = $"{configPath}.bak.{DateTime.Now:yyyyMMddHHmmss}";
        File.Copy(configPath, backupPath, overwrite: false);

        try
        {
            File.WriteAllText(configPath, updated, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            var readBack = Read(configPath, appId);
            if (!string.Equals(readBack, launchOptions, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"写入后回读不一致（期望「{launchOptions}」，实际「{readBack ?? "空"}」），已还原原文件。");
            }

            return new LaunchOptionsWriteResult(configPath, backupPath, !appBlockExisted, launchOptions);
        }
        catch
        {
            try
            {
                File.Copy(backupPath, configPath, overwrite: true);
            }
            catch (Exception restoreError)
            {
                _log?.Error($"还原 localconfig.vdf 失败：{restoreError.Message}");
            }

            throw;
        }
    }

    private static string UpsertInExistingBlock(string text, int blockStart, int blockEnd, string escapedValue, string newline)
    {
        var block = text[blockStart..(blockEnd + 1)];
        var optionsMatch = Regex.Match(block, "\"LaunchOptions\"[ \\t]+\"[^\"]*\"");

        if (optionsMatch.Success)
        {
            var absolute = blockStart + optionsMatch.Index;
            var replacement = $"\"LaunchOptions\"\t\t\"{escapedValue}\"";
            return text[..absolute] + replacement + text[(absolute + optionsMatch.Length)..];
        }

        // 已有 App 块但没有 LaunchOptions：插到块首（紧跟左花括号后的换行）。
        var insertionPoint = text.IndexOf('\n', blockStart);
        if (insertionPoint < 0)
            throw new InvalidOperationException("App 块格式异常，无法定位插入点。");

        var indent = DetectIndent(text, blockStart) + "\t";
        var line = $"{indent}\"LaunchOptions\"\t\t\"{escapedValue}\"{newline}";
        return text[..(insertionPoint + 1)] + line + text[(insertionPoint + 1)..];
    }

    private static string InsertNewAppBlock(string text, string appId, string escapedValue, string newline)
    {
        var apps = AppsLine.Match(text);
        if (!apps.Success)
            throw new InvalidOperationException("localconfig.vdf 里找不到 Software > Valve > Steam > apps，无法写入。");

        // 定位 apps 的块结束（花括号配对），把新块插在它前面。
        var braceStart = text.IndexOf('{', apps.Index);
        if (braceStart < 0)
            throw new InvalidOperationException("apps 节点格式异常。");

        var braceEnd = FindMatchingBrace(text, braceStart);
        if (braceEnd < 0)
            throw new InvalidOperationException("apps 节点的花括号不配对。");

        var appsIndent = DetectIndent(text, apps.Index);
        var childIndent = appsIndent + "\t";
        var valueIndent = childIndent + "\t";

        var block = new StringBuilder()
            .Append(childIndent).Append('"').Append(appId).Append('"').Append(newline)
            .Append(childIndent).Append('{').Append(newline)
            .Append(valueIndent).Append("\"LaunchOptions\"\t\t\"").Append(escapedValue).Append('"').Append(newline)
            .Append(childIndent).Append('}').Append(newline)
            .ToString();

        // 插到 apps 的右花括号所在行的行首
        var lineStart = text.LastIndexOf('\n', braceEnd);
        var at = lineStart < 0 ? braceEnd : lineStart + 1;

        return text[..at] + block + text[at..];
    }

    private static bool TryFindAppBlock(string text, string appId, out int blockStart, out int blockEnd)
    {
        blockStart = -1;
        blockEnd = -1;

        var apps = AppsLine.Match(text);
        if (!apps.Success)
            return false;

        var appsBrace = text.IndexOf('{', apps.Index);
        if (appsBrace < 0)
            return false;

        var appsEnd = FindMatchingBrace(text, appsBrace);
        if (appsEnd < 0)
            return false;

        var searchArea = text[(appsBrace + 1)..appsEnd];
        var appMatch = Regex.Match(searchArea, $"^\\s*\"{Regex.Escape(appId)}\"\\s*$", RegexOptions.Multiline);
        if (!appMatch.Success)
            return false;

        var absolute = appsBrace + 1 + appMatch.Index;
        var brace = text.IndexOf('{', absolute);
        if (brace < 0)
            return false;

        var end = FindMatchingBrace(text, brace);
        if (end < 0)
            return false;

        blockStart = brace;
        blockEnd = end;
        return true;
    }

    private static string? ExtractLaunchOptions(string text, int blockStart, int blockEnd)
    {
        var block = text[blockStart..(blockEnd + 1)];
        var match = Regex.Match(block, "\"LaunchOptions\"[ \\t]+\"((?:[^\"\\\\]|\\\\.)*)\"");
        return match.Success ? match.Groups[1].Value : null;
    }

    private static int FindMatchingBrace(string text, int openBraceIndex)
    {
        var depth = 0;
        for (var i = openBraceIndex; i < text.Length; i++)
        {
            if (text[i] == '{')
                depth++;
            else if (text[i] == '}')
            {
                depth--;
                if (depth == 0)
                    return i;
            }
        }

        return -1;
    }

    private static string DetectIndent(string text, int index)
    {
        var lineStart = text.LastIndexOf('\n', Math.Max(0, index - 1));
        var indentStart = lineStart < 0 ? 0 : lineStart + 1;

        var length = 0;
        while (indentStart + length < text.Length && (text[indentStart + length] == '\t' || text[indentStart + length] == ' '))
            length++;

        return text.Substring(indentStart, length);
    }
}

internal static class VdfStringExtensions
{
    /// <summary>VDF 值转义：反斜杠与引号。</summary>
    public static string Escape(this string value) =>
        value.Replace("\\", "\\\\").Replace("\"", "\\\"");

    public static string Unescape(this string value) =>
        value.Replace("\\\"", "\"").Replace("\\\\", "\\");
}
