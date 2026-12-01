using System.Text.RegularExpressions;

namespace SteamSideload.Core.Services;

public sealed record SteamAccount(string AccountId, string SteamId64, string LocalConfigPath);

/// <summary>
/// 从 Steam 的 <c>userdata</c> 目录识别本机登录过的账号。
/// 目录名是 32 位 AccountID，SteamID64 = 76561197960287930 + AccountID。
/// </summary>
public static class SteamUserData
{
    // SteamID64 = 76561197960265728 + AccountID（AccountID 就是 userdata 下的目录名）。
    private const long SteamId64Base = 76561197960265728;

    public static string? ToAccountId(string? steamId64)
    {
        if (!long.TryParse((steamId64 ?? "").Trim(), out var id64) || id64 <= SteamId64Base)
            return null;

        return (id64 - SteamId64Base).ToString();
    }

    public static string ToSteamId64(string accountId) =>
        long.TryParse(accountId, out var id) ? (SteamId64Base + id).ToString() : "";

    /// <summary>列出本机所有带 localconfig.vdf 的账号。</summary>
    public static IReadOnlyList<SteamAccount> FindAccounts(string? steamInstallPath)
    {
        var results = new List<SteamAccount>();
        if (string.IsNullOrWhiteSpace(steamInstallPath))
            return results;

        var userDataRoot = Path.Combine(steamInstallPath, "userdata");
        if (!Directory.Exists(userDataRoot))
            return results;

        foreach (var dir in Directory.GetDirectories(userDataRoot))
        {
            var accountId = Path.GetFileName(dir);
            if (!long.TryParse(accountId, out _))
                continue;

            var configPath = Path.Combine(dir, "config", "localconfig.vdf");
            if (File.Exists(configPath))
                results.Add(new SteamAccount(accountId, ToSteamId64(accountId), configPath));
        }

        return results;
    }

    /// <summary>
    /// 找该 SteamID64 对应的账号；找不到就退回"本机唯一账号"，多个账号时返回 null
    /// （调用方需要让用户选，不能猜）。
    /// </summary>
    public static SteamAccount? FindAccount(string? steamInstallPath, string? steamId64)
    {
        var accounts = FindAccounts(steamInstallPath);
        if (accounts.Count == 0)
            return null;

        var expected = ToAccountId(steamId64);
        if (expected != null)
        {
            var match = accounts.FirstOrDefault(a => a.AccountId == expected);
            if (match != null)
                return match;
        }

        return accounts.Count == 1 ? accounts[0] : null;
    }
}
