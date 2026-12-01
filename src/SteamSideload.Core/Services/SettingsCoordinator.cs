using SteamSideload.Core.Models;

namespace SteamSideload.Core.Services;

/// <summary>
/// 全局设置（Steam 路径、默认库、SteamID64）的单一真源。
/// 设置页与自定义页共享同一个 <see cref="Current"/> 实例，任何一侧保存都会通知另一侧，
/// 否则"在设置页填好却要重启程序才生效"（评审 C1）和"保存预设时把全局项写回旧值"（C2）。
/// </summary>
public sealed class SettingsCoordinator
{
    private readonly IPresetStore _store;

    public SettingsCoordinator(IPresetStore store)
    {
        _store = store;
        Current = store.Load();
    }

    /// <summary>内存中的最新设置。调用方直接改字段后调用 <see cref="Save"/>。</summary>
    public AppSettings Current { get; private set; }

    /// <summary>配置文件的实际路径，界面上告诉用户"配置存在哪"。</summary>
    public string StoragePath => _store.SettingsFilePath;

    /// <summary>保存成功后触发，订阅方应重新读取 <see cref="Current"/> 并刷新自身状态。</summary>
    public event EventHandler? Changed;

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        _store.Save(settings);
        Current = settings;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
