# Steam Sideload v1 设计文档

- 状态：v0.1.0 已实现；真机 ACF 行为验证待执行（见 `docs/acceptance/2026-12-01-v1-acceptance.md`）
- 日期：2026-12-01
- 目标读者：实现者（本人/后续协作者）
- 参考实现：`iRyougi/WutheringWavesSteamHelper` v3.0.0（MIT），只借鉴行为与 ACF 字段，不复制代码

## 1. 背景与目标

国服游戏（鸣潮、部分腾讯/网易客户端游戏等）不上架 Steam，但玩家仍希望在 Steam 库里统一管理：启动、计时、好友状态、Steam 覆盖层。Steam 的机制允许把一个"本地已安装"的游戏登记进库——只需在 `steamapps` 下放一个 `appmanifest_<AppID>.acf`，并在 `common` 下放一个 Steam 期望的可执行文件占位。真正的游戏通过 Steam 启动选项 `"<真实exe>" %command%` 拉起。

本工具把这个过程做成图形界面：填参数 → 生成 ACF 与占位文件 → 复制启动命令 → 用户粘进 Steam。

**成功标准**：普通玩家拿到 exe，5 步以内让国服游戏出现在 Steam 库里并且能从 Steam 启动成功，全程不需要手工编辑任何文件。

## 2. 范围

**v1 做**

- 自定义 Manifest 表单：AppID / DepotID / 显示名称 / 安装目录名 / 语言 / 真实游戏 exe / 启动参数 / Steam 占位文件名 / BuildID / Manifest
- 预设管理：新建、另存为、重命名、删除、切换时脏检查
- 从 `api.steamcmd.net` 一键填充 AppID/DepotID 对应的名称、安装目录、占位文件名、BuildID、Manifest
- 生成 `appmanifest_<AppID>.acf` + 占位可执行文件（支持子目录占位），覆盖前自动备份
- 复制启动命令 `"<exe>" <参数> %command%` 到剪贴板
- 设置页：Steam 安装路径、默认库路径、SteamID64
- 本次会话日志区 + 落盘日志文件

**v1 不做（明确记录，避免实现时膨胀）**

- 写入 `userdata\<SteamID>\config\localconfig.vdf` 的 LaunchOptions（风险高于收益，v2 再评估）
- 从 steamdb.info 网页抓取（仅用公开 API）
- 多语言界面、自动更新、安装包（v1 用便携目录分发）
- Steam 库内已有游戏的"校验/修复"、批量导入、mod 管理
- 修改游戏本体文件、注入 DLL、绕过反作弊

## 3. 核心概念

| 概念 | 含义 |
|---|---|
| 占位可执行文件 | `common\<安装目录名>\<占位文件名>` 下的空文件。Steam 靠它判断"已安装"，实际不会被执行 |
| 真实游戏 exe | 用户本机已安装的游戏主程序，写进启动选项，Steam 启动时替换掉占位文件 |
| 库路径 | 含 `steamapps` 子目录的 Steam 库根目录，ACF 写在其 `steamapps` 下 |

## 4. 用户流程

```
安装/解压 exe
   ↓
① 设置页：确认 Steam 安装路径、默认库路径、SteamID64（首次自动探测）
   ↓
② 自定义页：填 AppID / DepotID →「从 SteamDB 获取」自动带出名称、安装目录、占位名、BuildID、Manifest
   ↓
③ 选真实游戏 exe（可选：启动器 exe、启动参数）
   ↓
④「生成配置」→ 预览清单确认 → 写 ACF + 占位文件（成功提示需重启 Steam）
   ↓
⑤「复制启动命令」→ Steam 库右键游戏 → 属性 → 启动选项 → 粘贴
   ↓
重启 Steam → 库里出现并「开始游戏」
```

第 ⑤ 步不可省略，界面必须用引导卡持续提示，不能只在日志里说一次。

## 5. 架构

### 5.1 工程结构

