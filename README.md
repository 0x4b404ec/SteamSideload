# Steam 侧载助手（SteamSideload）

把非 Steam 渠道安装的国服游戏登记进 Steam 库：在 Steam 里统一启动、计时、显示好友状态，并用 Steam 覆盖层。

原理是生成 `steamapps\appmanifest_<AppID>.acf` 和一个占位可执行文件，再用 Steam 的「启动选项」把启动目标替换成你本机的真实客户端。工具只读写本机 Steam 数据文件，不分发游戏内容、不修改游戏本体、不绕过 DRM。

## 下载

在 [Releases](https://github.com/0x4b404ec/SteamSideload/releases) 里选一个，解压后双击 `SteamSideload.exe`：

| 包 | 大小 | 前提 |
|---|---|---|
| `SteamSideload-<版本>-win-x64-selfcontained.zip` | 约 71 MB | **什么都不用装**，解压即用 |
| `SteamSideload-<版本>-win-x64.zip` | 约 3 MB | 需先装 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)（x64） |

两个包功能完全一样，只是体积和依赖不同。

## 五步用起来

1. **设置**（左下角）：确认 Steam 安装路径、默认库路径、SteamID64（点「自动探测」通常能自动填好）
2. **填 AppID**：输入后失焦即自动获取，DepotID / 显示名 / BuildID / Manifest 自动填好
3. **选真实 exe**：选游戏客户端主程序（例如 `Client-Win64-Shipping.exe`），不是启动器
4. **生成配置**：确认预览清单 → 写入 ACF 与占位文件
5. **接上启动命令**：点「复制启动命令」→ Steam 库右键游戏 → 属性 → 启动选项 → 粘贴 → **重启 Steam**

> 第 5 步不能省。只生成 ACF 时，Steam 会去启动占位文件而不是游戏本体。

## 系统要求

- Windows 10 1809+ / Windows 11，x64
- **自包含包**无需额外安装；**框架依赖包**需要 .NET 8 Desktop Runtime（x64）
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
dotnet test                     # 186 个单测
dotnet publish src\SteamSideload.App -c Release -r win-x64 --self-contained false -o publish

# 重新生成图标（换掉 assets\icon-source.png 后执行）
dotnet run --project tools\IconBuilder
```

图标：`assets\icon-source.png`（手绘原图）经 `tools\IconBuilder` 生成
`assets\app.ico`（16/24/32/48/64/128/256）与 `assets\app-titlebar.png`（标题栏 16px）。
≥48px 用完整画面，≤32px 裁到"耳朵 + 脸"，16/24 再收紧一档。
结构：

```
src/SteamSideload.Core   # 业务层，零 UI 依赖（ACF 生成、写入、Steam 探测、SteamDB、持久化、日志）
src/SteamSideload.App    # WPF + WPF UI（FluentWindow/NavigationView）+ CommunityToolkit.Mvvm
tests/                   # Core 单测 + App 视图模型单测与 XAML 冒烟
docs/                    # 设计文档、实现计划、验收记录
```

## 发版

版本号只由 tag 决定（`Directory.Build.props` 里的 `0.1.0` 只在本地开发时用）：

```powershell
git tag v0.1.0
git push origin v0.1.0
```

推上去后 `.github/workflows/release.yml` 在 `windows-latest` 上跑 186 个测试 → 打两个包 → 创建 Release。
测试不过就终止，不会发出半成品；失败可在 Actions 页面直接 Re-run，不必重新打 tag。
tag 带预发布标识（如 `v0.2.0-beta1`）会标成 Pre-release。

## 免责声明

本工具仅修改本机 Steam 客户端的数据文件，用于个人使用；不提供、不分发任何游戏内容，不绕过任何 DRM 或反作弊。使用产生的任何后果由使用者自负，请支持正版。

## 致谢

参考：https://github.com/iRyougi/WutheringWavesSteamHelper 开发

## 许可

MIT
