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
        var invalidChars = Path.GetInvalidFileNameChars();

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

            if (segment.IndexOfAny(invalidChars) >= 0)
            {
                error = $"路径片段包含非法字符：{segment}";
                return false;
            }

            var baseName = Path.GetFileNameWithoutExtension(segment);
            if (ReservedNames.Any(r => string.Equals(r, baseName, StringComparison.OrdinalIgnoreCase)))
            {
                error = $"Windows 保留名不能用作文件名：{segment}";
                return false;
            }
        }

        var last = segments[^1];
        if (!last.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            segments[^1] = last + ".exe";

        exeRelPath = Path.Combine(segments);
        return true;
    }
}
