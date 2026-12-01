using SteamSideload.Core.Services;

namespace SteamSideload.Core.Tests.TestSupport;

/// <summary>
/// 记录日志调用的假实现，供断言"是否告警/报错"。
/// </summary>
public sealed class FakeLogSink : ILogSink
{
    public List<string> Infos { get; } = new();
    public List<string> Warnings { get; } = new();
    public List<string> Errors { get; } = new();

    public void Info(string message) => Infos.Add(message);
    public void Warn(string message) => Warnings.Add(message);
    public void Error(string message) => Errors.Add(message);
}
