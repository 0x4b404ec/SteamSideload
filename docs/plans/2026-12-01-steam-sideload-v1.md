# Steam Sideload v1 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 交付一个 WPF 桌面工具，把国服游戏登记进 Steam 库：表单 → 生成 `appmanifest_<AppID>.acf` + 占位可执行文件 → 复制启动命令。

**Architecture:** 双工程分层。`SteamSideload.Core`（net8.0-windows 类库，零 UI 依赖，全部纯函数/接口可单测）承载 ACF 生成、文件写入、Steam 探测、SteamDB 拉取、JSON 持久化；`SteamSideload.App`（WPF + AdonisUI + CommunityToolkit.Mvvm）只做界面与编排，通过 `IDialogService`/`IClipboardService`/`IFilePickerService` 与外部交互。

**Tech Stack:** .NET 8、WPF、AdonisUI 1.17.1、CommunityToolkit.Mvvm 8.x、System.Text.Json、xunit

**Spec:** `docs/design/steam-sideload-v1.md`

## Global Constraints

- Core TFM `net8.0-windows`；App TFM `net8.0-windows` 且 `<UseWPF>true</UseWPF>`；`Nullable=enable`；`LangVersion=latest`。
- Core 一律不 `using System.Windows.*`，不弹窗、不读写剪贴板（由 App 侧接口完成）。
- 命名空间：`SteamSideload.Core.*`、`SteamSideload.App.*`；界面标题「Steam 侧载助手」，副标题「国服游戏入库工具」；程序名 `SteamSideload.exe`。
- 所有写入文件（settings.json / ACF / 日志）为 UTF-8 无 BOM；ACF 换行 CRLF。
- 不引入 DI 容器；服务在 `App.OnStartup` 手工组装。
- 不引入除 AdonisUI、CommunityToolkit.Mvvm 之外的第三方运行时依赖（Core 只加 `Microsoft.Win32.Registry`）。
- 界面文案中文；错误提示必须包含"下一步该做什么"。
- 每个任务结束跑 `dotnet test`（全绿）再提交；提交信息 `type(scope): 描述`。

## Review Focus

- **装在中文或含空格路径的游戏**（`D:\游戏\鸣潮\launcher.exe`）：启动命令必须整体加引号，不能截断。
- **占位文件名为 Windows 保留名**（`CON.exe`、`NUL`、`COM1`）：必须在校验阶段拒绝，否则 `File.Create` 抛异常。
- **用户手工填写的库路径无效**（无 `steamapps`、指向 U 盘残留盘符）：必须在写入前判空判存在，不能生成到错误位置。
- **库中已有 ACF 但内容损坏**：扫描名称时必须跳过并告警，不能因一个坏文件让冲突检测整体失败。
- **SteamDB 返回里没有 `config.launch`**（部分工具/测试 AppID）：占位名不能被清空，必须保留用户输入并标红提示手填。

---

## File Structure

```
SteamSideload.sln
Directory.Build.props
.gitignore
src/SteamSideload.Core/
  Models/AcfRequest.cs                     AcfRequest 记录
  Models/DepotInfo.cs                      DepotInfo 记录
  Models/CustomManifestPreset.cs           预设实体
  Models/AppSettings.cs                    全局设置 + 预设列表
  Models/SteamEnvironment.cs               SteamEnvironment / LibraryInfo / InstalledApp
  Validation/PlaceholderNameValidator.cs   占位文件名分段校验 + 规范化
  Services/AcfContentBuilder.cs            ACF 文本生成（纯函数）
  Services/PlaceholderService.cs           目录与占位文件创建
  Services/AppManifestWriter.cs            ACF 落盘 + 备份 + 保留策略
  Services/LaunchCommandBuilder.cs         启动命令拼接
  Services/SteamLocator.cs                 注册表 + libraryfolders.vdf 探测
  Services/LibraryScanner.cs               扫描库内已有 ACF
  Services/SteamProcessGuard.cs            steam.exe 运行检测
  Services/PresetStore.cs                  settings.json 原子读写 + 损坏回退
  Services/SteamDbClient.cs                api.steamcmd.net 客户端
  Services/LogSink.cs                      内存 + 按天落盘日志
src/SteamSideload.App/
  App.xaml(.cs)                            资源字典 + 服务组装
  MainWindow.xaml(.cs)                     左侧导航 + 内容区
  Views/CustomManifestView.xaml(.cs)       自定义页布局
  Views/SettingsView.xaml(.cs)             设置页布局
  ViewModels/CustomManifestViewModel.cs    表单/预设/生成编排
  ViewModels/SettingsViewModel.cs          设置页编排
  ViewModels/PresetItemViewModel.cs        下拉项包装
  Infrastructure/DialogService.cs          IDialogService + 实现
  Infrastructure/FilePickerService.cs      IFilePickerService + 实现
  Infrastructure/ClipboardService.cs       IClipboardService + 实现
  Themes/Typography.xaml, Brand.xaml       字体与品牌色
tests/SteamSideload.Core.Tests/
  AcfContentBuilderTests.cs
  PlaceholderNameValidatorTests.cs
  PlaceholderServiceTests.cs
  AppManifestWriterTests.cs
  LaunchCommandBuilderTests.cs
  SteamLocatorTests.cs
  LibraryScannerTests.cs
  SteamProcessGuardTests.cs
  PresetStoreTests.cs
  SteamDbClientTests.cs
  LogSinkTests.cs
  TestSupport/FakeLogSink.cs, ManualTimeProvider.cs, TempDirectory.cs
docs/design/steam-sideload-v1.md
README.md
```

---

### Task 1: 解决方案骨架与测试基线 ✅

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Create: `SteamSideload.sln`、`Directory.Build.props`、`.gitignore`
- Create: `src/SteamSideload.Core/SteamSideload.Core.csproj`
- Create: `src/SteamSideload.App/SteamSideload.App.csproj`
- Create: `tests/SteamSideload.Core.Tests/SteamSideload.Core.Tests.csproj`
- Test: `tests/SteamSideload.Core.Tests/SmokeTests.cs`

**Interfaces:**
- Consumes: 无
- Produces: 可编译的三工程解决方案；`dotnet test` 可运行

- [ ] **Step 1: 初始化仓库与忽略规则**

```powershell
cd E:\MAIN\Custom\SteamSideload
git init
```
`.gitignore` 至少包含：`bin/`、`obj/`、`.vs/`、`*.user`、`TestResults/`、`docs/**/screenshots/*.png`（截图不入库，仅保留说明）。

- [ ] **Step 2: 写会失败的冒烟测试**

```csharp
// tests/SteamSideload.Core.Tests/SmokeTests.cs
public class SmokeTests
{
    [Fact]
    public void CoreAssembly_Loads() =>
        Assert.NotNull(typeof(SteamSideload.Core.Models.AcfRequest).Assembly);
}
```

- [ ] **Step 3: 建工程后运行，确认失败原因是类型不存在**

Run: `dotnet test`
Expected: FAIL，`CS0234`/`CS0246`（`AcfRequest` 不存在）

- [ ] **Step 4: 建三个工程与 `Directory.Build.props`**

`Directory.Build.props`：`LangVersion=latest`、`Nullable=enable`、`ImplicitUsings=enable`、`TreatWarningsAsErrors=false`。
Core csproj 加 `<PackageReference Include="Microsoft.Win32.Registry" Version="5.0.0" />`；App csproj 加 `UseWPF=true`、`CommunityToolkit.Mvvm` `8.4.0`、`AdonisUI` `1.17.1`、`AdonisUI.ClassicTheme` `1.17.1`，并 `ProjectReference` 指向 Core；Tests csproj 加 `xunit`、`Microsoft.NET.Test.Sdk`、`xunit.runner.visualstudio` 并引用 Core。
`AcfRequest` 允许先以 `public sealed record AcfRequest;` 占位，Task 2 补齐字段。

- [ ] **Step 5: 运行测试确认通过**

Run: `dotnet test`
Expected: PASS，1 个测试

- [ ] **Step 6: 提交**

```bash
git add . && git commit -m "chore: scaffold solution with core, wpf app and test project"
```

---

### Task 2: ACF 文本生成 ✅

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Modify: `src/SteamSideload.Core/Models/AcfRequest.cs`
- Create: `src/SteamSideload.Core/Services/AcfContentBuilder.cs`
- Test: `tests/SteamSideload.Core.Tests/AcfContentBuilderTests.cs`

**Interfaces:**
- Consumes: 无
- Produces:
  ```csharp
  public sealed record AcfRequest(string AppId, string DepotId, string DisplayName, string InstallDir,
      string BuildId, string Manifest, string Language, string SteamExePath, string LastOwner);
  public static class AcfContentBuilder { public static string Build(AcfRequest request); }
  ```

- [ ] **Step 1: 写会失败的测试**