```
E:\MAIN\Custom\SteamSideload\
├─ SteamSideload.sln
├─ Directory.Build.props                 # 统一 TFM / LangVersion / Nullable / 版本号
├─ docs\
│  └─ design\steam-sideload-v1.md        # 本文档
├─ src\
│  ├─ SteamSideload.Core\                # net8.0-windows 类库，零 UI 依赖
│  │  ├─ Models\  CustomManifestPreset, AppSettings, AcfRequest, SteamDbInfo, DepotInfo
│  │  ├─ Services\  AcfContentBuilder, AppManifestWriter, PlaceholderService,
│  │  │              SteamLocator, SteamDbClient, LaunchCommandBuilder,
│  │  │              PresetStore, SteamProcessGuard, LibraryScanner, LogSink
│  │  └─ Validation\ PlaceholderNameValidator, PresetValidator
│  └─ SteamSideload.App\                 # net8.0-windows, WPF
│     ├─ App.xaml(.cs), MainWindow.xaml(.cs)
│     ├─ Views\     CustomManifestView, SettingsView
│     ├─ ViewModels\ CustomManifestViewModel, SettingsViewModel, PresetItemViewModel
│     ├─ Themes\    Dark.xaml, Light.xaml, Typography.xaml, MainResourceDictionary.xaml
│     └─ Infrastructure\ DialogService, FilePickerService, ClipboardService, NavigationService
└─ tests\
   └─ SteamSideload.Core.Tests\          # xunit
```

### 5.2 依赖

| 工程 | 包 |
|---|---|
| Core | `Microsoft.Win32.Registry`（注册表探测）。其余用 BCL：`System.Text.Json`、`System.Net.Http` |
| App | `CommunityToolkit.Mvvm` 8.x、`WPF-UI` 4.3.0（FluentWindow / NavigationView / 主题令牌） |
| Tests | `xunit`、`Microsoft.NET.Test.Sdk`、`xunit.runner.visualstudio` |

不引入 DI 容器：服务在 `App.OnStartup` 里手工组装并传给 ViewModel，规模不支撑容器。

### 5.3 分层约束

- `Core` 不引用 WPF、不弹窗、不读写剪贴板；所有 IO 结果以返回值/异常表达。
- `Views` 只做布局与数据绑定，无业务判断。
- ViewModel 通过注入的 `IDialogService` / `IClipboardService` / `IFilePickerService` 与外界交互，保证可测。

## 6. 数据模型

### 6.1 预设

```csharp
public sealed class CustomManifestPreset
{
    public string Name { get; set; } = "默认";
    public string AppId { get; set; } = "";
    public string DepotId { get; set; } = "";
    public string BuildId { get; set; } = "";
    public string Manifest { get; set; } = "";
    public string GameDisplayName { get; set; } = "";
    public string InstallDir { get; set; } = "";
    public string GameExecutablePath { get; set; } = "";    // 真实游戏 exe，进启动命令
    public string LauncherExecutablePath { get; set; } = ""; // 旧字段：界面已移除，仅为兼容旧配置保留
    public string LaunchArguments { get; set; } = "";        // 可选，-krqlv=uhd 之类
    public string PlaceholderFileName { get; set; } = "";    // 相对 common\<安装目录名>
    public string Language { get; set; } = "schinese";
    public string TargetLibraryPath { get; set; } = "";      // 旧字段：界面已移除，统一用设置的默认库
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.Now;
}
```

时间字段用于后续排序与"最近使用"，v1 只写入不展示。

### 6.2 设置

```csharp
public sealed class AppSettings
{
    public int SchemaVersion { get; set; } = 1;
    public string SteamInstallPath { get; set; } = "";
    public string DefaultLibraryPath { get; set; } = "";
    public string SteamId64 { get; set; } = "";
    public string CurrentPresetName { get; set; } = "";
    public List<CustomManifestPreset> Presets { get; set; } = new();
}
```

### 6.3 存储

- 位置：`<程序目录>\config\settings.json`（随程序走，整个文件夹可整体拷贝）
- SteamDB 缓存：`<程序目录>\config\steamdb-cache.json`，按 AppID 存最近一次抓取结果与时间；写入同样走临时文件 + 替换，损坏则备份改名并当空缓存
- 游戏图标：`<程序目录>\config\icons\{appId}-{clienticon 前 8 位}.jpg`，来自
  `https://shared.fastly.steamstatic.com/community_assets/images/apps/{appid}/{clienticon}.jpg`；
  文件名带哈希，Steam 换图会自动下新文件；取不到时回退默认图标，同一 AppID 不重复重试
- 商店头图：`<程序目录>\config\images\{appId}-{header_image 哈希前 8 位}{扩展名}`，来自
  `https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/{appid}/{header_image[语言]}`
  （`header_image` 的键是语言，按 manifest 的 `Language` 取，缺省回落到 english）；CDN 5xx 会重试 2 次，且不记永久失败
