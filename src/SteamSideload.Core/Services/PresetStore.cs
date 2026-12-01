using System.Text.Encodings.Web;
using System.Text.Json;

using SteamSideload.Core.Models;

namespace SteamSideload.Core.Services;

public interface IPresetStore
{
    string SettingsFilePath { get; }
    AppSettings Load();
    void Save(AppSettings settings);
}

/// <summary>
/// <c>settings.json</c> 的读写。写入走"临时文件 + 替换"，避免断电/崩溃留下半截 JSON；
/// 读取失败时把坏文件改名保留并回落为空设置，让用户至少能打开程序。
/// </summary>
public sealed class PresetStore : IPresetStore
{
    private const string FileName = "settings.json";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        // 中文不转义成 \uXXXX，用户可以直接手改配置文件。
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true,
    };

    private readonly string _directory;
    private readonly ILogSink? _log;

    /// <param name="baseDirectory">
    /// 配置目录；默认 <c>&lt;程序目录&gt;\config</c>，随程序走，便于整个文件夹拷走。
    /// </param>
    /// <param name="log">可选日志出口，用于记录损坏回退与旧配置迁移。</param>
    public PresetStore(string? baseDirectory = null, ILogSink? log = null)
    {
        var useDefault = string.IsNullOrWhiteSpace(baseDirectory);
        _directory = useDefault ? DefaultDirectory() : baseDirectory!;
        _log = log;

        if (useDefault)
            TryMigrateLegacySettings(_directory, _log);
    }

    public string SettingsFilePath => Path.Combine(_directory, FileName);

    /// <summary>配置目录（<c>config</c>）的完整路径，供界面提示"配置存在哪"。</summary>
    public string SettingsDirectory => _directory;

    /// <summary>
    /// 旧版本把配置放在 <c>%LOCALAPPDATA%\SteamSideload</c>。新位置没有配置时复制一份过去，
    /// 之后以程序目录为准；旧文件保留不动，避免用户在两个位置之间反复丢数据。
    /// </summary>
    internal static void TryMigrateLegacySettings(string targetDirectory, ILogSink? log) =>
        TryMigrateLegacySettings(targetDirectory, LegacySettingsPath(), log);

    internal static string LegacySettingsPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SteamSideload",
        FileName);

    /// <param name="legacyPath">旧配置完整路径；单独开参便于测试。</param>
    internal static void TryMigrateLegacySettings(string targetDirectory, string legacyPath, ILogSink? log)
    {
        try
        {
            var targetPath = Path.Combine(targetDirectory, FileName);
            if (File.Exists(targetPath) || !File.Exists(legacyPath))
                return;

            Directory.CreateDirectory(targetDirectory);
            File.Copy(legacyPath, targetPath);
            log?.Info($"已把旧配置迁移到程序目录：{targetPath}");
        }
        catch (Exception ex)
        {
            // 迁移失败不该阻止启动：用户还能在新位置重新配置一遍。
            log?.Warn($"旧配置迁移失败：{ex.Message}");
        }
    }

    public AppSettings Load()
    {
        if (!File.Exists(SettingsFilePath))
            return new AppSettings();

        try
        {
            var json = File.ReadAllText(SettingsFilePath);
            return JsonSerializer.Deserialize<AppSettings>(json, Options) ?? new AppSettings();
        }
        catch (Exception ex)
        {
            var backup = $"{SettingsFilePath}.corrupt-{DateTime.Now:yyyyMMddHHmmss}";
            try
            {
                File.Move(SettingsFilePath, backup, overwrite: true);
            }
            catch
            {
                // 改名失败也要继续返回空设置，否则用户完全打不开程序。
            }

            _log?.Error($"配置文件无法解析，已备份为 {backup}：{ex.Message}");
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        try
        {
            Directory.CreateDirectory(_directory);

            var json = JsonSerializer.Serialize(settings, Options);
            var tempPath = SettingsFilePath + ".tmp";
            File.WriteAllText(tempPath, json, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            if (File.Exists(SettingsFilePath))
                File.Replace(tempPath, SettingsFilePath, destinationBackupFileName: null);
            else
                File.Move(tempPath, SettingsFilePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 典型场景：程序装在 Program Files 且未提权。必须给出可操作的提示，不能让保存"静默成功"。
            throw new IOException(
                $"无法写入配置目录：{_directory}\n\n请把程序放到可写目录（例如 D 盘的普通文件夹）后重试。\n\n{ex.Message}", ex);
        }
    }

    private static string DefaultDirectory() =>
        Path.Combine(AppContext.BaseDirectory, "config");
}