```csharp
private static string Field(string acf, string key) =>
    Regex.Match(acf, "\"" + Regex.Escape(key) + "\"\\s+\"([^\"]*)\"").Groups[1].Value;

private static readonly AcfRequest Sample = new(
    "3513350", "3513351", "Wuthering Waves", "Wuthering Waves",
    "26726998", "7140971755236343187", "schinese", @"C:\Program Files (x86)\Steam\steam.exe", "76561198000000000");

[Fact]
public void Build_FillsEveryField()
{
    var acf = AcfContentBuilder.Build(Sample);
    Assert.StartsWith("\"AppState\"", acf);
    Assert.Equal("3513350", Field(acf, "appid"));
    Assert.Equal("1", Field(acf, "universe"));
    Assert.Equal("Wuthering Waves", Field(acf, "name"));
    Assert.Equal("4", Field(acf, "StateFlags"));
    Assert.Equal("26726998", Field(acf, "buildid"));
    Assert.Equal("76561198000000000", Field(acf, "LastOwner"));
    Assert.Equal("7140971755236343187", Field(acf, "manifest"));
    Assert.Equal("228980", Field(acf, "228989"));
    Assert.Equal(2, Regex.Matches(acf, "\"language\"").Count);
}

[Fact]
public void Build_EscapesBackslashesInLauncherPath()
{
    var acf = AcfContentBuilder.Build(Sample);
    Assert.Equal(@"C:\\Program Files (x86)\\Steam\\steam.exe", Field(acf, "LauncherPath"));
}

[Fact]
public void Build_UsesCrLfAndEndsWithClosingBrace()
{
    var acf = AcfContentBuilder.Build(Sample);
    Assert.Contains("\r\n", acf);
    Assert.DoesNotContain("\n\n", acf.Replace("\r\n", "\n").Replace("\n\n", "\n"));
    Assert.EndsWith("}\r\n", acf);
}

[Theory]
[InlineData("appid")]
[InlineData("name")]
[InlineData("installDir")]
public void Build_ThrowsOnEmptyRequiredField(string field)
{
    var broken = field switch
    {
        "appid" => Sample with { AppId = " " },
        "name" => Sample with { DisplayName = "" },
        _ => Sample with { InstallDir = "" }
    };
    Assert.Throws<ArgumentException>(() => AcfContentBuilder.Build(broken));
}
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test --filter AcfContentBuilderTests`
Expected: FAIL（`AcfContentBuilder` 不存在）

- [ ] **Step 3: 实现 `AcfContentBuilder.Build`**

按 Spec §8 的模板逐字段输出；`LauncherPath` 只对该字段做 `.Replace("\\", "\\\\")`；`Language` 为空时用 `schinese`；`AppId`/`DepotId`/`DisplayName`/`InstallDir`/`BuildId`/`Manifest`/`SteamExePath` 任一为空白则抛 `ArgumentException(字段名)`。缩进用 Tab，与模板一致。

- [ ] **Step 4: 运行确认通过**

Run: `dotnet test --filter AcfContentBuilderTests`
Expected: PASS，6 个用例

- [ ] **Step 5: 提交**

```bash
git add -A && git commit -m "feat(core): build acf content from request"
```

---

### Task 3: 占位文件名校验 ✅

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Create: `src/SteamSideload.Core/Validation/PlaceholderNameValidator.cs`
- Test: `tests/SteamSideload.Core.Tests/PlaceholderNameValidatorTests.cs`

**Interfaces:**
- Consumes: 无
- Produces: `public static class PlaceholderNameValidator { public static bool TryNormalize(string input, out string exeRelPath, out string error); }`

- [ ] **Step 1: 写会失败的测试**

```csharp
[Theory]
[InlineData("launcher.exe", "launcher.exe")]
[InlineData("Sub/Launcher.exe", @"Sub\Launcher.exe")]
[InlineData("Sub\\Launcher", @"Sub\Launcher.exe")]
[InlineData("Wuthering Waves.exe", "Wuthering Waves.exe")]
public void TryNormalize_AcceptsValidNames(string input, string expected)
{
    Assert.True(PlaceholderNameValidator.TryNormalize(input, out var rel, out _));
    Assert.Equal(expected, rel);
}

[Theory]
[InlineData(@"C:\evil.exe")]        // 绝对路径
[InlineData(@"..\evil.exe")]        // 目录穿越
[InlineData(@"Sub\..\evil.exe")]    // 中间穿越
[InlineData(@"a/b/")]               // 空段
[InlineData("bad|name.exe")]        // 非法字符
[InlineData("CON.exe")]             // Windows 保留名
[InlineData("nul.txt")]             // 保留名 + 任意扩展名
[InlineData("COM1.exe")]            // 保留名
[InlineData(" ")]                   // 空白
public void TryNormalize_RejectsInvalidNames(string input)
{
    Assert.False(PlaceholderNameValidator.TryNormalize(input, out _, out var error));
    Assert.False(string.IsNullOrWhiteSpace(error));
}
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test --filter PlaceholderNameValidatorTests`
Expected: FAIL（类型不存在）

- [ ] **Step 3: 实现校验**

顺序：`Trim` → 空白拒绝 → `Path.IsPathRooted` 拒绝 → 按 `/` `\` 分段，拒绝空段、`.`、`..`、含 `Path.GetInvalidFileNameChars()` 的段 → 对每段去掉扩展名后与 `CON/PRN/AUX/NUL/COM1-9/LPT1-9` 做不区分大小写比较，命中拒绝 → 不以 `.exe` 结尾则补 `.exe` → 用 `Path.Combine(segments)` 输出规范化路径。

- [ ] **Step 4: 运行确认通过**

Run: `dotnet test --filter PlaceholderNameValidatorTests`
Expected: PASS，13 个用例

- [ ] **Step 5: 提交**

```bash
git add -A && git commit -m "feat(core): validate placeholder exe names including reserved names"
```

---

### Task 4: 占位文件创建 ✅

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Create: `src/SteamSideload.Core/Services/PlaceholderService.cs`
- Test: `tests/SteamSideload.Core.Tests/PlaceholderServiceTests.cs`
- Test helper: `tests/SteamSideload.Core.Tests/TestSupport/TempDirectory.cs`

**Interfaces:**
- Consumes: 无
- Produces:
  ```csharp
  public sealed record PlaceholderOutcome(string GameDirPath, string ExePath, bool DirCreated, bool ExeCreated);
  public static class PlaceholderService {
      public static PlaceholderOutcome Ensure(string libraryPath, string installDir, string exeRelPath);
  }
  ```

- [ ] **Step 1: 写会失败的测试**

`TempDirectory`：`IDisposable`，构造时建 `Path.Combine(Path.GetTempPath(), "ss-" + Guid.NewGuid().ToString("N"))`，`Dispose` 递归删除。

```csharp
[Fact]
public void Ensure_CreatesDirectoryAndEmptyFile()
{
    using var tmp = new TempDirectory();
    var r = PlaceholderService.Ensure(tmp.Path, "Wuthering Waves", "launcher.exe");
    Assert.True(r.DirCreated);
    Assert.True(r.ExeCreated);
    Assert.True(Directory.Exists(r.GameDirPath));
    Assert.Equal(0, new FileInfo(r.ExePath).Length);
}

[Fact]
public void Ensure_CreatesSubdirectoriesForNestedName()
{
    using var tmp = new TempDirectory();
    var r = PlaceholderService.Ensure(tmp.Path, "Game", @"Sub\Deep\Launcher.exe");
    Assert.True(File.Exists(r.ExePath));
    Assert.Equal(r.GameDirPath + @"\Sub\Deep", Path.GetDirectoryName(r.ExePath));
}

[Fact]
public void Ensure_DoesNotOverwriteExistingFile()
{
    using var tmp = new TempDirectory();
    var dir = Path.Combine(tmp.Path, "steamapps", "common", "Game");
    Directory.CreateDirectory(dir);
    var exe = Path.Combine(dir, "launcher.exe");
    File.WriteAllText(exe, "REAL");
    var before = File.GetLastWriteTimeUtc(exe);

    var r = PlaceholderService.Ensure(tmp.Path, "Game", "launcher.exe");

    Assert.False(r.ExeCreated);
    Assert.Equal("REAL", File.ReadAllText(exe));
    Assert.Equal(before, File.GetLastWriteTimeUtc(exe));
}

