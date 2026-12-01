using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using SteamSideload.Core.Services;

namespace SteamSideload.App.ViewModels;

/// <summary>
/// 启动选项写入单独放一个 partial 文件（主文件聚焦表单与生成流程）。
/// 写的是 Steam 的 localconfig.vdf，属于用户配置，所以要求：Steam 已退出、落点明确、
/// 先弹确认、写前备份、写后回读校验。
/// </summary>
public sealed partial class CustomManifestViewModel
{
    /// <summary>
    /// 把「"真实exe" 参数 %command%」直接写进 Steam 的启动选项，
    /// 用户在 Steam 里就不用再手动粘贴。
    /// </summary>
    [RelayCommand]
    private Task WriteLaunchOptionsAsync()
    {
        var appId = AppId.Trim();
        if (!IsAsciiDigits(appId))
        {
            _dialogs.Info("缺少 AppID", "请先填写有效的 AppID。");
            return Task.CompletedTask;
        }

        var executable = GameExecutablePath.Trim();
        if (string.IsNullOrWhiteSpace(executable))
        {
            _dialogs.Info("缺少可执行文件", "请先选择真实游戏 exe（不是占位文件）。");
            return Task.CompletedTask;
        }

        if (_steamGuard.IsSteamRunning()
            && !_dialogs.Confirm("Steam 正在运行",
                "Steam 运行期间修改 localconfig.vdf 会被它在退出时覆盖，导致写入无效。\n\n建议完全退出 Steam 后再写。",
                "我已退出 Steam，继续", "取消"))
        {
            LogWarn("[启动选项] Steam 正在运行，用户取消");
            return Task.CompletedTask;
        }

        var account = SteamUserData.FindAccount(_settings.SteamInstallPath, _settings.SteamId64);
        if (account == null)
        {
            LogWarn($"[启动选项] 无法定位账号（SteamID64={_settings.SteamId64}）");
            _dialogs.Info("无法定位 Steam 账号",
                "没有找到本机账号的 userdata 目录，或本机有多个账号无法确定。\n\n请到设置页点「自动探测」校正 SteamID64 后重试。");
            return Task.CompletedTask;
        }

        var command = LaunchCommandBuilder.Build(executable, LaunchArguments);

        if (!_dialogs.Confirm("写入 Steam 启动选项？",
                $"将修改 Steam 配置文件：\n{account.LocalConfigPath}\n\n启动选项：\n{command}\n\n原文件会先备份，写入后会回读校验；失败自动还原。",
                "写入", "取消"))
            return Task.CompletedTask;

        try
        {
            var result = new LaunchOptionsStore(_log).Write(account.LocalConfigPath, appId, command);
            LogInfo($"[启动选项] 已写入 {result.ConfigPath}（备份：{result.BackupPath}）");
            _dialogs.Info("写入成功",
                $"启动选项已写入 Steam 配置。\n\n重启 Steam 后生效。\n\n原文件备份：\n{result.BackupPath}");
        }
        catch (Exception ex)
        {
            LogError($"[启动选项] 写入失败：{ex.Message}");
            _dialogs.Info("写入失败", ex.Message);
        }

        return Task.CompletedTask;
    }
}