- 旧位置迁移：首次启动时若新位置没有配置且 `%LOCALAPPDATA%\SteamSideload\settings.json` 存在，复制一份过去（旧文件保留）
- 写入方式：先写 `settings.json.tmp` → `File.Replace`（带 `.bak`），避免半截文件
- 写入失败（目录只读/无权限）：抛出带"请把程序放到可写目录"的 `IOException`，界面弹可操作提示，不静默失败
- 序列化：`System.Text.Json`，`JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }`（中文不转义，便于用户手改）
- 加载失败（损坏/无权限）：备份坏文件为 `settings.json.corrupt-<时间戳>`，回落到空白设置并写日志，不弹异常

## 7. 接口契约

```csharp
// ---------- Models ----------
public sealed record AcfRequest(
    string AppId, string DepotId,
    string DisplayName, string InstallDir,
    string BuildId, string Manifest,
    string Language, string SteamExePath, string LastOwner);

public sealed record DepotInfo(
    string AppName, string InstallDir, string DefaultExecutable,
    string BuildId, string Manifest);

// ---------- 纯函数：ACF 文本 ----------
public static class AcfContentBuilder
{
    /// <summary>生成 ACF 全文。字段顺序固定、CRLF、UTF-8 无 BOM 由写入方处理。</summary>
    public static string Build(AcfRequest request);
}

// ---------- 占位文件 ----------
public sealed record PlaceholderOutcome(
    string GameDirPath, string ExePath, bool DirCreated, bool ExeCreated);

public static class PlaceholderService
{
    /// <summary>确保目录与占位文件存在；已存在的文件绝不覆盖。exeRelPath 允许 "Sub\Launcher.exe"。</summary>
    public static PlaceholderOutcome Ensure(string libraryPath, string installDir, string exeRelPath);
}

// ---------- ACF 写入 ----------
public sealed record WriteOptions(bool BackupExisting, bool OverwriteExisting);

public sealed record WriteOutcome(
    string AcfPath, string? BackupPath, bool Overwritten, PlaceholderOutcome Placeholder);

public interface IAppManifestWriter
{
    /// <summary>
    /// 写 ACF + 占位文件。前置条件由调用方保证（Steam 已退出、冲突已确认）。
    /// 覆盖时若 BackupExisting=true 先复制 .bak，失败则抛出且不改动原文件。
    /// </summary>
    WriteOutcome Write(AcfRequest request, string libraryPath,
                       string placeholderRelPath, WriteOptions options);
}

// ---------- Steam 环境 ----------
public sealed record SteamEnvironment(
    string? SteamInstallPath, string SteamExePath,
    IReadOnlyList<LibraryInfo> Libraries);

public sealed record LibraryInfo(string RootPath, string SteamAppsPath, bool HasManifestFolder);

public interface ISteamLocator
{
    /// <summary>读注册表 + libraryfolders.vdf；探测失败返回空路径而非抛异常。</summary>
    SteamEnvironment Detect();
}

public interface ILibraryScanner
{
    /// <summary>列出库中已有 appmanifest_*.acf 的 AppID 与名称，用于冲突检查。</summary>
    IReadOnlyList<InstalledApp> Scan(string steamAppsPath);
}

public sealed record InstalledApp(string AppId, string Name, string AcfPath);
// Scan 实现：文件名取 appmanifest_(?<id>\d+)\.acf，名称从文件内首个 "name"\s+"(.*)" 取值；
// 读取失败的文件跳过并写 WARN 日志，不中断扫描。

public interface ISteamProcessGuard
{
    /// <summary>steam.exe 是否在运行。用于生成前阻断，避免 ACF 被 Steam 回写覆盖。</summary>
    bool IsSteamRunning();
}

// ---------- SteamDB ----------
public interface ISteamDbClient
{
    /// <summary>
    /// GET https://api.steamcmd.net/v1/info/{appId}，UA: SteamSideload/1.0，超时 10s。
    /// 取 common.name、config.installdir、config.launch[0].executable、
    /// depots.branches.public.buildid、depots.{depotId}.manifests.public.gid。
    /// status!=success、HTTP 异常、字段缺失均返回 null，不抛异常。
    /// </summary>
    Task<DepotInfo?> FetchAsync(string appId, string depotId, CancellationToken ct);
}

// ---------- 校验 ----------
public static class PlaceholderNameValidator
{
    /// <summary>
    /// 分段校验：拒绝绝对路径、空段、"."、".."、非法文件名字符；
    /// 不以 .exe 结尾时返回补齐后的值。合法时 ExeRelPath 为规范化结果。
    /// </summary>
    public static bool TryNormalize(string input, out string exeRelPath, out string error);
}

// ---------- 启动命令 ----------
public static class LaunchCommandBuilder
{
    /// <summary>"D:\Game\game.exe" -arg %command%；参数为空时省略。</summary>
    public static string Build(string executablePath, string? arguments);
}

// ---------- 预设持久化 ----------
public interface IPresetStore
{
    AppSettings Load();
    void Save(AppSettings settings);
    string SettingsFilePath { get; }
}
```

