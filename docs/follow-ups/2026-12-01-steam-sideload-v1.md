# Steam Sideload v1 遗留问题清单

- 日期：2026-12-01
- 来源：`docs/plans/2026-12-01-steam-sideload-v1.md` 执行后的整分支代码审查
- 处理原则：Critical / Important 已修复并配回归测试；下列 Minor 与"需真机验证"项**按计划不修**，保留为已知问题。

## 一、需真机验证（阻塞正式发布，不阻塞自用）

1. `StateFlags=4` 时 Steam 库显示「开始游戏」还是「安装」。若为「安装」，改成 `1026`。
2. `AutoUpdateBehavior=1` + `LastUpdated=0` 是否触发 Steam 校验/下载。
3. 写入 ACF 后不重启 Steam 是否刷新。
4. 0 字节占位文件 + 启动选项是否真的拉起真实客户端。

验证方法见 `docs/acceptance/2026-12-01-v1-acceptance.md` §5。

## 二、Minor（审查提出，本次不修）

| # | 问题 | 位置 | 影响 |
|---|---|---|---|
| M2 | 设置页不校验 Steam 安装路径是否存在（库路径已校验） | `SettingsViewModel.Validate` | 生成时会拦住，只是设置页反馈滞后 |
| M2b | `IsValidLibrary` 只验 `steamapps` 存在，不验库是否登记在 `libraryfolders.vdf` | `SteamLocator.IsValidLibrary` | 手填残留目录会「生成成功」但 Steam 看不见 |
| M3 | 覆盖确认框没显示备份目标路径 | `CustomManifestViewModel.GenerateAsync` | 用户确认时不知道旧文件会存到哪 |
| M4 | 「另存为」后不重算脏状态；「新建/删除预设」不脏检查就丢弃表单 | `CustomManifestViewModel` | 极端操作顺序下可能丢未保存输入 |
| M5 | 切页后日志不再自动滚到底；每行日志都 `BeginInvoke` | `CustomManifestView.xaml.cs` | 长会话日志区变慢 |
| M6 | 备份清理失败会让整次生成报错；排序依赖文件 mtime 而非文件名时间戳 | `AppManifestWriter.PurgeOldBackups` | ACF 已写成却提示失败，重试多产备份 |
| M7 | AppID 冲突检测是字符串精确比较，`03513350` 不匹配 `3513350` | `CustomManifestViewModel` | 可能写出重复条目 |
| M9 | UI 冒烟测试只证明 XAML 可加载，不能发现绑定错误（WPF 绑定失败不抛异常） | `UiSmokeTests` | 回归靠人眼，不靠测试 |
| M10 | `AppDomain.UnhandledException` 可能从非 UI 线程写 `ObservableCollection`；日志行数无上限 | `App.xaml.cs` / `LogSink` | 崩溃路径可能二次异常；长会话内存缓慢增长 |
| M10b | UI 线程异常后 `e.Handled = true` 继续运行 | `App.xaml.cs` | 状态可能已损坏 |

## 三、文档漂移（不影响行为）

- 设计文档 §5.1 列出的 `Dark.xaml`/`Light.xaml`/`MainResourceDictionary.xaml`、`NavigationService`、`PresetValidator`、`SteamDbInfo` 未落地。
- `LibraryInfo` 设计为 3 个参数，实现为 2 个（`RootPath`、`SteamAppsPath`）。
- 解决方案文件实际为 `SteamSideload.slnx`（SDK 10 默认格式）。
- 计划中 `IDialogService.Confirm` 的 `primaryText`/`closeText` 语义已在修复 I8 时真正生效。