[Fact]
public void Ensure_RejectsEscapingExePath()
{
    using var tmp = new TempDirectory();
    Assert.Throws<ArgumentException>(() => PlaceholderService.Ensure(tmp.Path, "Game", @"..\..\evil.exe"));
}
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test --filter PlaceholderServiceTests`
Expected: FAIL

- [ ] **Step 3: 实现 `Ensure`**

`GameDirPath = Path.Combine(libraryPath, "steamapps", "common", installDir)`；拼接后用 `Path.GetFullPath` 校验 `ExePath` 仍在 `GameDirPath` 之下，否则抛 `ArgumentException`；目录不存在则 `Directory.CreateDirectory`；文件不存在则 `File.Create(...).Dispose()`；`DirCreated` 在"游戏目录或 exe 父目录任一被创建"时为 true。

- [ ] **Step 4: 运行确认通过**

Run: `dotnet test --filter PlaceholderServiceTests`
Expected: PASS

- [ ] **Step 5: 提交**

```bash
git add -A && git commit -m "feat(core): create game dir and placeholder exe without overwriting"
```

---

### Task 5: ACF 写入与备份（含真机验证关口） ⚠️ 真机验证待执行

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Create: `src/SteamSideload.Core/Services/AppManifestWriter.cs`
- Test: `tests/SteamSideload.Core.Tests/AppManifestWriterTests.cs`
- Test helper: `tests/SteamSideload.Core.Tests/TestSupport/ManualTimeProvider.cs`

**Interfaces:**
- Consumes: `AcfContentBuilder.Build`、`PlaceholderService.Ensure`
- Produces:
  ```csharp
  public sealed record WriteOptions(bool BackupExisting, bool OverwriteExisting);
  public sealed record WriteOutcome(string AcfPath, string? BackupPath, bool Overwritten, PlaceholderOutcome Placeholder);
  public interface IAppManifestWriter {
      WriteOutcome Write(AcfRequest request, string libraryPath, string placeholderRelPath, WriteOptions options);
  }
  public sealed class AppManifestWriter : IAppManifestWriter { public AppManifestWriter(TimeProvider clock, int backupRetention = 5); }
  ```
  `ManualTimeProvider`：`TimeProvider` 子类，`Advance(TimeSpan)` 推进，`GetUtcNow()` 返回当前值。

- [ ] **Step 1: 写会失败的测试**

```csharp
private static (AppManifestWriter writer, TempDirectory tmp) NewWriter()
{
    var tmp = new TempDirectory();
    Directory.CreateDirectory(Path.Combine(tmp.Path, "steamapps"));
    return (new AppManifestWriter(new ManualTimeProvider()), tmp);
}

[Fact]
public void Write_CreatesAcfAndPlaceholder()
{
    var (w, tmp) = NewWriter();
    using (tmp)
    {
        var o = w.Write(Sample, tmp.Path, "launcher.exe", new WriteOptions(false, true));
        Assert.True(File.Exists(o.AcfPath));
        Assert.EndsWith(@"steamapps\appmanifest_3513350.acf", o.AcfPath);
        Assert.Null(o.BackupPath);
        Assert.False(o.Overwritten);
        Assert.True(o.Placeholder.ExeCreated);
        Assert.Equal("\"AppState\"", File.ReadAllLines(o.AcfPath)[0]);
    }
}

[Fact]
public void Write_BacksUpExistingAcfAndOverwrites()
{
    var (w, tmp) = NewWriter();
    using (tmp)
    {
        w.Write(Sample, tmp.Path, "a.exe", new WriteOptions(false, true));
        var o = w.Write(Sample with { BuildId = "999" }, tmp.Path, "a.exe", new WriteOptions(true, true));
        Assert.True(o.Overwritten);
        Assert.NotNull(o.BackupPath);
        Assert.True(File.Exists(o.BackupPath));
        Assert.Contains("\"999\"", File.ReadAllText(o.AcfPath));
    }
}

[Fact]
public void Write_ThrowsWhenOverwriteDisabledAndAcfExists()
{
    var (w, tmp) = NewWriter();
    using (tmp)
    {
        w.Write(Sample, tmp.Path, "a.exe", new WriteOptions(false, true));
        Assert.Throws<InvalidOperationException>(
            () => w.Write(Sample, tmp.Path, "a.exe", new WriteOptions(false, false)));
    }
}

[Fact]
public void Write_KeepsOnlyFiveBackups()
{
    var (w, tmp) = NewWriter();
    using (tmp)
    {
        for (var i = 0; i < 8; i++)
            w.Write(Sample with { BuildId = i.ToString() }, tmp.Path, "a.exe", new WriteOptions(true, true));
        Assert.Equal(5, Directory.GetFiles(Path.Combine(tmp.Path, "steamapps"), "*.bak.*").Length);
    }
}

[Fact]
public void Write_LeavesOriginalIntactWhenBackupFails()
{
    var (w, tmp) = NewWriter();
    using (tmp)
    {
        var first = w.Write(Sample, tmp.Path, "a.exe", new WriteOptions(false, true));
        var original = File.ReadAllText(first.AcfPath);
        using (File.Open(first.AcfPath, FileMode.Open, FileAccess.Read, FileShare.None))   // 模拟占用
            Assert.ThrowsAny<IOException>(() => w.Write(Sample with { BuildId = "1" }, tmp.Path, "a.exe", new WriteOptions(true, true)));
        Assert.Equal(original, File.ReadAllText(first.AcfPath));
    }
}
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test --filter AppManifestWriterTests`
Expected: FAIL

- [ ] **Step 3: 实现 `Write`**

顺序：校验 `steamapps` 存在（否则 `DirectoryNotFoundException`）→ 已存在且 `OverwriteExisting=false` 抛 `InvalidOperationException` → `BackupExisting` 时复制为 `<acf>.bak.yyyyMMddHHmmss`（同秒重名追加 `-1`、`-2`）→ 用 `File.WriteAllText(acfPath, content, new UTF8Encoding(false))` 写入 → 调用 `PlaceholderService.Ensure` → 清理超过 `backupRetention` 的旧 `.bak.*`（按文件名时间戳排序删最旧）。备份失败时不得触碰原文件。

- [ ] **Step 4: 运行确认通过**

Run: `dotnet test --filter AppManifestWriterTests`
Expected: PASS

- [ ] **Step 5: 真机验证 ACF（本任务的关口，失败则修正模板并回填 Spec §8）**

用鸣潮参数：`AppId=3513350`、`DepotId=3513351`、`InstallDir=Wuthering Waves`、占位 `launcher.exe`，库路径指向真实 Steam 库，`SteamExePath` 指向真实 `steam.exe`，`LastOwner` 填本机 SteamID64。写完后完全退出 Steam 再启动，检查三项并记录结论：

1. 库里显示「开始游戏」还是「安装」（决定 `StateFlags` 是否要改 `1026`）
2. 是否触发校验/下载（决定 `AutoUpdateBehavior` 是否要改 `0`）
3. 不改 ACF、仅重启 Steam 是否能刷新

记录到 `docs/design/steam-sideload-v1.md` §8 三个待实测项下，并同步修改 `AcfContentBuilder` 与对应测试。

- [ ] **Step 6: 提交**

```bash
git add -A && git commit -m "feat(core): write app manifest with backup retention"
```

---

### Task 6: 启动命令拼接 ✅

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Create: `src/SteamSideload.Core/Services/LaunchCommandBuilder.cs`
- Test: `tests/SteamSideload.Core.Tests/LaunchCommandBuilderTests.cs`

**Interfaces:**
- Consumes: 无
- Produces: `public static class LaunchCommandBuilder { public static string Build(string executablePath, string? arguments); }`

- [ ] **Step 1: 写会失败的测试**

```csharp
[Fact]
public void Build_WithoutArguments_AppendsCommandPlaceholder()
{
    Assert.Equal(@"""D:\Games\a\game.exe"" %command%", LaunchCommandBuilder.Build(@"D:\Games\a\game.exe", null));
}

[Fact]
public void Build_WithArguments_PutsThemBeforePlaceholder()
{
    Assert.Equal(@"""D:\Games\a\game.exe"" -krqlv=uhd %command%",
        LaunchCommandBuilder.Build(@"D:\Games\a\game.exe", "  -krqlv=uhd  "));
}