## 8. ACF 模板

固定模板，只有 `<...>` 处替换；`LauncherPath` 中的 `\` 转义为 `\\`。

```
"AppState"
{
	"appid"		"<AppId>"
	"universe"		"1"
	"LauncherPath"		"<Steam>\steam.exe"
	"name"		"<DisplayName>"
	"StateFlags"		"4"
	"installdir"		"<InstallDir>"
	"LastUpdated"		"0"
	"LastPlayed"		"0"
	"SizeOnDisk"		"0"
	"StagingSize"		"0"
	"buildid"		"<BuildId>"
	"LastOwner"		"<SteamId64>"
	"DownloadType"		"1"
	"UpdateResult"		"0"
	"BytesToDownload"		"0"
	"BytesDownloaded"		"0"
	"BytesToStage"		"0"
	"BytesStaged"		"0"
	"TargetBuildID"		"0"
	"AutoUpdateBehavior"		"1"
	"AllowOtherDownloadsWhileRunning"		"0"
	"ScheduledAutoUpdate"		"0"
	"InstalledDepots"
	{
		"<DepotId>"
		{
			"manifest"		"<Manifest>"
			"size"		"0"
		}
	}
	"SharedDepots"
	{
		"228989"		"228980"
	}
	"UserConfig"
	{
		"language"		"<Language>"
	}
	"MountedConfig"
	{
		"language"		"<Language>"
	}
}
```

字段理由（只记反直觉项）：

- `StateFlags=4`：位掩码"已完全安装"。若实测库里显示"安装"而非"开始游戏"，改为 `1026`（`4|1024`）。
- `AutoUpdateBehavior=1`：允许自动更新。因为 `LastUpdated=0` 且文件不全，Steam 可能触发校验，实测后决定是否需改为 `0`。
- `SharedDepots`：Steamworks 公共运行库（228980），国服客户端常依赖 VC 运行库；对本机已有运行库的场景无副作用。
- `SizeOnDisk=0`：库里显示 0 B。填真实大小会导致 Steam 认为文件缺失而校验，保持 0。
- `TargetBuildID` 与 `buildid` 一致、`BytesToDownload` 取所选 depot 的 manifest `download` 体积：与服务器对齐；`BytesDownloaded` 必须与 `BytesToDownload` 等值，否则 Steam 会认为"需下载但一个字节都没下"，可能触发下载/校验。

## 9. 生成流程

首次启动且 `Presets` 为空时，自动建一个名为「默认」的空预设并选中（不落盘，首次保存时才写）。

```
Generate()
 ├─ 1 校验表单（§10）→ 失败：字段红字 + 返回
 ├─ 2 解析目标库（统一用设置页的 DefaultLibraryPath）→ 不存在：提示重选
 ├─ 3 环境检查
 │    ├─ Steam 运行中 → 阻断，提供「我已退出 Steam，继续」
 │    └─ AppID 已在库 → 显示已有名称 + 覆盖确认（默认取消）
 ├─ 4 ACF 已存在 → 覆盖确认 + 显示备份目标路径
 ├─ 5 预览清单（文件路径 / 目录 / 备份目标 / 占位名）→ 用户确认
 ├─ 6 备份 → 写 ACF → 建目录与占位 → 逐项写日志
 └─ 7 成功：勾选引导卡第 ① 步，提示重启 Steam
