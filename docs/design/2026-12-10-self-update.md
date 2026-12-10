# 应用内更新（重启更新）设计

> 2026-12-10。目标：把「发现新版本 → 打开网页手动下载解压」改成「确认 → 自动下载 → 校验 → 重启完成更新」。
> 前置：`docs/design/steam-sideload-v1.md` 的「关于」区块与侧栏更新入口已经实现。

## 1. 为什么不是热更

.NET 程序集一旦加载就被进程锁住，运行中无法覆盖 `SteamSideload.exe` / `*.dll`。真要热更换代码只能把功能拆成插件走可回收的 `AssemblyLoadContext`，与这个体量不匹配。

**结论：只做重启更新**——下载、校验、解压到暂存区，退出主程序，由暂存区里的**新版本自己**完成文件替换并重启。

## 2. 关键设计：让新版本当更新器

不额外引入更新器项目，也不生成 `.cmd`：

1. 下载 zip → 校验 → 解压到 `%TEMP%\SteamSideload-update-{guid}\`
2. 主程序退出前启动 **暂存区里的新 exe**：`{staging}\SteamSideload.exe --apply-update {targetDir} {pid}`
3. 这个新 exe 在 `App.OnStartup` 里识别开关，**不**创建窗口，只做：等旧进程退出 → 备份 → 覆盖 → 启动 `{targetDir}\SteamSideload.exe` → 自己退出

为什么可行：更新器跑在 `%TEMP%`，目标目录里没有任何文件被它锁住；新 exe 的运行时需求与旧版完全一致（同一份构建产物），不需要额外携带运行时，也不需要 .cmd 脚本或独立更新器项目。

## 3. 包的选择与校验

- **按安装形态选包**：目标目录存在 `SteamSideload.dll` → 框架依赖包（约 3 MB）；单文件自包含安装只有 exe → 自包含包（约 66 MB）
- 文件名严格按版本拼：`SteamSideload-{version}-win-x64.zip` / `...-selfcontained.zip`
- **校验**：CI 额外产出 `<zip>.sha256`（裸十六进制），下载后比对，不匹配就中止且不落任何文件
- 没有 `.sha256` 的版本（v0.1.1 及更早）→ 明确提示"该版本未提供校验文件，请手动下载"，**不静默放行**
- 解压用 `System.IO.Compression` 而不是资源管理器，因此解压出的文件不携带 Mark-of-the-Web，不会触发 SmartScreen

## 4. 替换的安全边界

- 只覆盖暂存区里存在的文件；`config\`、`logs\`、`.update\`、`.update-backup\` 一律跳过 → 用户配置与日志不受影响
- 覆盖前把将被覆盖的文件备份到 `{targetDir}\.update-backup\`；任何一步抛异常就用备份回滚
- 回滚失败时保留备份目录并在日志里写明路径，交给用户手工恢复
- 目标目录不可写（装在 `Program Files`）→ 覆盖前失败，提示"请把程序放到可写目录"

## 5. 交互

| 场景 | 行为 |
|---|---|
| 点「检查更新」发现新版本 | 弹窗问「立即更新？」；确认后才下载 |
| 下载中 | 进度条 + 百分比，按钮禁用，可取消 |
| 下载/校验失败 | 一行错误说明，按钮恢复可用 |
| 有未保存的表单改动 | **先提示保存或放弃**，用户取消则整次更新中止 |
| 校验通过 | 自动退出、替换、重启，不需要用户再点 |

## 6. 改动面

| 位置 | 改动 |
|---|---|
| `Core/Models/UpdateCheckResult.cs` | 增加 `Assets`（名称/下载地址/大小） |
| `Core/Models/UpdatePackage.cs` | 新增：安装形态 + 选中的包与校验文件 |
| `Core/Services/UpdateChecker.cs` | 解析 `assets[]` |
| `Core/Services/UpdatePackageSelector.cs` | 新增：按版本与形态精确选包 |
| `Core/Services/UpdateDownloader.cs` | 新增：带进度的下载 + sha256 校验 |
| `App/Infrastructure/UpdateApplyCommand.cs` | 新增：`--apply-update` 的等待/备份/覆盖/重启 |
| `App/Infrastructure/UpdateInstaller.cs` | 新增：下载 → 校验 → 解压 → 拉起更新器 |
| `App/App.xaml.cs` | 启动最前面识别 `--apply-update`，不建窗口 |
| `App/ViewModels/SettingsViewModel.About.cs` | 进度状态与安装命令；未保存改动由外部回调决定 |
| `MainWindow.xaml.cs` | 提供"能否重启"的回调（检查 dirty → 提示保存） |
| `.github/workflows/release.yml` | 为两个 zip 各生成一份 `.sha256` 一并上传 |

## 7. 明确不做

- 增量/差分更新（自包含包每次 66 MB，后续若要再评估）
- 后台静默预下载
- 更新失败后的自动重试（用户可再点一次）
