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

    /// <param name="baseDirectory">配置目录；默认 <c>%LOCALAPPDATA%\SteamSideload</c>。</param>
    /// <param name="log">可选日志出口，用于记录损坏回退。</param>
    public PresetStore(string? baseDirectory = null, ILogSink? log = null)
    {
        _directory = string.IsNullOrWhiteSpace(baseDirectory) ? DefaultDirectory() : baseDirectory;
        _log = log;
    }

    public string SettingsFilePath => Path.Combine(_directory, FileName);

    /// <summary>exe 同目录已存在 <c>settings.json</c> 即视为便携模式。</summary>
    public static bool IsPortable(string baseDirectory) =>
        !string.IsNullOrWhiteSpace(baseDirectory) && File.Exists(Path.Combine(baseDirectory, FileName));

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

        Directory.CreateDirectory(_directory);

        var json = JsonSerializer.Serialize(settings, Options);
        var tempPath = SettingsFilePath + ".tmp";
        File.WriteAllText(tempPath, json, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        if (File.Exists(SettingsFilePath))
            File.Replace(tempPath, SettingsFilePath, destinationBackupFileName: null);
        else
            File.Move(tempPath, SettingsFilePath);
    }

    private static string DefaultDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SteamSideload");
}