```

任一步失败：中止后续步骤、保留已完成部分并说明（例如 ACF 写成功但占位创建失败 → 明确告知"ACF 已写入，占位文件失败：原因"），不静默回滚。

## 10. 校验规则

| 字段 | 规则 | 失败提示位置 |
|---|---|---|
| AppID | 非空、纯 ASCII 数字（全角数字不算，否则会生成 Steam 不认的文件名） | 字段下方红字 |
| DepotID | 非空、纯 ASCII 数字 | 字段下方红字 |
| 显示名称 | 非空、≤100 字符 | 字段下方红字 |
| 安装目录名 | 非空、单段目录名、无 `\ / : * ? " < > |`、非绝对路径、非 `.`/`..`、非 Windows 保留名 | 字段下方红字 |
| 占位文件名 | 见下；留空则用 `<DisplayName>.exe` 并在提示里标红该默认值不可靠 | 字段下方红字 |
| BuildID | 非空、纯 ASCII 数字 | 字段下方红字 |
| Manifest | 非空、纯 ASCII 数字（gid 为 19 位整数） | 字段下方红字 |
| 真实游戏 exe | 非空；不存在时允许继续但要求确认 | 确认弹窗 |
| 库路径 | 目录存在且含 `steamapps` | 顶部 InfoBar |
| SteamID64 | 17 位数字 | 顶部 InfoBar |

**占位文件名校验**（分段校验，允许子目录）：

1. `Path.IsPathRooted` 为真 → 拒绝（绝对路径）
2. 按 `/` `\` 分段，任一段为空、`.`、`..` → 拒绝（目录穿越）
3. 任一段含 `Path.GetInvalidFileNameChars()` → 拒绝
4. 任一段去掉扩展名后是 Windows 保留名（`CON`/`PRN`/`AUX`/`NUL`/`COM1`-`COM9`/`LPT1`-`LPT9`，不区分大小写）→ 拒绝（否则 `File.Create` 抛异常）
5. 不以 `.exe` 结尾 → 自动补 `.exe`（不报错）

安装目录名同样适用第 1–4 条（不含第 5 条）。

## 11. UI

单窗口，`ui:FluentWindow` + `ui:NavigationView`，跟随系统深浅色（`SystemThemeWatcher`），Win11 使用 Mica 背景。侧栏不是固定页签：顶部是 manifest 列表（首次启动自动建一个，标题行右侧「+」新建），左下角固定「设置」，最底部显示版本号。页面实例通过 `INavigationViewPageProvider` 复用，切预设不重建表单。卡片与文字颜色全部取 WPF UI 主题令牌（`DynamicResource`），不写死颜色。

实现偏差（2026-12-01，经审查与实测后调整）：自定义页改为左右两栏（左表单、右引导+日志），因为日志放在长表单底部不可用；字段错误分"完整校验"与"仅显示用户碰过的字段"两份，避免空表单满屏红字。

再次调整（同日，用户要求）：去掉右栏的「三步完成」与「运行日志」卡片，表单改为单列、**铺满内容区宽度（不设 MaxWidth，右侧不留白）**。日志改为**错误驱动**：本次会话出现 ERROR 时在侧栏底部（设置上方）显示红色 bug 图标 + 错误条数，点击弹出非模态日志窗口（可清空，清空同时把错误计数归零）；无错误时不显示任何日志入口。「复制命令后还需粘贴到启动选项」的提示保留为操作区下方一行小字。切换 manifest 时内容滚动回顶部（否则焦点自动滚动会让头图只露半截）。

再有调整（同日）：内容顶部加**商店头图横幅**（宽度撑满、高度按图片比例等比缩放，`Stretch=Uniform`，不做裁切，按 manifest 语言取 `header_image`）；程序改为**单实例**，重复启动会把已运行窗口拉到前台后退出。

关于区块（同日，用户要求）：设置页底部加「关于」卡片——图标 + 名称 + `版本 v0.1.0（Beta）` + 版权（名称与版权取自程序集特性，改品牌只改 `Directory.Build.props`）、分隔线、检查更新、帮助文档 / 源代码 / 问题反馈三个链接、底部一条"SteamDB 与图片 CDN 可能需要代理"的 InfoBar。更新检查走 GitHub Releases API，四种结局分开措辞：**404 等查不到的情况明确报"无法检查更新"，绝不显示成"已是最新"**（私有仓库的匿名请求就是 404，这一条是刻意保留的行为边界）。

侧栏更新入口（同日）：启动时静默查一次更新，发现新版本才在左下角版本号上方显示 `⬇ vX.Y.Z 可更新`；点击不直接下载，而是**跳到设置页的「关于」、把卡片滚进视野并显示一行引导**，由用户自己点「检查更新」看详情。有无更新由 `UpdateCoordinator` 统一持有，侧栏与设置页共用同一个结论，避免两处各自检查后互相矛盾。

游戏信息外链（同日）：`更新` 左侧加两个图标按钮——「在 SteamDB 查看」（`https://steamdb.info/app/{appid}/`）与「打开官网」。官网取自 SteamDB 的 `extended.homepage`（实测 4162040 → `https://zenless.hoyoverse.com/`），已随 `AppLookup` 一起进本地缓存；取不到或不是合法 http(s) 时回落到 `{appid}/extended/`，保证按钮永远有去处。AppID 为空时两个按钮禁用。

