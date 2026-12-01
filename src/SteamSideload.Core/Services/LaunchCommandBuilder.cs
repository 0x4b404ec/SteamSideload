namespace SteamSideload.Core.Services;

/// <summary>
/// 生成 Steam「启动选项」文本。Steam 会用该文本替换可执行文件，因此真实程序路径必须
/// 整体加引号（路径常含空格与中文），<c>%command%</c> 必须保留在末尾。
/// </summary>
public static class LaunchCommandBuilder
{
    /// <summary>
    /// 例：<c>"D:\Game\game.exe" -krqlv=uhd %command%</c>。
    /// <paramref name="arguments"/> 为空或空白时省略；<paramref name="executablePath"/> 为空白时抛异常。
    /// </summary>
    public static string Build(string executablePath, string? arguments)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);

        // 资源管理器「复制为路径」会带引号；直接拼接会变成 ""path""，Steam 找不到文件。
        var path = executablePath.Trim().Trim('"');
        if (path.Length == 0)
            throw new ArgumentException("可执行文件路径不能为空。", nameof(executablePath));
        if (path.Contains('"'))
            throw new ArgumentException("路径中不能包含引号。", nameof(executablePath));

        var trimmedArgs = arguments?.Trim();
        return string.IsNullOrEmpty(trimmedArgs)
            ? $"\"{path}\" %command%"
            : $"\"{path}\" {trimmedArgs} %command%";
    }
}
