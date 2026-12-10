# Steam Sideload v1 验收记录

- 日期：2026-12-01
- 版本：v0.1.0（提交见 `git log`）
- 环境：Windows 11（26100）、.NET SDK 10.0.404、运行时 .NET 8.0.34 / 10.0.15
- 本机 Steam：`D:\Program Files (x86)\Steam`（1 个库）

> 结论先行：**代码层全部通过（81 个自动化测试全绿，发布产物可运行，Steam 探测成功）**；
> **ACF 在真 Steam 中的行为（库内状态、是否触发校验、是否必须重启）尚未验证** ——
> 这几项需要向用户真实库写入文件并重启 Steam，属于本工作区之外的副作用，留待用户在场时执行。
> 在此之前，ACF 模板的 `StateFlags=4` 与 `AutoUpdateBehavior=1` 属于 **provisional**。

## 1. 自动化测试

| 测试工程 | 用例数 | 结果 |
|---|---|---|
| `SteamSideload.Core.Tests` | 164 | 全绿 |
| `SteamSideload.App.Tests` | 96 | 全绿 |
| 合计 | 260 | 全绿 |

命令：`dotnet test`（解决方案根目录）。

覆盖的关键行为：

- ACF 全文逐字段值、`\` 转义为 `\\`、CRLF 换行、空字段抛 `ArgumentException`
- 占位文件名：绝对路径 / `..` 穿越 / 非法字符 / Windows 保留名（`CON`、`NUL`、`COM1`）全部拒绝；`Sub/Launcher` 自动补 `.exe`
- 占位文件：目录与子目录创建、**已存在文件不覆盖**（内容与时间戳不变）、越界路径抛异常
- ACF 写入：新写 / 覆盖备份 / 禁用覆盖时抛异常 / 备份保留 5 份 / 目标被占用时不改动原文件 / 缺 `steamapps` 抛异常
- 启动命令：带参数、不带参数、中文与空格路径
- Steam 探测：`libraryfolders.vdf` 解析（含中文路径与 `\\` 转义）、垃圾输入返回空、库有效性判定、**本机真实探测**（`D:\Program Files (x86)\Steam`）
- 库扫描：读取 AppID 与名称、损坏清单跳过并告警、目录不存在返回空
- 预设持久化：往返序列化、缺文件返回空、损坏文件备份改名、便携模式判定、无 BOM
- SteamDB 客户端：字段映射、缺 `launch` 时返回空串、错误状态/非 JSON/超时均返回 null
- 日志：时间戳与级别、写盘、按天轮转与旧文件清理
- 生成编排：Steam 运行中阻断、AppID 冲突确认、库路径无效阻断、预设库覆盖生效、占位名留空回落到 `<显示名>.exe`
- 表单：预设 CRUD、脏切换确认、字段级校验、错误只在字段被碰过后显示
- 视图：`SettingsPage` / `CustomManifestPage` 在 STA 线程 + 真实 `App.xaml`（WPF UI 主题字典）下可正常构造（XAML 资源与控件解析错误会直接失败；绑定路径错误不会）

## 2. 发布产物

由 `.github/workflows/release.yml` 在推 `v*` tag 时构建；`v0.1.0` 首次发布已跑通（Actions 全绿，Release 由 `gh release create` 创建）：

| 资产 | 大小 | 说明 |
|---|---|---|
| `SteamSideload-0.1.0-win-x64.zip` | 2.93 MB | 框架依赖（解压 8 个文件 7.01 MB），需 .NET 8 Desktop Runtime |
| `SteamSideload-0.1.0-win-x64-selfcontained.zip` | 65.94 MB | 自包含单文件 `SteamSideload.exe`，解压即用 |

- 两个包都实测可启动：窗口标题「Steam 侧载助手」，进程稳定不退出，`<exe>\config` 与 `<exe>\logs` 正确创建

后续 `v0.1.1`（同日，内容为「关于」区块、侧栏更新入口、MIT 许可证）：Actions 全绿，`SteamSideload-0.1.1-win-x64.zip` 2.97 MB / `-selfcontained.zip` 65.98 MB；从 Release 下载后实测 exe 的 `ProductVersion` 为 `0.1.1+f693cc0…`、双击可启动、侧栏显示 `v0.1.1 · .NET 8`；`/releases/latest` 已指向 v0.1.1（应用内检查更新据此判断）。

`v0.1.3`（2026-12-10，应用内自动更新）：首次带 `.sha256` 资产。下载 `SteamSideload-0.1.3-win-x64.zip` 实测 `Get-FileHash` 与发布的哈希**完全一致**（`f1d89e11…`），解压后 exe 版本 `0.1.3+da5b9bb…`。注意：v0.1.0～v0.1.2 的客户端不含更新代码，需手动更新一次；自 v0.1.3 起才可用应用内更新。

## 3. 手工验证（真实运行）

| 项目 | 结果 | 证据 |
|---|---|---|
| 程序启动无异常 | 通过 | 进程存活 4s+，窗口标题正确 |
| WPF UI 主题渲染（Mica + NavigationView） | 通过 | 窗口截图：FluentWindow 标题栏、导航选中态、InfoBar 警告条正常 |
| 设置页渲染 | 部分 | 页面构造冒烟测试通过；UI 自动化无法驱动 NavigationView 选中项，未截图 |
| 侧栏：manifest 列表 / 加号 / 左下角设置 / 版本号 | 通过 | 截图：顶部「我的游戏 + 加号」、列表含默认与自建项、`设置` 在左下、底部 `v0.1.0 · .NET 8` |
| AppID 单字段自动带出（DepotID/显示名/BuildID/Manifest） | 单测通过，未点测 | `Fetch_FillsFieldsFromAppIdOnly` 等 6 个用例；真实网络由 `api.steamcmd.net` 在开发期验证过结构 |
| 滚轮滚动（页面内不再套 ScrollViewer） | 通过 | 向窗口发送 4 次 `WM_MOUSEWHEEL` 后截图：内容整体上移、右侧滚动条出现 |
| 弹窗外观（FluentWindow + 标题栏 + Mica） | 通过 | 渲染截图：深色背景、自带标题栏与关闭按钮；另有结构断言（类型/背景/标题栏/内容行） |
| 配置位置改为程序目录 `config\` | 通过 | 实跑后生成 `…\bin\Debug\net8.0-windows\config\settings.json`，日志记录"已把旧配置迁移到程序目录" |
| 全部自有文件都在程序目录 | 通过 | 实跑与发布版均在程序目录下生成 `config\settings.json` 与 `logs\app-yyyyMMdd.log`；Steam 库内的 ACF/占位/备份按设计留在 Steam 库 |
| 配置目录不可写时的提示 | 单测通过 | `Save_ExplainsWhenDirectoryIsNotWritable`（Core）与 `ConfigStorageFailureTests`（App，只提示一次） |
| SteamDB 数据本地缓存 | 通过 | 实跑：填入 AppID 3513350 后生成 `config\steamdb-cache.json`（537 B，含 BuildId/Depot/DownloadBytes），日志记录"已更新本地缓存" |
| ACF 与服务器对齐（TargetBuildID / BytesToDownload） | 单测通过 | `Build_AlignsTargetBuildIdAndDownloadBytesWithServer`、`Update_RefreshesExistingAcfWithServerBuildIdAndBytes` |
| 「更新」刷新已生成的 ACF | 单测通过 | `Update_RefreshesExistingAcfWithServerBuildIdAndBytes`（备份+覆盖）、`Update_SkipsAcfRefreshWhenNotGeneratedYet` |
| 打开 manifest 自动补全缓存数据 | 通过 | 实跑截图：仅填了 AppID 的预设，打开后 DepotID/显示名/Manifest/安装目录名/候选全部自动带出，且未覆盖手填的 BuildID |
| 打开 manifest 自动核对并提示更新 | 通过 | 实跑：日志 `发现更新：BuildID 111 → 26726998`，界面出现「发现更新」InfoBar + 立即更新/忽略 |
| 游戏图标下载与侧栏显示（AppID 4162040 / 绝区零） | 通过 | 实跑：`config\icons\4162040-ff5f5a2e.jpg`（1208 B），侧栏该项显示游戏图标；URL 规则 `shared.fastly.steamstatic.com/community_assets/images/apps/{appid}/{clienticon}.jpg` |
| 单列布局（右栏引导/日志已移除） | 通过 | 截图：表单铺满宽度，「三步完成」与「运行日志」卡片不再显示 |
| 错误时右下角图标提示 | 通过 | 故意写坏 `settings.json` 启动：右下角出现红色 bug 图标 + 计数 1（截图）；无错误时为隐藏 |
| 点击图标打开日志窗口 | 未点测 | 日志窗口构造已由 UI 冒烟测试覆盖；本机自动化被安全策略拦截（合成鼠标事件被拒、UIA Invoke 对 Wpf.Ui 按钮无效），需人工点一下确认 |
| 单实例 | 通过 | 实跑：第二个进程 3 秒内退出，进程数保持 1；另有 `SingleInstanceGuardTests` 覆盖互斥量与激活通知 |
| 错误图标移到侧栏底部 | 通过 | 截图：红色「bug 1」位于「设置」上方、版本号之上 |
| 顶部商店头图横幅 | 通过（布局）/ 受限（取图） | 截图确认：宽度撑满内容区、高度按 460×215 比例等比缩放（960 宽 → 约 448px 高），测试图的两个色块完整可见、无裁切；本机访问 `store_item_assets` 当前 5xx，已加 2 次重试且不永久失败 |
| 写入 Steam 启动选项 | 单测通过，未在真实 localconfig 上执行 | 11 个 Core 用例（替换/插入/新建块/转义/括号平衡/缺 apps 报错/账号换算与匹配）+ 4 个 App 用例（成功写入、Steam 运行中取消、账号找不到、SteamID 自动校正） |
| SteamID64 自动校正 | 单测通过 | `Detect_AutoCorrectsSteamIdFromLocalAccount`；换算基数已按实测校正：`SteamID64 = 76561197960265728 + AccountID`（示例值已脱敏：76561197972611406 ↔ userdata\12345678） |
| 切换标签不串数据 | 单测通过 | `RefreshForPreset_DoesNotFlagUpdateForPresetWithoutStoredBuild`、`RefreshForPreset_ClearsPendingLeftFromPreviousPreset`、`RefreshForPreset_DiscardsResultWhenPresetChangedDuringCheck`（核对中切走标签会丢弃结果，不写 LastFetchedAt） |
| 目标库统一走设置 | 单测通过 | `TargetLibraryPolicyTests`：旧预设的目标库值在打开时被清空、`ResolvedLibraryPath` 等于设置里的路径、且不会因此被判定为"未保存改动" |
| 设置页「关于」区块 | 通过 | 截图：图标 + 名称 + `版本 v0.1.0（Beta）` + 版权、分隔线、检查更新按钮、三个蓝色链接、底部 InfoBar |
| 检查更新（GitHub Releases API） | 通过 | 实测 `api.github.com/repos/0x4b404ec/SteamSideload/releases/latest` 返回 `tag_name: v0.1.0` 与两个资产；Core 侧 24 个用例覆盖版本比较/404/非 2xx/坏 JSON/超时，App 侧 8 个用例覆盖四种结局的文案与"查不到 ≠ 已最新" |
| 侧栏「可更新」入口 | 通过 | 截图：版本号上方出现蓝色 `⬇ v0.1.0 可更新`；点击后跳到设置页、滚到「关于」并显示蓝色引导语 `检测到新版本 v0.1.0，点右侧「检查更新」查看详情并下载。`（临时把当前版本改成 0.0.9 触发，验证后已还原） |
| 游戏信息区两个外链按钮 | 通过 | 截图：`更新` 左侧多了两个图标按钮（数据库 / 地球），无 AppID 时禁用；实跑后 `config\steamdb-cache.json` 里出现 `"Homepage": "https://zenless.hoyoverse.com/"`，证明 `extended.homepage` 已贯通到本地；地址规则 10 个用例覆盖（含 `file:` / 无协议 / `javascript:` 一律拒绝并回落到 extended 页） |
| 应用内自动更新（下载 → 校验 → 替换 → 重启） | 通过（端到端实跑） | 把 Debug 输出复制成"旧安装"，用暂存区的新版本执行 `--apply-update`：退出码 0、新文件已覆盖、`config\settings.json` 与 `logs\app.log` 原样保留、`.update-backup` 留有备份、`logs\update.log` 记录全过程。单测另覆盖挑包（框架依赖/自包含精确匹配）、sha256 解析与比对、下载进度、以及"无校验文件绝不安装" |
| 空表单不显示满屏红字 | 通过 | 截图（首版曾全部标红，已修正） |
| Steam 环境自动探测 | 通过 | 日志：`已探测到 Steam：D:\Program Files (x86)\Steam（1 个库）` |
| 日志落盘 | 通过 | `%LOCALAPPDATA%\SteamSideload\logs\app-20261201.log`，中文正常无乱码 |
| SteamDB 接口可用性 | 部分 | 开发期用 curl 实测 `api.steamcmd.net/v1/info/3513350` 返回 buildid 与 manifest；应用内 UI 路径未点测 |

## 4. 独立代码审查与修复（2026-12-01）

一个独立子代理完成整分支审查，提出 3 个 Critical、8 个 Important、10 个 Minor。已全部修复 Critical 与 Important（每项先写失败测试再修），Minor 记录在 `docs/follow-ups/2026-12-01-steam-sideload-v1.md` 不修。

| 级别 | 问题 | 修复 |
|---|---|---|
| C1 | 设置页保存后自定义页拿不到新值，「生成」永久灰着 | 引入 `SettingsCoordinator` 作为全局设置单一真源，变更即时广播；设置页校验库路径含 `steamapps` |
| C2 | 保存预设时把设置页刚保存的全局项写回旧值 | 保存改为在协调器最新设置上合并预设字段 |
| C3 | SteamDB 缺可执行名时占位名永久判红，填了正确值也不许生成 | 只在占位名为空时提示，填了合法值即解除 |
| I1 | ACF 只转义路径，显示名里的引号/反斜杠会写坏文件 | 所有字符串字段统一转义；显示名限 100 字符 |
| I2 | 先写 ACF 后建占位，失败会留下坏条目 | 顺序反转：先建目录/占位，再写 ACF |
| I3 | ACF 直接覆盖写，中途失败会截断 | 改临时文件 + `File.Replace` |
| I4 | 安装目录名不挡 `..`/保留名，可把文件写到库根目录 | 新增 `TryValidateDirectoryName`，边界改为相对 `steamapps\common` |
| I5 | 缺全局配置只有灰按钮，无提示 | 顶部提示条 + 「去设置」跳转；生成成功后引导卡打勾 |
| I6 | 全角数字能通过校验，生成 Steam 不认的文件名 | 统一改用 ASCII 数字判定（AppID/DepotID/BuildID/Manifest/SteamID64） |
| I7 | 路径自带引号时启动命令变成双重引号 | 生成前剥离外层引号，内层引号报错提示 |
| I8 | 破坏性确认框默认按钮是「确定」，回车即覆盖 | 自定义确认框，按钮文案生效，默认焦点在「取消」 |

修复后测试从 82 增至 112，全绿。

## 5. 待验证（需真实 Steam 库写入 + 重启 Steam）

| # | 项目 | 为什么没做 | 验证方法 |
|---|---|---|---|
| 1 | 库中显示「开始游戏」还是「安装」 | 需要写入用户真实库并重启 Steam | 生成鸣潮条目 → 重启 Steam → 看按钮文案；若为「安装」，把 `StateFlags` 改为 `1026` 并重测 |
| 2 | `AutoUpdateBehavior=1` + `LastUpdated=0` 是否触发校验/下载 | 同上，且可能触发大流量下载 | 生成后观察库里是否出现「更新/校验」 |
| 3 | 不重启 Steam 是否刷新 | 同上 | 生成后不重启，看库内是否出现条目 |
| 4 | 0 字节占位 + 启动选项是否拉起真实 exe | 需要真实启动游戏 | 粘贴启动命令后点「开始游戏」，确认进程是真实客户端 |

补充：第 4 项在参考实现（WutheringWavesSteamHelper v3.0.0）中已被大量用户验证可行，属低风险；第 1–3 项不同 Steam 版本行为可能不同，必须以实测为准。

**待办**：以上四项验证完成后，把结论回填到 `docs/design/steam-sideload-v1.md` §8，并把本文件对应行的「待验证」改为「通过/失败 + 现象」。