### 11.1 自定义页（自上而下）

1. 顶部引导卡（3 步，当前步骤高亮，生成成功后自动前进）
2. 顶部 InfoBar：全局配置缺失时显示
3. 预设卡片：下拉 + 新建 / 另存为 / 重命名 / 删除；下拉项显示名称
4. 游戏标识卡片：AppID、DepotID、显示名称、安装目录名、语言（下拉：`schinese / tchinese / english / japanese / koreana`，默认 `schinese`）
5. 可执行文件卡片：真实 exe（浏览/清除）、启动参数、Steam 占位文件名
6. BuildID / Manifest 卡片：获取按钮 + 两个输入框
7. 目标库：统一使用设置页的路径（旧版本的按 manifest 覆盖值会在打开时清空）
8. 操作区：生成配置（主按钮）/ 复制启动命令 / 写入 Steam 启动选项
9. 日志卡片：等宽字体、自动滚到底、清空按钮

### 11.2 设置页

- Steam 安装路径（自动探测 + 浏览）
- 默认库路径（从 `ISteamLocator.Detect()` 的 `Libraries` 列出候选下拉选择；探测为空时允许手工浏览并校验含 `steamapps`）
- SteamID64（可留空，生成时提示必填）

### 11.3 交互细节
- 切换预设时若当前表单有未保存改动 → 弹"放弃改动并切换 / 取消"，取消则回滚下拉选中项（用 `_suppressSelectionChanged` 守卫避免重入）。
- 生成按钮可用性由校验结果驱动，而不是点了才报错。
- SteamDB 填充规则：覆盖已有值的字段前先弹确认（"将覆盖已填写的 AppID/名称等字段"）；`config.launch[0].executable` 缺失时不清空占位名，只标红提示需手填。
- 打开 manifest：先用本地缓存补全**空字段**（不覆盖手填值），补进去的值同时写回该预设，避免误报"未保存改动"。
- 打开 manifest 的同时后台核对一次 SteamDB：只更新缓存与"发现更新"提示，不改表单；BuildID / Manifest 与当前值不同时显示 InfoBar（含「立即更新 / 忽略」）。自动核对失败静默，仅在日志留痕。
- 页面新增按钮「写入 Steam 启动选项」（2026-12-01）：写 `localconfig.vdf` 的 `LaunchOptions`，免去手动粘贴。约束：Steam 必须已完全退出（运行中写在退出时会被覆盖）；只做外科手术式文本修改，写前备份、写后回读校验、失败自动还原；写前弹确认并显示将改哪个文件。实现见 `LaunchOptionsStore` / `SteamUserData`。
- 设置页「自动探测」顺带校正 SteamID64：本机唯一账号直接填；多账号且当前值对不上时列出候选，不猜。
- 长操作（SteamDB 拉取）期间按钮禁用并显示"正在获取…"。

## 12. 日志与异常

- `LogSink`：内存 `ObservableCollection<string>`（UI 绑定），同时追加到 `<程序目录>\logs\app-yyyyMMdd.log`（按天，保留 7 天）。
- 全局兜底：`AppDomain.UnhandledException` + `DispatcherUnhandledException` → 写 `crash-yyyyMMdd-HHmmss.log` 并弹一次错误框，不重复弹。
- 日志格式：`[HH:mm:ss] [级别] 消息`，级别 `INFO/WARN/ERROR`。

## 13. 风险与边界

