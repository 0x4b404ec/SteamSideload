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

        var trimmedArgs = arguments?.Trim();
        return string.IsNullOrEmpty(trimmedArgs)
            ? $"\"{executablePath.Trim()}\" %command%"
            : $"\"{executablePath.Trim()}\" {trimmedArgs} %command%";
    }
}