[Fact]
public void Build_KeepsChineseAndSpacePathIntact()
{
    Assert.Equal(@"""D:\游戏\鸣潮\Wuthering Waves Game\Client.exe"" %command%",
        LaunchCommandBuilder.Build(@"D:\游戏\鸣潮\Wuthering Waves Game\Client.exe", ""));
}

[Fact]
public void Build_ThrowsOnEmptyPath()
{
    Assert.Throws<ArgumentException>(() => LaunchCommandBuilder.Build("  ", null));
}
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test --filter LaunchCommandBuilderTests`
Expected: FAIL

- [ ] **Step 3: 实现**

`Trim` 路径 → 空则抛 → 参数 `Trim()` 后为空则输出 `"\"{exe}\" %command%"`，否则 `"\"{exe}\" {args} %command%"`。不对路径加额外转义（Steam 启动选项用双引号包裹即可）。

- [ ] **Step 4: 运行确认通过**

Run: `dotnet test --filter LaunchCommandBuilderTests`
Expected: PASS

- [ ] **Step 5: 提交**

```bash
git add -A && git commit -m "feat(core): build steam launch command with arguments"
```

---

### Task 7: Steam 环境探测 ✅

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Create: `src/SteamSideload.Core/Models/SteamEnvironment.cs`
- Create: `src/SteamSideload.Core/Services/SteamLocator.cs`
- Test: `tests/SteamSideload.Core.Tests/SteamLocatorTests.cs`

**Interfaces:**
- Consumes: 无
- Produces:
  ```csharp
  public sealed record LibraryInfo(string RootPath, string SteamAppsPath);
  public sealed record SteamEnvironment(string? SteamInstallPath, string SteamExePath, IReadOnlyList<LibraryInfo> Libraries);
  public interface ISteamLocator { SteamEnvironment Detect(); }
  public sealed class SteamLocator : ISteamLocator {
      public SteamEnvironment Detect();
      public static IReadOnlyList<string> ParseLibraryFoldersVdf(string vdfText);
      public static bool IsValidLibrary(string path);
  }
  ```

- [ ] **Step 1: 写会失败的测试**

```csharp
[Fact]
public void ParseLibraryFoldersVdf_ReadsAllPathsAndUnescapes()
{
    const string vdf = """
    "libraryfolders"
    {
    	"0" { "path"		"C:\\Program Files (x86)\\Steam" }
    	"1" { "path"		"D:\\SteamLibrary" }
    	"2" { "path"		"E:\\游戏\\Steam" }
    }
    """;
    Assert.Equal(new[] { @"C:\Program Files (x86)\Steam", @"D:\SteamLibrary", @"E:\游戏\Steam" },
        SteamLocator.ParseLibraryFoldersVdf(vdf));
}

[Fact]
public void ParseLibraryFoldersVdf_ReturnsEmptyOnGarbage()
{
    Assert.Empty(SteamLocator.ParseLibraryFoldersVdf("not a vdf"));
    Assert.Empty(SteamLocator.ParseLibraryFoldersVdf(""));
}

[Fact]
public void IsValidLibrary_RequiresSteamAppsDirectory()
{
    using var tmp = new TempDirectory();
    Assert.False(SteamLocator.IsValidLibrary(tmp.Path));
    Directory.CreateDirectory(Path.Combine(tmp.Path, "steamapps"));
    Assert.True(SteamLocator.IsValidLibrary(tmp.Path));
    Assert.False(SteamLocator.IsValidLibrary(Path.Combine(tmp.Path, "missing")));
    Assert.False(SteamLocator.IsValidLibrary("   "));
}
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test --filter SteamLocatorTests`
Expected: FAIL

- [ ] **Step 3: 实现**

`Detect()`：依次读 `HKLM\SOFTWARE\WOW6432Node\Valve\Steam`、`HKLM\SOFTWARE\Valve\Steam` 的 `InstallPath`，再尝试 `HKCU\Software\Valve\Steam` 的 `SteamPath`；都没有则返回空路径（不抛）。库列表 = 安装目录（若含 `steamapps`）+ `steamapps\libraryfolders.vdf` 解析结果，去重（`OrdinalIgnoreCase`），仅保留 `IsValidLibrary` 为真的路径。`SteamExePath = Path.Combine(installPath, "steam.exe")`，未探测到则为空串。

- [ ] **Step 4: 运行确认通过**

Run: `dotnet test --filter SteamLocatorTests`
Expected: PASS

- [ ] **Step 5: 提交**

```bash
git add -A && git commit -m "feat(core): detect steam install and library paths"
```

---

### Task 8: 库内 AppID 扫描 ✅

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Create: `src/SteamSideload.Core/Models/InstalledApp.cs`
- Create: `src/SteamSideload.Core/Services/LibraryScanner.cs`
- Create: `src/SteamSideload.Core/Services/ILogSink.cs`
- Test: `tests/SteamSideload.Core.Tests/LibraryScannerTests.cs`
- Test helper: `tests/SteamSideload.Core.Tests/TestSupport/FakeLogSink.cs`

**Interfaces:**
- Consumes: 无
- Produces:
  ```csharp
  public sealed record InstalledApp(string AppId, string Name, string AcfPath);
  public interface ILogSink { void Info(string message); void Warn(string message); void Error(string message); }
  public interface ILibraryScanner { IReadOnlyList<InstalledApp> Scan(string steamAppsPath); }
  public sealed class LibraryScanner : ILibraryScanner { public LibraryScanner(ILogSink log); }
  ```
  `FakeLogSink`：记录三条列表，供断言。

- [ ] **Step 1: 写会失败的测试**

```csharp
[Fact]
public void Scan_ReadsAppIdAndName()
{
    using var tmp = new TempDirectory();
    File.WriteAllText(Path.Combine(tmp.Path, "appmanifest_3513350.acf"),
        "\"AppState\"\r\n{\r\n\t\"appid\"\t\t\"3513350\"\r\n\t\"name\"\t\t\"Wuthering Waves\"\r\n}\r\n");
    var log = new FakeLogSink();
    var apps = new LibraryScanner(log).Scan(tmp.Path);

    var app = Assert.Single(apps);
    Assert.Equal("3513350", app.AppId);
    Assert.Equal("Wuthering Waves", app.Name);
    Assert.Empty(log.Warnings);
}

[Fact]
public void Scan_SkipsCorruptFileAndWarns()
{
    using var tmp = new TempDirectory();
    File.WriteAllText(Path.Combine(tmp.Path, "appmanifest_1.acf"), "\"AppState\" { \"appid\" \"1\" \"name\" \"");
    File.WriteAllText(Path.Combine(tmp.Path, "appmanifest_2.acf"), "\"AppState\" { \"name\" \"OK\" }");
    var log = new FakeLogSink();
    var apps = new LibraryScanner(log).Scan(tmp.Path);

    Assert.Single(apps);
    Assert.Equal("2", apps[0].AppId);
    Assert.Single(log.Warnings);
}

[Fact]
public void Scan_MissingDirectoryReturnsEmpty()
{
    Assert.Empty(new LibraryScanner(new FakeLogSink()).Scan(@"Z:\nope\steamapps"));
}
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test --filter LibraryScannerTests`
Expected: FAIL

- [ ] **Step 3: 实现**

枚举 `appmanifest_*.acf`，用正则 `appmanifest_(?<id>\d+)\.acf$` 取 AppId，用正则 `"name"\s+"(?<name>[^"]*)"` 取名称；名称取不到时以 `AppId` 作为名称并 `Warn`；文件读取异常则 `Warn` 并跳过。目录不存在返回空列表。

- [ ] **Step 4: 运行确认通过**

Run: `dotnet test --filter LibraryScannerTests`
Expected: PASS

- [ ] **Step 5: 提交**

```bash
git add -A && git commit -m "feat(core): scan installed app manifests with corruption tolerance"
```

---

### Task 9: Steam 运行检测 ✅

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Create: `src/SteamSideload.Core/Services/SteamProcessGuard.cs`
- Test: `tests/SteamSideload.Core.Tests/SteamProcessGuardTests.cs`

**Interfaces:**
- Consumes: 无
- Produces:
  ```csharp
  public interface ISteamProcessGuard { bool IsSteamRunning(); }
  public sealed class SteamProcessGuard : ISteamProcessGuard {
      public SteamProcessGuard();                          // 默认查 Process.GetProcessesByName("steam")
      public SteamProcessGuard(Func<IEnumerable<string>> processNameProvider);  // 测试注入
  }
  ```

- [ ] **Step 1: 写会失败的测试**

```csharp
[Fact]
public void IsSteamRunning_TrueWhenSteamProcessPresent() =>
    Assert.True(new SteamProcessGuard(() => new[] { "explorer", "steam" }).IsSteamRunning());

[Fact]
public void IsSteamRunning_FalseOtherwise() =>
    Assert.False(new SteamProcessGuard(() => new[] { "explorer", "steamwebhelper" }).IsSteamRunning());

[Fact]
public void IsSteamRunning_FalseWhenProviderThrows() =>
    Assert.False(new SteamProcessGuard(() => throw new InvalidOperationException()).IsSteamRunning());
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test --filter SteamProcessGuardTests`
Expected: FAIL

- [ ] **Step 3: 实现**

进程名与 `"steam"` 做 `OrdinalIgnoreCase` 比较（`steamwebhelper` 不算）；provider 抛异常时返回 `false`（检测失败不阻断用户）。

- [ ] **Step 4: 运行确认通过**

Run: `dotnet test --filter SteamProcessGuardTests`
Expected: PASS

- [ ] **Step 5: 提交**

```bash
git add -A && git commit -m "feat(core): detect running steam process"
```

---

### Task 10: 预设持久化 ✅

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Create: `src/SteamSideload.Core/Models/CustomManifestPreset.cs`
- Create: `src/SteamSideload.Core/Models/AppSettings.cs`
- Create: `src/SteamSideload.Core/Services/PresetStore.cs`
- Test: `tests/SteamSideload.Core.Tests/PresetStoreTests.cs`

**Interfaces:**
- Consumes: `ILogSink`
- Produces:
  ```csharp
  public sealed class CustomManifestPreset { /* Spec §6.1 全部字段，含 TargetLibraryPath、LaunchArguments、UpdatedAt */ }
  public sealed class AppSettings {
      public int SchemaVersion { get; set; } = 1;
      public string SteamInstallPath { get; set; } = "";
      public string DefaultLibraryPath { get; set; } = "";
      public string SteamId64 { get; set; } = "";
      public string CurrentPresetName { get; set; } = "";
      public List<CustomManifestPreset> Presets { get; set; } = new();
  }
  public interface IPresetStore { string SettingsFilePath { get; } AppSettings Load(); void Save(AppSettings settings); }
  public sealed class PresetStore : IPresetStore {
      public PresetStore(string? baseDirectory = null, ILogSink? log = null);  // 默认 %LOCALAPPDATA%\SteamSideload
      public static bool IsPortable(string baseDirectory);                     // 同目录存在 settings.json
  }
  ```

- [ ] **Step 1: 写会失败的测试**

```csharp
[Fact]
public void SaveAndLoad_RoundTripsAllFields()
{
    using var tmp = new TempDirectory();
    var store = new PresetStore(tmp.Path);
    var s = new AppSettings { SteamId64 = "76561198000000000", DefaultLibraryPath = @"D:\SteamLibrary" };
    s.Presets.Add(new CustomManifestPreset { Name = "鸣潮", AppId = "3513350", LaunchArguments = "-krqlv=uhd", TargetLibraryPath = @"E:\Lib" });
    store.Save(s);

    var loaded = store.Load();
    Assert.Equal("76561198000000000", loaded.SteamId64);
    var p = Assert.Single(loaded.Presets);
    Assert.Equal("鸣潮", p.Name);
    Assert.Equal("-krqlv=uhd", p.LaunchArguments);
    Assert.Equal(@"E:\Lib", p.TargetLibraryPath);
}

[Fact]
public void Load_ReturnsEmptyWhenFileMissing() =>
    Assert.Empty(new PresetStore(new TempDirectory().Path).Load().Presets);

[Fact]
public void Load_BacksUpCorruptFileAndReturnsEmpty()
{
    using var tmp = new TempDirectory();
    File.WriteAllText(Path.Combine(tmp.Path, "settings.json"), "{ broken");
    var log = new FakeLogSink();
    var s = new PresetStore(tmp.Path, log).Load();

    Assert.Empty(s.Presets);
    Assert.Single(log.Errors);
    Assert.Single(Directory.GetFiles(tmp.Path, "settings.json.corrupt-*"));
}

[Fact]
public void IsPortable_TrueOnlyWhenSettingsBesideExe()
{
    using var tmp = new TempDirectory();
    Assert.False(PresetStore.IsPortable(tmp.Path));
    File.WriteAllText(Path.Combine(tmp.Path, "settings.json"), "{}");
    Assert.True(PresetStore.IsPortable(tmp.Path));
}

[Fact]
public void Save_WritesUtf8WithoutBom()
{
    using var tmp = new TempDirectory();
    new PresetStore(tmp.Path).Save(new AppSettings());
    var bytes = File.ReadAllBytes(Path.Combine(tmp.Path, "settings.json"));
    Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
}
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test --filter PresetStoreTests`
Expected: FAIL

- [ ] **Step 3: 实现**

`Load`：文件不存在返回 `new AppSettings()`；反序列化异常 → 改名为 `settings.json.corrupt-<yyyyMMddHHmmss>`、`log.Error`、返回空白设置。`Save`：写 `settings.json.tmp` → 若目标存在用 `File.Replace(tmp, target, null)`，否则 `File.Move`；序列化用 `UnsafeRelaxedJsonEscaping` + `WriteIndented`。

- [ ] **Step 4: 运行确认通过**

Run: `dotnet test --filter PresetStoreTests`
Expected: PASS

- [ ] **Step 5: 提交**

```bash
git add -A && git commit -m "feat(core): persist presets with atomic write and corruption recovery"
```

---

### Task 11: SteamDB 客户端 ✅

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Create: `src/SteamSideload.Core/Models/DepotInfo.cs`
- Create: `src/SteamSideload.Core/Services/SteamDbClient.cs`
- Test: `tests/SteamSideload.Core.Tests/SteamDbClientTests.cs`

**Interfaces:**
- Consumes: 无
- Produces:
  ```csharp
  public sealed record DepotInfo(string AppName, string InstallDir, string DefaultExecutable, string BuildId, string Manifest);
  public interface ISteamDbClient { Task<DepotInfo?> FetchAsync(string appId, string depotId, CancellationToken ct); }
  public sealed class SteamDbClient : ISteamDbClient { public SteamDbClient(HttpClient http); }
  ```

- [ ] **Step 1: 写会失败的测试**

用 `StubHandler : HttpMessageHandler` 返回固定 JSON（构造参数：状态码 + body）。

```csharp
private static SteamDbClient Client(string body, HttpStatusCode code = HttpStatusCode.OK) =>
    new(new HttpClient(new StubHandler(code, body)));

[Fact]
public async Task FetchAsync_MapsAllFields()
{
    const string body = """
    {"status":"success","data":{"3513350":{
      "common":{"name":"Wuthering Waves"},
      "config":{"installdir":"Wuthering Waves","launch":{"0":{"executable":"launcher.exe"}}},
      "depots":{"branches":{"public":{"buildid":"26726998"}},
                "3513351":{"manifests":{"public":{"gid":"7140971755236343187"}}}}}}}
    """;
    var info = await Client(body).FetchAsync("3513350", "3513351", default);

    Assert.NotNull(info);
    Assert.Equal("Wuthering Waves", info!.AppName);
    Assert.Equal("Wuthering Waves", info.InstallDir);
    Assert.Equal("launcher.exe", info.DefaultExecutable);
    Assert.Equal("26726998", info.BuildId);
    Assert.Equal("7140971755236343187", info.Manifest);
}

[Fact]
public async Task FetchAsync_ReturnsNullWhenNoLaunchExecutable()
{
    const string body = """
    {"status":"success","data":{"1":{"common":{"name":"Tool"},"config":{"installdir":"Tool"},
      "depots":{"branches":{"public":{"buildid":"5"}},"2":{"manifests":{"public":{"gid":"9"}}}}}}}
    """;
    var info = await Client(body).FetchAsync("1", "2", default);

    Assert.NotNull(info);
    Assert.Equal("", info!.DefaultExecutable);   // 空串而非 null：调用方保留用户输入
    Assert.Equal("5", info.BuildId);
}

[Theory]
[InlineData("{\"status\":\"error\"}", HttpStatusCode.OK)]
[InlineData("not json", HttpStatusCode.OK)]
[InlineData("{}", HttpStatusCode.InternalServerError)]
public async Task FetchAsync_ReturnsNullOnBadResponse(string body, HttpStatusCode code) =>
    Assert.Null(await Client(body, code).FetchAsync("1", "2", default));

[Fact]
public async Task FetchAsync_ReturnsNullOnTimeout()
{
    var http = new HttpClient(new StubHandler(_ => throw new TaskCanceledException()));
    Assert.Null(await new SteamDbClient(http).FetchAsync("1", "2", default));
}
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test --filter SteamDbClientTests`
Expected: FAIL

- [ ] **Step 3: 实现**

`GET https://api.steamcmd.net/v1/info/{appId}`，UA `SteamSideload/1.0`；任何异常（`HttpRequestException`、`TaskCanceledException`、`JsonException`）返回 `null`。`Missing` 字段用 `""`。调用方自己控制超时（见 Task 16，10 秒 `CancellationTokenSource`），客户端不硬编码超时。

- [ ] **Step 4: 运行确认通过**

Run: `dotnet test --filter SteamDbClientTests`
Expected: PASS

- [ ] **Step 5: 提交**

```bash
git add -A && git commit -m "feat(core): fetch app info from steamcmd api"
```

---

### Task 12: 日志落盘 ✅

**Recommended Skill:** `superpowers:test-driven-development`

**Files:**
- Create: `src/SteamSideload.Core/Services/LogSink.cs`
- Test: `tests/SteamSideload.Core.Tests/LogSinkTests.cs`

**Interfaces:**
- Consumes: `ILogSink`（Task 8 定义）
- Produces:
  ```csharp
  public sealed class LogSink : ILogSink {
      public LogSink(string? logDirectory = null, TimeProvider? clock = null, int retentionDays = 7);
      public ObservableCollection<string> Lines { get; }
  }
  ```

- [ ] **Step 1: 写会失败的测试**

```csharp
[Fact]
public void Info_AppendsLineWithTimestampAndLevel()
{
    using var tmp = new TempDirectory();
    var clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 1, 9, 30, 0, TimeSpan.Zero));
    var sink = new LogSink(tmp.Path, clock);

    sink.Info("生成完成");

    Assert.Contains("[09:30:00] [INFO] 生成完成", sink.Lines[0]);
    var log = Assert.Single(Directory.GetFiles(tmp.Path, "app-*.log"));
    Assert.Contains("生成完成", File.ReadAllText(log));
}

[Fact]
public void Error_UsesErrorLevel()
{
    using var tmp = new TempDirectory();
    var sink = new LogSink(tmp.Path, new ManualTimeProvider());
    sink.Error("失败");
    Assert.Contains("[ERROR] 失败", sink.Lines[0]);
}

[Fact]
public void WritesToDailyFileAndDeletesOldLogs()
{
    using var tmp = new TempDirectory();
    var old = Path.Combine(tmp.Path, "app-2026-11-01.log");
    File.WriteAllText(old, "old");
    File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-30));

    var sink = new LogSink(tmp.Path, new ManualTimeProvider(), retentionDays: 7);
    sink.Info("x");

    Assert.False(File.Exists(old));
    Assert.Single(Directory.GetFiles(tmp.Path, "app-*.log"));
}
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test --filter LogSinkTests`
Expected: FAIL

- [ ] **Step 3: 实现**

行格式 `[HH:mm:ss] [LEVEL] message`；文件名 `app-yyyyMMdd.log`（用 `clock` 的本地时间）；每次写入前清理 `retentionDays` 之前修改的 `app-*.log`；写文件失败只吞掉异常不抛（日志不能反过来导致崩溃），但 `Lines` 仍然追加。

- [ ] **Step 4: 运行确认通过**

Run: `dotnet test --filter LogSinkTests`
Expected: PASS

- [ ] **Step 5: 提交**

```bash
git add -A && git commit -m "feat(core): add session and file logging sink"
```

---

### Task 13: 应用外壳与主题 ✅

**Recommended Skill:** 无（UI 任务用手工验证）

**Files:**
- Create: `src/SteamSideload.App/App.xaml`、`App.xaml.cs`
- Create: `src/SteamSideload.App/MainWindow.xaml`、`MainWindow.xaml.cs`
- Create: `src/SteamSideload.App/Themes/Typography.xaml`、`Themes/Brand.xaml`
- Create: `src/SteamSideload.App/Infrastructure/DialogService.cs`、`FilePickerService.cs`、`ClipboardService.cs`

**Interfaces:**
- Consumes: Task 1 的 App 工程
- Produces:
  ```csharp
  public interface IDialogService {
      bool Confirm(string title, string message, string primaryText = "确定", string closeText = "取消");
      void Info(string title, string message);
  }
  public interface IFilePickerService { string? PickExecutable(string title); string? PickFolder(string title); }
  public interface IClipboardService { void SetText(string text); }
  ```
  以及 `App.Services : ServiceContainer`（自定 `sealed class`，字段 `IDialogService Dialogs`、`IFilePickerService Files`、`IClipboardService Clipboard`、`ILogSink Log`、`IPresetStore Store`、`ISteamLocator Locator`、`ILibraryScanner Scanner`、`ISteamProcessGuard SteamGuard`、`IAppManifestWriter Writer`、`ISteamDbClient SteamDb`）。

- [ ] **Step 1: 配置 AdonisUI 与品牌资源**

`App.xaml` 合并 `pack://application:,,,/AdonisUI;component/ColorSchemes/Dark.xaml`、`pack://application:,,,/AdonisUI;component/Resources/AdonisUI.xaml`、`Themes/Typography.xaml`、`Themes/Brand.xaml`。`Typography.xaml` 定义 `SideloadH1`（20，SemiBold）、`SideloadBody`（13）、`SideloadCaption`（12，次级前景色）；`Brand.xaml` 定义强调色与卡片圆角 8。

- [ ] **Step 2: 搭外壳**

`MainWindow`：`Grid` 两列（180 / *），左列 2 个 `RadioButton`（`GroupName="Nav"`，样式为自绘 ToggleButton）绑定 `CurrentPage` 枚举，右列 `ContentControl` 显示 `ContentTemplate`。标题栏文案「Steam 侧载助手」，副标题「国服游戏入库工具」。

- [ ] **Step 3: 实现三个基础设施服务**

`DialogService` 用 `AdonisUI.Controls.MessageBox`（缺失时用 `System.Windows.MessageBox` 兜底）；`FilePickerService` 用 `Microsoft.Win32.OpenFileDialog`（`Filter="可执行文件|*.exe"`）与 `OpenFolderDialog`（.NET 8 自带）；`ClipboardService` 用 `Clipboard.SetText`，失败重试 3 次（每次 50ms）。

- [ ] **Step 4: 手工验证**

Run: `dotnet run --project src/SteamSideload.App`
Expected: 窗口打开、深色主题生效、左右切换两个占位页面不报错、`%LOCALAPPDATA%\SteamSideload\logs\app-*.log` 生成一行启动日志。

- [ ] **Step 5: 提交**

```bash
git add -A && git commit -m "feat(app): add window shell with adonisui theme and services"
```

---

### Task 14: 设置页 ✅

**Recommended Skill:** `superpowers:test-driven-development`（ViewModel 逻辑先写测试）

**Files:**
- Create: `src/SteamSideload.App/ViewModels/SettingsViewModel.cs`
- Create: `src/SteamSideload.App/Views/SettingsView.xaml`、`SettingsView.xaml.cs`
- Test: `tests/SteamSideload.Core.Tests/SettingsViewModelTests.cs`（放在 Core.Tests 里，因为引用了 App 的 VM 需要 `InternalsVisibleTo` 或改放 `tests/SteamSideload.App.Tests`——采用后者）

**Interfaces:**
- Consumes: `IPresetStore`、`ISteamLocator`、`IDialogService`
- Produces:
  ```csharp
  public sealed partial class SettingsViewModel : ObservableObject {
      public SettingsViewModel(IPresetStore store, ISteamLocator locator, IDialogService dialogs);
      [ObservableProperty] private string steamInstallPath;
      [ObservableProperty] private string defaultLibraryPath;
      [ObservableProperty] private string steamId64;
      public ObservableCollection<string> LibraryCandidates { get; }
      [RelayCommand] private void Detect();
      [RelayCommand] private void Save();
      public string? Validate();     // 返回中文错误，null 表示通过
  }
  ```

- [ ] **Step 1: 写会失败的测试**（新建 `tests/SteamSideload.App.Tests` 工程引用 App）

```csharp
[Fact]
public void Detect_FillsCandidatesFromLocator()
{
    var locator = new FakeLocator(new SteamEnvironment(@"C:\Steam", @"C:\Steam\steam.exe",
        new[] { new LibraryInfo(@"C:\Steam", @"C:\Steam\steamapps") }));
    var vm = new SettingsViewModel(new FakeStore(), locator, new FakeDialogs());

    vm.DetectCommand.Execute(null);

    Assert.Equal(@"C:\Steam", vm.SteamInstallPath);
    Assert.Equal(@"C:\Steam", vm.DefaultLibraryPath);
    Assert.Single(vm.LibraryCandidates);
}

[Theory]
[InlineData("", @"D:\Lib", "76561198000000000", "Steam 安装路径")]
[InlineData(@"C:\Steam", "", "76561198000000000", "默认库路径")]
[InlineData(@"C:\Steam", @"D:\Lib", "123", "17 位")]
public void Validate_ReportsFirstProblem(string install, string lib, string id, string expectedFragment) =>
    Assert.Contains(expectedFragment, new SettingsViewModel(new FakeStore(), new FakeLocator(), new FakeDialogs())
    { SteamInstallPath = install, DefaultLibraryPath = lib, SteamId64 = id }.Validate());
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test tests/SteamSideload.App.Tests`
Expected: FAIL

- [ ] **Step 3: 实现 ViewModel 与视图**

`Detect()` 调 `locator.Detect()` 填三字段（已有值不覆盖，除非为空）；`Save()` 先 `Validate()`，失败 `dialogs.Info`，成功写回 `store` 并提示。视图三组输入 + "自动探测" 与 "保存" 按钮，库路径用 `ComboBox`（可编辑）+ 文件夹浏览按钮。

- [ ] **Step 4: 运行测试 + 手工验证**

Run: `dotnet test tests/SteamSideload.App.Tests` → PASS
Run: `dotnet run --project src/SteamSideload.App` → 设置页能探测本机 Steam，保存后重启程序值仍在。

- [ ] **Step 5: 提交**

```bash
git add -A && git commit -m "feat(app): add settings page with steam detection"
```

---

### Task 15: 自定义页表单与预设管理 ✅

**Recommended Skill:** `superpowers:test-driven-development`（ViewModel 先测）

**Files:**
- Create: `src/SteamSideload.App/ViewModels/PresetItemViewModel.cs`
- Create: `src/SteamSideload.App/ViewModels/CustomManifestViewModel.cs`（表单/预设部分）
- Create: `src/SteamSideload.App/Views/CustomManifestView.xaml`、`CustomManifestView.xaml.cs`
- Test: `tests/SteamSideload.App.Tests/CustomManifestViewModelTests.cs`

**Interfaces:**
- Consumes: `IPresetStore`、`IDialogService`、`IFilePickerService`、`PlaceholderNameValidator`
- Produces:
  ```csharp
  public sealed partial class CustomManifestViewModel : ObservableObject {
      public CustomManifestViewModel(IPresetStore store, IDialogService dialogs, IFilePickerService files, IClipboardService clipboard, /* Task 16 依赖 */ IAppManifestWriter writer, ILibraryScanner scanner, ISteamProcessGuard guard, ISteamDbClient steamDb, ILogSink log, TimeProvider clock);
      public ObservableCollection<PresetItemViewModel> Presets { get; }
      [ObservableProperty] private PresetItemViewModel? selectedPreset;
      public CustomManifestPreset Form { get; }                 // 表单镜像，逐字段 ObservableProperty 暴露
      public bool IsDirty { get; }
      public IReadOnlyDictionary<string,string> FieldErrors { get; }  // 字段名 → 中文错误
      public bool CanGenerate { get; }                          // !IsDirty && FieldErrors 为空 && 全局配置完整
      [RelayCommand] private void NewPreset();
      [RelayCommand] private void SaveAsPreset();
      [RelayCommand] private void RenamePreset();
      [RelayCommand] private void DeletePreset();
      public bool TrySwitchPreset(PresetItemViewModel target);   // 脏检查，返回是否切换
      public void LoadSettings(AppSettings settings);
  }
  ```

- [ ] **Step 1: 写会失败的测试**

```csharp
[Fact]
public void LoadSettings_CreatesDefaultPresetWhenEmpty()
{
    var vm = NewVm(store: new FakeStore(new AppSettings()));
    vm.LoadSettings(new AppSettings());
    Assert.Single(vm.Presets);
    Assert.Equal("默认", vm.Presets[0].Name);
    Assert.Same(vm.Presets[0], vm.SelectedPreset);
}

[Fact]
public void TrySwitchPreset_WhenDirtyAndUserCancels_KeepsSelection()
{
    var settings = new AppSettings();
    settings.Presets.Add(new CustomManifestPreset { Name = "A", AppId = "1" });
    settings.Presets.Add(new CustomManifestPreset { Name = "B", AppId = "2" });
    var vm = NewVm(store: new FakeStore(settings), dialogs: new FakeDialogs { ConfirmResult = false });
    vm.LoadSettings(settings);
    vm.AppId = "999";     // 弄脏

    Assert.False(vm.TrySwitchPreset(vm.Presets[1]));
    Assert.Equal("A", vm.SelectedPreset!.Name);
    Assert.Equal("999", vm.AppId);
}

[Fact]
public void FieldErrors_RejectsNonNumericAppId()
{
    var vm = NewVm();
    vm.LoadSettings(new AppSettings());
    vm.AppId = "abc";
    Assert.Contains("数字", vm.FieldErrors["AppId"]);
    Assert.False(vm.CanGenerate);
}

[Fact]
public void NewPreset_RejectsDuplicateNameCaseInsensitively()
{
    var dialogs = new FakeDialogs { PromptResult = "默认" };
    var vm = NewVm(dialogs: dialogs);
    vm.LoadSettings(new AppSettings());

    vm.NewPresetCommand.Execute(null);

    Assert.Single(vm.Presets);
    Assert.Single(dialogs.Infos);     // 提示重名
}
```

`FakeDialogs` 需要 `PromptResult`/`ConfirmResult`/`Infos`/`Prompts`（新增 `string? Prompt(string title, string defaultText)` 到 `IDialogService`）。

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test tests/SteamSideload.App.Tests --filter CustomManifestViewModelTests`
Expected: FAIL

- [ ] **Step 3: 实现 ViewModel**

`Form` 与 `Presets` 的同步规则：编辑任一字段 → `IsDirty=true`；`TrySwitchPreset` 脏则弹确认，取消则回滚 `SelectedPreset`；`Save`/生成成功 → 写回当前预设、`IsDirty=false`、`store.Save`。`FieldErrors` 在字段变更时重算（AppID/DepotID/BuildID/Manifest 数字、显示名/安装目录非空、占位名走 `PlaceholderNameValidator`，留空视为"将使用 `<显示名>.exe`"不报错）。

- [ ] **Step 4: 实现视图**

按 Spec §11.1 的 9 个区块排布；表单字段用 `TextBox Text="{Binding AppId, UpdateSourceTrigger=PropertyChanged}"`；错误提示用字段下方 `TextBlock`（`Visibility` 绑 `FieldErrors.HasError`）；按钮绑 `Command`；`CanGenerate` 绑生成按钮 `IsEnabled`。启动器路径超链接「打开游戏启动器」在路径无效时置灰。

- [ ] **Step 5: 运行测试 + 手工验证**

Run: `dotnet test tests/SteamSideload.App.Tests` → PASS
Run: `dotnet run --project src/SteamSideload.App` → 新建/改名/删除/切换预设正常，脏切换弹确认，错误字段标红。

- [ ] **Step 6: 提交**

```bash
git add -A && git commit -m "feat(app): add custom manifest form and preset management"
```

---

### Task 16: 生成流程 ✅

**Recommended Skill:** `superpowers:test-driven-development`（编排逻辑先测）

**Files:**
- Modify: `src/SteamSideload.App/ViewModels/CustomManifestViewModel.cs`
- Test: `tests/SteamSideload.App.Tests/GenerateFlowTests.cs`

**Interfaces:**
- Consumes: `IAppManifestWriter`、`ILibraryScanner`、`ISteamProcessGuard`、`ILogSink`
- Produces:
  ```csharp
  // CustomManifestViewModel 增加
  [RelayCommand] private Task GenerateAsync();
  public string ResolvedLibraryPath { get; }   // TargetLibraryPath ?? 全局 DefaultLibraryPath
  public bool CanGenerate { get; }             // 见 Task 15，生成期间额外为 false
  ```

- [ ] **Step 1: 写会失败的测试**

```csharp
[Fact]
public async Task Generate_BlocksWhenSteamRunningAndUserDeclines()
{
    var writer = new FakeWriter();
    var vm = NewVm(writer: writer, guard: new FakeGuard(running: true), dialogs: new FakeDialogs { ConfirmResult = false });
    await FillValidForm(vm);

    await vm.GenerateCommand.ExecuteAsync(null);

    Assert.Null(writer.LastCall);
    Assert.Contains(vm.Log.Lines, l => l.Contains("Steam"));
}

[Fact]
public async Task Generate_WritesAcfAndPlaceholderWhenClean()
{
    var writer = new FakeWriter();
    var vm = NewVm(writer: writer, guard: new FakeGuard(running: false));
    await FillValidForm(vm);

    await vm.GenerateCommand.ExecuteAsync(null);

    Assert.NotNull(writer.LastCall);
    Assert.Equal(@"D:\SteamLibrary", writer.LastCall!.Value.LibraryPath);
    Assert.Contains(vm.Log.Lines, l => l.Contains("appmanifest_3513350.acf"));
}

[Fact]
public async Task Generate_AsksBeforeOverwritingExistingAppId()
{
    var scanner = new FakeScanner(new[] { new InstalledApp("3513350", "Wuthering Waves", @"D:\SteamLibrary\steamapps\appmanifest_3513350.acf") });
    var dialogs = new FakeDialogs { ConfirmResult = false };
    var writer = new FakeWriter();
    var vm = NewVm(writer: writer, scanner: scanner, dialogs: dialogs);
    await FillValidForm(vm);

    await vm.GenerateCommand.ExecuteAsync(null);

    Assert.Null(writer.LastCall);
    Assert.Contains(dialogs.Confirms, c => c.Contains("Wuthering Waves"));
}

[Fact]
public async Task Generate_UsesPresetLibraryOverride()
{
    var writer = new FakeWriter();
    var vm = NewVm(writer: writer);
    await FillValidForm(vm);
    vm.TargetLibraryPath = @"E:\OtherLib";

    await vm.GenerateCommand.ExecuteAsync(null);

    Assert.Equal(@"E:\OtherLib", writer.LastCall!.Value.LibraryPath);
}
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test tests/SteamSideload.App.Tests --filter GenerateFlowTests`
Expected: FAIL

- [ ] **Step 3: 实现 `GenerateAsync`**

顺序（对应 Spec §9）：校验 → 解析库路径（预设覆盖全局）→ `IsValidLibrary` 检查 → `guard.IsSteamRunning()` 阻断（确认可强制）→ `scanner.Scan` 冲突确认 → ACF 已存在则确认覆盖 → `dialogs.Confirm` 预览清单（ACF 路径 / 占位 exe 路径 / 备份目标） → `writer.Write(..., new WriteOptions(true, true))` → 逐项 `log.Info` → 成功提示"请重启 Steam"并把引导卡推进到第②步。异常统一 `log.Error` + `dialogs.Info(ex.Message)`。

- [ ] **Step 4: 运行测试确认通过**

Run: `dotnet test tests/SteamSideload.App.Tests`
Expected: PASS

- [ ] **Step 5: 手工验证真机一次**

用鸣潮参数生成到真实库 → 重启 Steam → 库中出现条目（结论回填 Spec §8）。

- [ ] **Step 6: 提交**

```bash
git add -A && git commit -m "feat(app): orchestrate manifest generation with safety checks"
```

---

### Task 17: SteamDB 获取与辅助动作 ✅

**Recommended Skill:** `superpowers:test-driven-development`（VM 逻辑先测）

**Files:**
- Modify: `src/SteamSideload.App/ViewModels/CustomManifestViewModel.cs`
- Test: `tests/SteamSideload.App.Tests/AuxiliaryActionsTests.cs`

**Interfaces:**
- Consumes: `ISteamDbClient`、`IClipboardService`、`IFilePickerService`
- Produces:
  ```csharp
  [RelayCommand] private Task FetchFromSteamDbAsync();
  [RelayCommand] private void CopyLaunchCommand();
  [RelayCommand] private void OpenLauncher();
  public bool IsFetching { get; }
  public bool CanCopyCommand { get; }    // GameExecutablePath 非空
  public bool CanOpenLauncher { get; }   // LauncherExecutablePath 非空且文件存在
  ```

- [ ] **Step 1: 写会失败的测试**

```csharp
[Fact]
public async Task Fetch_FillsFiveFields()
{
    var db = new FakeSteamDb(new DepotInfo("Wuthering Waves", "Wuthering Waves", "launcher.exe", "26726998", "7140971755236343187"));
    var vm = NewVm(steamDb: db);
    vm.LoadSettings(new AppSettings());
    vm.AppId = "3513350"; vm.DepotId = "3513351";

    await vm.FetchFromSteamDbCommand.ExecuteAsync(null);

    Assert.Equal("Wuthering Waves", vm.DisplayName);
    Assert.Equal("Wuthering Waves", vm.InstallDir);
    Assert.Equal("launcher.exe", vm.PlaceholderFileName);
    Assert.Equal("26726998", vm.BuildId);
    Assert.Equal("7140971755236343187", vm.Manifest);
}

[Fact]
public async Task Fetch_KeepsPlaceholderWhenExecutableMissing()
{
    var db = new FakeSteamDb(new DepotInfo("Tool", "Tool", "", "5", "9"));
    var vm = NewVm(steamDb: db);
    vm.LoadSettings(new AppSettings());
    vm.AppId = "1"; vm.DepotId = "2"; vm.PlaceholderFileName = "my.exe";

    await vm.FetchFromSteamDbCommand.ExecuteAsync(null);

    Assert.Equal("my.exe", vm.PlaceholderFileName);
    Assert.Contains("手填", vm.FieldErrors["PlaceholderFileName"]);
}

[Fact]
public async Task Fetch_AsksBeforeOverwritingFilledFields()
{
    var dialogs = new FakeDialogs { ConfirmResult = false };
    var db = new FakeSteamDb(new DepotInfo("New", "New", "n.exe", "5", "9"));
    var vm = NewVm(steamDb: db, dialogs: dialogs);
    vm.LoadSettings(new AppSettings());
    vm.AppId = "1"; vm.DepotId = "2"; vm.DisplayName = "旧名字";

    await vm.FetchFromSteamDbCommand.ExecuteAsync(null);

    Assert.Equal("旧名字", vm.DisplayName);
    Assert.Single(dialogs.Confirms);
}

[Fact]
public void CopyLaunchCommand_PutsQuotedCommandInClipboard()
{
    var clipboard = new FakeClipboard();
    var vm = NewVm(clipboard: clipboard);
    vm.LoadSettings(new AppSettings());
    vm.GameExecutablePath = @"D:\Game\a.exe";
    vm.LaunchArguments = "-krqlv=uhd";

    vm.CopyLaunchCommandCommand.Execute(null);

    Assert.Equal(@"""D:\Game\a.exe"" -krqlv=uhd %command%", clipboard.Text);
}
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test tests/SteamSideload.App.Tests --filter AuxiliaryActionsTests`
Expected: FAIL

- [ ] **Step 3: 实现三个命令**

`Fetch`：`IsFetching=true` → 10 秒 `CancellationTokenSource` → `steamDb.FetchAsync` → 为 null 则提示"无法获取，请到 steamdb.info/app/{appId}/depots/ 手动查询"→ 否则按"有空字段直接填、有值字段需确认"规则写入。`CopyLaunchCommand`：`LaunchCommandBuilder.Build` + `clipboard.SetText` + 日志。`OpenLauncher`：`Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true, WorkingDirectory = dir })`，路径无效则走 `files.PickExecutable`。

- [ ] **Step 4: 运行测试确认通过**

Run: `dotnet test tests/SteamSideload.App.Tests`
Expected: PASS

- [ ] **Step 5: 提交**

```bash
git add -A && git commit -m "feat(app): add steamdb fetch, command copy and launcher launch"
```

---

### Task 18: 端到端验收与文档收尾 ⚠️ 真机验收待用户执行

**Recommended Skill:** `superpowers:verification-before-completion`

**Files:**
- Create: `README.md`
- Modify: `docs/design/steam-sideload-v1.md`（回填 §8 实测结论与状态）
- Create: `docs/acceptance/2026-12-01-v1-acceptance.md`

**Interfaces:**
- Consumes: 全部
- Produces: 可发布的 `dotnet publish -c Release -r win-x64 --self-contained false` 产物 + 验收记录

- [ ] **Step 1: 跑全量测试**

Run: `dotnet test`
Expected: 全部 PASS（Core + App 两个测试工程）

- [ ] **Step 2: 发布并手测发布版**

Run: `dotnet publish src/SteamSideload.App -c Release -r win-x64 --self-contained false -o publish`
Expected: `publish\SteamSideload.exe` 存在；双击能打开且日志写入 `%LOCALAPPDATA%\SteamSideload\logs`。

- [ ] **Step 3: 执行 Spec §14 的 8 条手测清单**

逐条执行并记录实际结果（通过/失败 + 现象）。任何一项失败：回到对应任务补测试与修复，不跳过。

- [ ] **Step 4: 回填实测结论**

把三项 ACF 实测结论写入 Spec §8 对应位置，如果因此改了模板，回到 Task 2/5 补测试并重跑全量测试。

- [ ] **Step 5: 写 README 与验收记录**

README 包含：一句话定位、五步使用流程（含"必须粘贴启动选项"）、系统要求（Windows 10 1809+ / .NET 8 Desktop Runtime）、常见问题（Steam 运行中被阻断、库里显示"安装"、提示缺 `launcher.exe`）、免责声明（仅修改本机 Steam 数据文件、不支持盗版分发）。验收记录写入实际日期与机器环境。

- [ ] **Step 6: 提交**

```bash
git add -A && git commit -m "docs: add readme, acceptance record and measured acf findings"
```

---

## Self-Review

**Spec 覆盖检查**

| Spec 章节 | 覆盖任务 |
|---|---|
| §2 表单 11 字段 / 预设 CRUD / SteamDB 填充 / 生成 / 复制命令 / 打开启动器 / 设置三项 / 日志 | 2, 5, 6, 10, 11, 12, 14, 15, 16, 17 |
| §5 架构与依赖、分层约束 | 1, 13 |
| §6 数据模型与存储 | 10 |
| §7 接口契约 | 2–12 逐条定义 |
| §8 ACF 模板与实测项 | 2, 5, 18 |
| §9 生成流程 7 步 | 16 |
| §10 校验规则 | 3, 15 |
| §11 UI | 13, 14, 15 |
| §12 日志与异常 | 12, 13（全局兜底在 13 的 App.xaml.cs） |
| §13 风险 | 5, 9, 16 |
| §14 测试与手测 | 各任务 + 18 |
| §15 命名与分发 | 1（命名空间）、18（publish） |
| §16 后续版本 | 不做（已在 Spec 记录） |

**发现并已修正的缺口**

- Spec §10 未列 Windows 保留名（`CON`/`NUL`/`COM1`）→ 已在 Task 3 加入校验与 4 个用例，并回写 Spec §10。
- Spec 未定义"日志接口"与"时间源"→ Task 8 定义 `ILogSink`，Task 5/12 引入 `TimeProvider` 以便测试备份保留与按天日志。
- Spec 未定义 `IDialogService` 的文本输入（重命名预设需要）→ Task 15 增加 `Prompt(title, defaultText)`。

**类型一致性**：`WriteOptions`/`WriteOutcome`/`PlaceholderOutcome`/`InstalledApp`/`LibraryInfo`/`DepotInfo`/`CustomManifestPreset` 全程同名同形；VM 属性 `AppId`/`DepotId`/`DisplayName`/`InstallDir`/`PlaceholderFileName`/`GameExecutablePath`/`LauncherExecutablePath`/`LaunchArguments`/`TargetLibraryPath` 与预设字段一一对应。
