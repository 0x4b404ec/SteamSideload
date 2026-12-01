namespace SteamSideload.Core.Services;

/// <summary>
/// 日志出口。Core 只负责产出日志，界面与文件由实现方决定。
/// </summary>
public interface ILogSink
{
    void Info(string message);
    void Warn(string message);
    void Error(string message);
}
