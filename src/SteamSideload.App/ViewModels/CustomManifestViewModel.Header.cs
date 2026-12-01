using CommunityToolkit.Mvvm.ComponentModel;

namespace SteamSideload.App.ViewModels;

/// <summary>
/// 头图相关逻辑单独放一个 partial 文件：主文件聚焦表单与生成流程。
/// </summary>
public sealed partial class CustomManifestViewModel
{
    /// <summary>商店头图本地路径；为空时界面不显示横幅。</summary>
    [ObservableProperty] private string? _headerImagePath;

    /// <summary>
    /// 取当前 AppID + 语言的商店头图：优先用已有本地文件，没有才下载。
    /// 没有缓存数据、没有头图、下载失败都返回 null。
    /// </summary>
    internal async Task<string?> GetHeaderImagePathAsync()
    {
        var app = AppId.Trim();
        if (app.Length == 0)
            return null;

        var lookup = _cache.TryGet(app)?.Lookup;
        var relative = lookup?.HeaderImageFor(Language) ?? "";
        if (relative.Length == 0)
            return null;

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            return await _icons.EnsureHeaderAsync(app, relative, timeout.Token);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>当前预设里存的目标库（可能来自旧版本配置）。</summary>
    private string? SettingsPresetTargetLibrary() => SelectedPreset?.Model.TargetLibraryPath;

    /// <summary>后台刷新头图；切换 manifest、更新数据后调用。</summary>
    internal void RefreshHeaderImage() => _ = RefreshHeaderImageAsync();

    /// <summary>
    /// 切换 manifest 时的完整刷新：清掉上一个条目遗留的"发现更新"提示 → 刷新头图 → 后台核对。
    /// 本预设还没填过 BuildID/Manifest 时不提示更新（生成前本来就要补，提示只会制造噪音）。
    /// </summary>
    internal async Task RefreshForPresetAsync()
    {
        // 目标库统一走设置页：清掉旧配置里按 manifest 覆盖的值，避免生成时写到别的库。
        var legacyTarget = SelectedPreset?.Model.TargetLibraryPath ?? "";
        if (legacyTarget.Length > 0 || !string.IsNullOrEmpty(TargetLibraryPath))
        {
            // 先改模型再改表单，最后重算脏状态，避免中间态被当成"未保存改动"。
            if (SelectedPreset != null)
                SelectedPreset.Model.TargetLibraryPath = "";

            TargetLibraryPath = "";
            Recalculate();
        }

        var appIdAtStart = AppId.Trim();
        var hadStoredBuild = !string.IsNullOrWhiteSpace(BuildId);
        var hadStoredManifest = !string.IsNullOrWhiteSpace(Manifest);

        // 提示是"这个 manifest 有更新"，不能跟着标签走。
        HasPendingUpdate = false;
        PendingUpdateText = "";

        RefreshHeaderImage();
        await CheckForUpdatesAsync();

        // 核对期间又切了标签：本次结果属于上一个 manifest，直接丢弃
        if (!string.Equals(AppId.Trim(), appIdAtStart, StringComparison.Ordinal))
        {
            HasPendingUpdate = false;
            PendingUpdateText = "";
            LastFetchedAt = null;
            return;
        }

        if (!hadStoredBuild || !hadStoredManifest)
        {
            HasPendingUpdate = false;
            PendingUpdateText = "";
        }
    }

    private async Task RefreshHeaderImageAsync()
    {
        // 先清空：换到没有头图的 manifest 时横幅要立即消失，而不是挂着上一个游戏的图。
        HeaderImagePath = null;
        HeaderImagePath = await GetHeaderImagePathAsync();
    }
}
