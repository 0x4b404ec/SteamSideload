# Steam 侧载助手（SteamSideload）

把非 Steam 渠道安装的国服游戏登记进 Steam 库：在 Steam 里统一启动、计时、显示好友状态，并用 Steam 覆盖层。

原理是生成 `steamapps\appmanifest_<AppID>.acf` 和一个占位可执行文件，再用 Steam 的「启动选项」把启动目标替换成你本机的真实客户端。工具只读写本机 Steam 数据文件，不分发游戏内容、不修改游戏本体、不绕过 DRM。

- 状态：v0.1.0（可自用/内测）；ACF 模板的真机验证项见 `docs/acceptance/2026-12-01-v1-acceptance.md`
- 设计与计划：`docs/design/steam-sideload-v1.md`、`docs/plans/2026-12-01-steam-sideload-v1.md`

## 用它能做什么

- **只用填 AppID**：输入 AppID 后自动带出 DepotID（主内容 depot，可换候选）、显示名、BuildID、Manifest，并补全安装目录名与占位文件名
- **SteamDB 数据本地缓存**：抓到的数据存到 `config\steamdb-cache.json`，断网也能用；「更新」按钮强制重新抓取并覆盖缓存
- **侧栏显示游戏图标**：从 Steam 社区素材 CDN 取 `common.clienticon`，缓存在 `config\icons\`；取不到时回退到默认图标
- **顶部商店头图**：按 manifest 语言取 SteamDB 的 `header_image`，缓存在 `config\images\`，显示在内容顶部；没有就隐藏
- **单实例**：重复启动会把已运行的窗口拉到前台，不会开第二个进程
- **打开即用、有更新会提示**：打开 manifest 时先用缓存补全空字段，同时后台核对一次 SteamDB；BuildID / Manifest 有变化就提示「发现更新」，点「立即更新」应用并重写 ACF（不会静默覆盖手填值）
- **更新会同步 ACF**：如果该 AppID 的 ACF 已生成，更新数据后自动重写（带备份），`TargetBuildID` / `BytesToDownload` 与服务器对齐
- **侧栏即 manifest 列表**：每个 manifest 是侧栏一项，首次启动自动建一个；「+」一键新建，名字自动编号
- **设置固定在左下角**，底部显示版本号
- **多预设**：重命名 / 删除，切换时提示未保存改动；每条预设可单独指定目标 Steam 库
- **安全生成**：Steam 运行中阻断、AppID 冲突检测、覆盖前自动备份（保留最近 5 份）、生成前预览写入清单
- **复制启动命令**：`"<真实exe>" <参数> %command%` 一键进剪贴板
- **直接写入 Steam 启动选项**：点一下就把同一段命令写进 `localconfig.vdf`，不用再去 Steam 属性页粘贴（需先完全退出 Steam；写前备份、写后回读校验、失败自动还原）
- **打开游戏启动器**：国服客户端通常要先跑启动器更新
- **错误提示与日志**：出错时右下角出现红色错误图标（带条数），点开查看本次会话完整日志；日志同时按天落盘

## 五步用起来

1. **设置**（左下角）：确认 Steam 安装路径、默认库路径、SteamID64（点「自动探测」通常能自动填好）
2. **填 AppID**：输入后失焦即自动获取，DepotID / 显示名 / BuildID / Manifest 自动填好
3. **选真实 exe**：选游戏客户端主程序（例如 `Client-Win64-Shipping.exe`），不是启动器
4. **生成配置**：确认预览清单 → 写入 ACF 与占位文件
5. **接上启动命令**：点「复制启动命令」→ Steam 库右键游戏 → 属性 → 启动选项 → 粘贴 → **重启 Steam**

> 第 5 步不能省。只生成 ACF 时，Steam 会去启动占位文件而不是游戏本体。

## 系统要求

- Windows 10 1809+ / Windows 11，x64
- .NET 8 Desktop Runtime（框架依赖发布）。也可自行改成自包含发布，代价是体积从约 1 MB 涨到 60 MB+
- 已安装 Steam 客户端，且目标游戏的国服客户端已装好
- **程序需要放在可写目录**（配置写在 `<程序目录>\config\settings.json`；装在 `Program Files` 下且不提权会保存失败）

## 配置文件与日志

程序产生的所有文件都在自身目录（整个文件夹拷走即可带走全部状态）：

```
SteamSideload\
├─ SteamSideload.exe
├─ config\settings.json         ← 全局设置 + 所有 manifest（首次保存时创建）
├─ config\steamdb-cache.json    ← SteamDB 抓取结果的本地缓存（按 AppID）
├─ config\icons\                ← 游戏图标（{AppID}-{hash前8位}.jpg）
└─ logs\app-yyyyMMdd.log        ← 按天日志，保留 7 天
```

- 旧版本在 `%LOCALAPPDATA%\SteamSideload\settings.json` 的配置，会在首次启动时自动复制到 `config\` 一次（旧文件保留）
- 旧日志不会迁移，需要的话手动拷到 `logs\` 即可
- 写入 Steam 库的文件（`appmanifest_*.acf`、占位 exe、`.bak` 备份）属于生成结果，仍按 Steam 库位置存放，不会进程序目录

## 常见问题

**生成时提示「Steam 正在运行」**
Steam 退出时会把内存里的应用状态回写，运行期间写 ACF 会被覆盖。完全退出 Steam（含右下角托盘）后再生成。

**库里显示「安装」而不是「开始游戏」**
`StateFlags` 与实际状态不符。先用「生成配置」重写一次再重启 Steam；仍不对请把 `docs/acceptance` 里的记录补上（这是待实测项）。

**Steam 提示找不到可执行文件（missing executable）**
占位文件名必须等于 Steam appinfo 登记的名字。点「从 SteamDB 自动获取」会带出 `launcher.exe` 这类值；自动获取不到时会提示手填。

**Steam 提示在校验/下载**
不要在 Steam 里对该游戏点「验证文件完整性」或「更新」，那会用官方启动器替换掉占位文件。必要时重新生成一次。

**路径里带中文或空格**
程序会自动给启动命令整体加引号，无需手动处理。

## 开发

```powershell
dotnet build                    # 编译
dotnet test                     # 180 个单测
dotnet publish src\SteamSideload.App -c Release -r win-x64 --self-contained false -o publish

# 重新生成图标（改完 tools\IconBuilder\Program.cs 后执行）
dotnet run --project tools\IconBuilder
```

图标：`assets\app.svg` 是矢量源，`assets\app.ico` 由 `tools\IconBuilder` 生成
（16/24/32/48/64/128/256；≤32 自动简化成"浅色库格 + 加号"，保证任务栏小图标可辨）。

结构：

```
src/SteamSideload.Core   # 业务层，零 UI 依赖（ACF 生成、写入、Steam 探测、SteamDB、持久化、日志）
src/SteamSideload.App    # WPF + WPF UI（FluentWindow/NavigationView）+ CommunityToolkit.Mvvm
tests/                   # Core 单测 + App 视图模型单测与 XAML 冒烟
docs/                    # 设计文档、实现计划、验收记录
```

## 免责声明

本工具仅修改本机 Steam 客户端的数据文件，用于个人使用；不提供、不分发任何游戏内容，不绕过任何 DRM 或反作弊。使用产生的任何后果由使用者自负，请支持正版。

## 许可

MIT