| 风险 | 处理 |
|---|---|
| Steam 运行中写入被回写覆盖 | 生成前检测进程并默认阻断 |
| 覆盖已有 ACF 无法恢复 | 写前备份，保留最近 5 份 |
| AppID 冲突误伤已装游戏 | 扫描库内 ACF 并二次确认 |
| 占位文件路径穿越 | 分段校验 + `Path.Combine` 后检查仍在目标目录下 |
| 写错库路径导致 Steam 校验/下载 | 写入前校验 `steamapps` 存在；提示"不要在 Steam 中验证/更新该游戏" |
| 第三方 API 不可用 | 超时 10s、失败降级为手动填写 |
| 法律与合规 | 仅修改本机 Steam 客户端数据文件，不分发游戏内容、不绕过 DRM；README 写明免责声明与"请支持正版" |

## 14. 测试策略

**单测（Core，xunit）**

| 对象 | 用例 |
|---|---|
| `AcfContentBuilder` | 逐字段值；反斜杠转义；空参数抛 `ArgumentException`；输出含 CRLF 且以 `}` 结束 |
| `PlaceholderNameValidator` | 绝对路径、`..`、非法字符、`Sub/Launcher.exe` 合法、自动补 `.exe` |
| `PlaceholderService` | 目录不存在时创建；已存在文件不覆盖（内容与时间戳不变）；子目录占位 |
| `AppManifestWriter` | 覆盖时产生备份；备份失败不改原文件；无覆盖时不留 `.bak` |
| `PresetStore` | 往返序列化；损坏文件回落并备份；便携模式判定 |
| `LaunchCommandBuilder` | 带参数 / 不带参数 / 路径含空格 |
| `SteamDbClient` | 用 `HttpMessageHandler` 桩测：成功解析、`status!=success`、字段缺失、超时 |

**手测清单（真机，Windows 11 + Steam）**

1. 首次启动：三项探测有值或提示缺失。
2. 输入鸣潮 `3513350 / 3513351` → 获取 → 五项自动填充正确。
3. 生成 → 重启 Steam → 库中出现条目且显示"开始游戏"。
4. 粘贴启动命令 → 点击启动 → 游戏真实拉起。
5. Steam 运行中生成 → 被阻断，强制继续后能生成（验证提示文案合理）。
6. 覆盖场景 → 生成 `.bak`，覆盖后内容为新值。
7. 占位文件已存在 → 跳过且日志说明。
8. 占位名填 `Sub/Launcher.exe` → 子目录被创建。

**待实测确认（结果回填本文件 §8）**

- `StateFlags=4` 在库里显示"开始游戏"还是"安装"。
- `AutoUpdateBehavior=1` + `LastUpdated=0` 是否触发 Steam 校验下载。
- 写入后不重启 Steam 是否刷新（界面/进程重启的差异）。

> 2026-12-01 状态：以上三项**尚未验证**。代码与发布产物已通过全部自动化测试，但真机 ACF 行为需要写入用户真实 Steam 库并重启 Steam，留待用户在场时执行。在此之前 §8 的 `StateFlags`、`AutoUpdateBehavior` 属 provisional 值。

## 15. 命名与分发

- 仓库/解决方案/命名空间：`SteamSideload`
- 界面标题：「Steam 侧载助手」；副标题：「国服游戏入库工具」
- 程序文件名：`SteamSideload.exe`
- 图标：`assets/icon-source.png`（手绘兔子原图）+ `assets/app.ico`（多尺寸，由 `tools/IconBuilder` 生成）+
  `assets/app-titlebar.png`（标题栏 16px）；
  ≥48px 用完整画面，≤32px 裁到"耳朵 + 脸"，16/24 再收紧，保证小尺寸可辨
- 分发：GitHub Actions 在 tag `v*` 时自动构建并发布两个包——框架依赖（约 3 MB zip，需 .NET 8 Desktop Runtime）与自包含单文件（约 71 MB，解压即用）；安装包（Inno Setup）留 v2

## 16. 后续版本（记录，不实现）

1. 写入 `localconfig.vdf` 的 LaunchOptions（带备份 + 回读校验，需 Steam 退出）
2. 安装包（Inno Setup）；单文件/自包含发布与 CI 自动发版已在 v1 完成
3. 预设导入导出、批量导入常见国服游戏模板
4. 直接调用 Steam 协议 `steam://` 打开属性页
5. 深色/浅色跟随系统主题
