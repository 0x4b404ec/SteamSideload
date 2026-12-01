namespace SteamSideload.Core.Validation;

/// <summary>
/// Steam 占位可执行文件名的校验与规范化。
/// 允许子目录（部分游戏的 Steam Executable 登记为 <c>Sub/Launcher.exe</c>），
/// 但必须挡住绝对路径、目录穿越、非法字符与 Windows 保留名。
/// </summary>
public static class PlaceholderNameValidator
{
    private static readonly char[] Separators = ['/', '\\'];

    private static readonly string[] ReservedNames =
    [
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    ];

    /// <summary>
    /// 校验并规范化占位文件名。合法时 <paramref name="exeRelPath"/> 为可直接
    /// <c>Path.Combine</c> 的相对路径（分隔符统一为 <c>\</c>，缺失的 <c>.exe</c> 自动补齐）；
    /// 非法时 <paramref name="exeRelPath"/> 为空串，<paramref name="error"/> 为中文原因。
    /// </summary>
    public static bool TryNormalize(string input, out string exeRelPath, out string error)
    {
        exeRelPath = string.Empty;
        error = string.Empty;

        var trimmed = (input ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            error = "占位文件名不能为空。";
            return false;
        }

        if (Path.IsPathRooted(trimmed))
        {
            error = "不能是绝对路径，请填写相对安装目录的文件名。";
            return false;
        }

        var segments = trimmed.Split(Separators);
        foreach (var segment in segments)
        {
            if (segment.Length == 0)
            {
                error = "路径片段不能为空。";
                return false;
            }

            if (segment is "." or "..")
            {
                error = "不能包含 . 或 .. 路径片段。";
                return false;
            }

            if (!TryValidateSegment(segment, out error))
                return false;
        }

        var last = segments[^1];
        if (!last.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            segments[^1] = last + ".exe";

        exeRelPath = Path.Combine(segments);
        return true;
    }

    /// <summary>
    /// 校验单个目录名（ACF 的 <c>installdir</c>）。不允许多级路径：
    /// 它直接决定文件落在 <c>steamapps\common</c> 下的位置，多一级就可能写到库根目录。
    /// </summary>
    public static bool TryValidateDirectoryName(string input, out string error)
    {
        error = string.Empty;

        var trimmed = (input ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            error = "安装目录名不能为空。";
            return false;
        }

        if (trimmed.IndexOfAny(Separators) >= 0)
        {
            error = "安装目录名不能包含路径分隔符。";
            return false;
        }

        if (trimmed is "." or "..")
        {
            error = "安装目录名不能是 . 或 ..。";
            return false;
        }

        if (Path.IsPathRooted(trimmed))
        {
            error = "安装目录名不能是绝对路径。";
            return false;
        }

        return TryValidateSegment(trimmed, out error);
    }

    private static bool TryValidateSegment(string segment, out string error)
    {
        error = string.Empty;

        if (segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            error = $"名称包含非法字符：{segment}";
            return false;
        }

        // Windows 会静默去掉结尾的空格与点，这类名字最终仍落在保留名上。
        if (segment.EndsWith(' ') || segment.EndsWith('.'))
        {
            error = $"名称不能以空格或点结尾：{segment}";
            return false;
        }

        if (IsReservedName(segment))
        {
            error = $"Windows 保留名不能用作文件名：{segment}";
            return false;
        }

        return true;
    }

    /// <summary>
    /// 保留名判定按 Windows 的真实规则：去掉结尾的空格与点，再看第一段
    /// （<c>CON.1.2.exe</c> 与 <c>NUL .exe</c> 同样是保留名）。
    /// </summary>
    private static bool IsReservedName(string segment)
    {
        var stem = segment.TrimEnd(' ', '.').Split('.')[0].TrimEnd(' ', '.');
        return ReservedNames.Any(r => string.Equals(r, stem, StringComparison.OrdinalIgnoreCase));
    }
}
