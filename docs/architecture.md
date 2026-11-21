# 架构

四层结构、8 个域、以及**实测**的依赖方向。所有数字与依赖结论都由 `§7` 的命令重算得出，
不是设计意图。

---

## 1. 四层

| 层 | 路径 | 文件数 | 代码行数 | 语言 |
|---|---|---:|---:|---|
| 应用 | `src/mpvw-app/` | 418 | 105217 | C# + XAML |
| 原生 | `src/mpvw-native/` | 60 | — | C++/WinRT |
| 投影 | `src/mpvw-native-projection/` | 2 | — | csproj + README |
| 配置 | `data/` | 58 | — | mpv 配置 / Lua / VBS |
应用层的 105217 行只数 `.cs` / `.xaml`（319 个文件）；`README.md`、`.editorconfig`、`NativeMethods.*`、manifest、csproj 不计入。
`src/mpvw-native/` 的代码行数不统计：它由生成文件与手写文件混在一起（`MpvPlayer.cpp` 单文件
103676 字节），手写与生成无法用路径区分，任何数字都会误导。

### 1.1 应用层（`src/mpvw-app/`）

承载全部 UI 与业务逻辑。目标框架 `net10.0-windows10.0.26100.0`，`PublishAot=true`、
`PublishTrimmed=true`（`src/mpvw-app/mpv-winui.csproj:19-20`；Debug 下 `PublishTrimmed`
被显式关掉，见 `:297-298`），**因此反射是受限的**：新增序列化必须走
`JsonSerializerContext`，新增图标必须走生成器。

**禁止**：

| 禁止 | 原因（来自代码） |
|---|---|
| 在 `Infrastructure/` 里引用任何 `Domains.*` | `Infrastructure` 是所有域与 `Shell` 的叶子依赖；加一条反向引用就形成环，且 `SpringMath.cs`、`AtomicFile.cs`、`FileService.cs` 已被链接进测试工程，反向依赖会立刻让测试工程编译失败 |
| 在 `Lexicon/` 里引用任何域 | `Lexicon` 实测出度为 0（`§3`），它是纯词汇表；`LanguageManager.cs:26,71` 只用 `System.AppContext.BaseDirectory` |
| 在 `Platform/` 里引用任何域 | `Platform` 实测只有 1 条出边指向 `Infrastructure`，`ActivationService.cs:1,3`、`ConfigDeployer.cs:8`、`FileService.cs:7` 是全部 |
| 直接 `new` 第二个 `mpv_winrt.MpvPlayer` | 唯一例外是 `MpvPreviewer`（缩略图预览），它由原生层自己管理；应用侧只允许经 `MpvPlayer` 一个实例 |
| 在 XAML 注释里写 `--` | 触发 `WMC9997`，`tools/check-xaml.py` 在构建前拦截 |

### 1.2 原生层（`src/mpvw-native/`）

C++/WinRT 组件，宿主 libmpv。两个运行时类：`MpvPlayer`（播放器）、`MpvPreviewer`（缩略图预览，
独立第二实例）。IDL 在 `MpvPlayer.idl` + `Types/*.idl`(11) + `Events/*.idl`(12)。

**禁止**：

| 禁止 | 原因（来自代码） |
|---|---|
| 在 `Types/` 或 `Events/` 的 `import` 里写相对自身的路径 | MIDL 相对**项目目录**解析，不是相对导入文件；`Types/MpvTrack.idl` 必须写 `"Types/TrackType.idl"` |
| 删除已声明但未 raise 的事件 | `tools/check-winrt-events.py` 明确把它们当 ABI 而非死代码；实测 8 个属于此类（`§6`） |
| 在 `MpvPlayer::Initialize` 之外设置 `config-dir` 或 `config` | `MpvPlayer.cpp:249-250` 是唯一设定点；`InitializeForPreview` 走 `config=no`（`:338`），预览器不该读用户配置 |
| 用 `dotnet build` 构建这一层 | `VCTargetsPath` 是 Visual Studio 组件（`MSB4278`），只能走 `build.ps1` 里的 MSBuild |

### 1.3 投影层（`src/mpvw-native-projection/`）

**只有两个文件**：`mpv-winrt-projection.csproj` 和一份两行的 `README.md`。
它的作用是**把 C++ 组件的 winmd 投影成 .NET 程序集并打成 nupkg**，让 `dotnet` 侧无需
MSBuild 就能引用原生组件。

关键事实（都来自 csproj）：

- `CsWinRTIncludes=mpv_winrt`、`CsWinRTGenerateAotProjection=true`（`:8,11`）——AOT 投影。
- 默认**不**通过 `ProjectReference` 构建 C++，而是读 `..\bin\<arch>\<config>\mpv_winrt\mpv_winrt.winmd`（`:59-63`）。
  原因写在 csproj 注释里：`mpv-winrt-test` 引用本工程，无条件的 C++ 引用会让
  `dotnet test` 永远跑不起来。
- 唯一的消费者是 `tests/native/mpv-winrt-test.csproj:27`。**应用工程不引用它**——应用直接
  `<Reference Include="mpv_winrt.winmd">`（`mpv-winui.csproj:167-168`）。

**禁止**：往这一层加第二个项目或加代码。它是投影管道，不是功能层。

### 1.4 配置层（`data/`）

mpv 的配置树，首次运行由 `ConfigDeployer` 部署到 `%LOCALAPPDATA%\mpv-winui\mpv-winui\mpv`。
细节见 [`deploy-layout.md`](deploy-layout.md)；优先级模型见 [`mpv-conf.md`](mpv-conf.md)。

**禁止**：

| 禁止 | 原因（来自代码） |
|---|---|
| 用程序重写 `mpv.conf` 全文 | 它是 `data/mpv.conf` 那份手工中文注释的资产，程序只允许改标记块内部（`ManagedMpvConfig.cs:14-28`） |
| 把 `mpv.conf` / `input.conf` / `menus.json` / `custom_menu.json` / `saved-props.json` / `recent.json` / `deploy-config.ps1` 加进 `ConfigDeployer` 的刷新范围 | 它们在 `UserOwnedFiles`（`ConfigDeployer.cs:57-61`），一旦存在就永不被覆盖；移除它们会让用户手改永久丢失 |
| 让 `script-opts/` 跟随 `data/` 刷新 | `UserOwnedDirs`（`ConfigDeployer.cs:67`），设置窗口会写这些文件 |

---

## 2. 8 个域

行数按「数 `\n`，末尾无换行 +1」统计，命令见 `§7`。

| 域 | 文件 | 代码行 | 负责 | 不负责 |
|---|---:|---:|---|---|
| `Settings` | 66 | 28791 | 设置树构建、选项渲染、依赖门控、布局定制 | `mpv.conf` 文本编辑（那是 `MpvConf`）；设置的持久化存储本身（那是 `SettingsModel`） |
| `Playback` | 88 | 38880 | 播放页全部 UI、控制栏三套皮肤、PiP、缩略图预览、库视图、音频可视化 | 库文件夹的持久化（`SettingsModel`）；mpv 命令的真正执行（`mpv_winrt`）；媒体元数据解析（`MediaInfo`） |
| `MpvConf` | 29 | 7945 | 读写/解析 `mpv.conf`、托管块所有权判定、schema 模型、`script-opts` 写入 | 把设置值翻译成 mpv 命令（`Settings`→`MpvSettings`）；界面渲染（`Settings`） |
| `SettingsModel` | 16 | 5380 | `AppSettings` 属性、注册表/ApplicationData 存储、值编解码 | 呈现，以及任何 mpv 映射 |
| `Menu` | 18 | 2007 | 菜单栏构建、菜单编辑器、`menu.conf` 读写 | 菜单项的本地化文案（`Lexicon`） |
| `MediaInfo` | 6 | 745 | MediaInfo 报告模型与窗口 | 播放、封面之外的媒体读取 |
| `Playlist` | 11 | 1532 | 稍后观看 / 播放历史的解析与两个控件，命名播放列表的 `.m3u` 读写与存储 | 队列本体（那是 mpv 的 `playlist` 属性，由 `Playback` 呈现） |
| `Library` | 8 | 1802 | 库条目类型定义（`VideoLibraryTypes.cs`），歌曲/专辑标签的编辑窗口与标签写回（`SongTag*`、`AlbumTag*`） | 库视图与库文件夹扫描（那是 `Playback`）；标签值的持久化（那是 `SettingsModel`） |

### 2.1 域之间的边界（实测）

按 `§3` 的边表：

- `Library` 被 `Playback` 依赖 6 个文件，而它自己依赖 `Playback` 1 个文件
  （`VideoLibraryTypes.cs:3` 的 `using mpv_winui.Domains.Playback;`）。这是**一个真实的环**，
  见 `§3.1`。
- `Playlist` 与 `MediaInfo` 只依赖 `Infrastructure`（`Playlist` 另有 1 条到 `Platform`）。
  它们是叶子域。
- `Menu` 依赖 `Platform`(4) + `Infrastructure`(3) + `Lexicon`(1)，不依赖任何其他域。
- `SettingsModel` 只依赖 `Platform`(2) + `Infrastructure`(1)：**它不认识任何 UI 域**。
  这是「设置存储可以独立测试」的结构基础。

### 2.2 非域层

| 路径 | 文件 | 代码行 | 职责 |
|---|---:|---:|---|
| `Infrastructure/` | 40 | 4161 | `Common`（原子写、日志、窗口基类、图标）、`Controls`、`Converters`、`Motion` |
| `Platform/` | 14 | 2566 | `Activation`（文件关联/协议）、`AppModel`（打包判定）、`FileSystem`（路径、部署）、`Win32`（钩子、窗口） |
| `Lexicon/` | 10 | 3814 | `AppLang` 词汇表（2330 个属性）+ 语言加载 |
| `Shell/` | 8 | 4816 | `MainWindow`、`AppContext`（唯一全局出口） |
| 应用根 | 418−319 = 99 | — | `App.xaml(.cs)`、`Program.cs`、manifest、csproj、资源（`Assets/`、`Languages/`、`Menus/`、`Styles/`、`Themes/`）。这一行是**文件数差额**，不是代码量 |

`Shell` 命名空间是 `mpv_winui`（不是 `mpv_winui.Shell`），因此 `AppContext` 是不带
子命名空间前缀的全局类型。`§3` 的脚本把它归到 `(root)`，读数时注意。

---

## 3. 依赖方向（实测）

方法：对 `src/mpvw-app` 下每个 `.cs`/`.xaml` 去掉注释后，提取 `using mpv_winui.*` 与
全限定的 `mpv_winui.*` 引用，按**目录**归并成边。命令见 `§7`。

```
Lexicon      (out=0)  ◀───────────────────────────────────────
                              ▲
Infrastructure(out=3) ◀── Platform(out=5) ◀── SettingsModel(out=2)
      ▲   ▲                    ▲                    ▲
      │   └────────────────────┴────────────────────┘
      │
   Playlist(out=2)      MediaInfo(out=1)
      ▲
      │
   Library(out=4) ──▶ Playback(out=11) ──▶ Menu, MpvConf, Settings, SettingsModel, Playlist
      ▲                    │
      └────────────────────┘                 Settings(out=6)
                                                   │
                                                   ▼
                                          Playback, MpvConf, Lexicon, SettingsModel

Shell(out=9) ──▶ Settings, Playback, MpvConf, SettingsModel, MediaInfo, Menu, Lexicon,
                 Infrastructure, Platform
```

边表（`from -> to : 文件数`）：

| from | to | 文件 |
|---|---|---:|
| `Shell` | `Playback` | 3 |
| `Shell` | `MpvConf` | 2 |
| `Shell` | `Lexicon` | 2 |
| `Shell` | `Platform` | 2 |
| `Shell` | `Settings` / `SettingsModel` / `MediaInfo` / `Menu` | 各 1 |
| `Shell` | `Infrastructure` | 5 |
| `Settings` | `Infrastructure` | 24 |
| `Settings` | `Platform` | 17 |
| `Settings` | `Lexicon` | 15 |
| `Settings` | `Playback` | 14 |
| `Settings` | `MpvConf` | 5 |
| `Settings` | `SettingsModel` | 5 |
| `Playback` | `Infrastructure` | 40 |
| `Playback` | `Platform` | 10 |
| `Playback` | `Playlist` | 8 |
| `Playback` | `Library` | 6 |
| `Playback` | `Settings` | 6 |
| `Playback` | `SettingsModel` | 2 |
| `Playback` | `Menu` / `MpvConf` | 各 1 |
| `Playback` | `Lexicon` | 1 |
| `MpvConf` | `Infrastructure` | 8 |
| `MpvConf` | `Platform` | 5 |
| `MpvConf` | `SettingsModel` | 4 |
| `MpvConf` | `Settings` | 2 |
| `Menu` | `Platform` 4, `Infrastructure` 3, `Lexicon` 1 | |
| `MediaInfo` | `Infrastructure` | 3 |
| `Playlist` | `Infrastructure` 5, `Platform` 1 | |
| `Library` | `Infrastructure` 3, `Platform` 2, `Playback` 1, `Lexicon` 1 | |
| `SettingsModel` | `Platform` 2, `Infrastructure` 1 | |
| `Platform` | `Infrastructure` | 5 |
| `Infrastructure` | `Platform` | 3（`LoggerHelper.cs`、`UpdateChecker.cs`、`WindowStyleManager.cs`） |

### 3.1 真实的环

| 环 | 方向与规模 | 证据 |
|---|---|---|
| `Playback` ⇄ `Settings` | 14 : 6 | `SettingsPage.*.cs` 引 `Domains.Playback`；`PlayerControl.*.cs` 引 `Domains.Settings.Controls` / `SettingsModel` |
| `Playback` ⇄ `MpvConf` | 1 : 6 | `MpvPlayerPage_PlayControl.cs:4` 反引；`Settings`→`MpvConf` 5 条闭合 |
| `Infrastructure` ⇄ `Platform` | 3 : 5 | `LoggerHelper.cs`、`UpdateChecker.cs`、`WindowStyleManager.cs` 引 `Platform`；`ActivationService.cs`、`ConfigDeployer.cs`、`FileService.cs`、`Win32/Win32WindowHelper.cs`、`Win32/WindowsManager.cs` 引 `Infrastructure`（后两个是自引用，见 §3.2） |
| `Library` ⇄ `Playback` | 1 : 6 | `VideoLibraryTypes.cs:3` |

**`MpvConf` 与 `Settings` 之间不是环**：脚本读数给出 `MpvConf → Settings` 2 条，但两条
都是未使用的 using（§3.2），真实出度为 0。

**这些环都是成立的、有意的**，不是待修的缺陷：C# 的 `partial class` 让
`SettingsPage` 与 `PlayerControl` 在物理上必须互相看见（设置页要驱动播放器的实时预览，
控制栏要读设置模型）。**但新代码不应加深它们**——加点对点的
`Infrastructure`/`SettingsModel` 依赖优先于加跨域依赖。

### 3.2 已知的清理项

`Platform/Win32/` 下两个文件声明的命名空间在 `Infrastructure` 里：

| 文件 | 目录 | 声明的命名空间 |
|---|---|---|
| `Platform/Win32/Win32WindowHelper.cs:8` | `Platform/Win32` | `mpv_winui.Infrastructure.Common.Utils` |
| `Platform/Win32/WindowsManager.cs:7` | `Platform/Win32` | `mpv_winui.Infrastructure.Common.View` |

后果：`§3` 的脚本会把它们算成 `Platform -> Infrastructure` 的边，而实际是**自引用**。
去掉这两条后的真实 `Platform -> Infrastructure` 边是 3 条（上表已按真实值写）。
两个文件的命名空间与它们的目录不一致。改名会牵动 `Infrastructure/Common/README.md`
列出的公开接口，因此保持现状。

同类残留还有一处，方向相反且**影响结论**：`Domains/MpvConf/` 的两个文件保留
`using mpv_winui.Domains.Settings;`（`MpvConfEditorPage.xaml.cs:9`、
`MpvConfTextWindow.xaml.cs:9`），但正文不引用该命名空间的任何类型。上表那 2 条
`MpvConf → Settings` **全部**来自这两个未使用的 using，所以 `MpvConf ⇄ Settings`
不是一个真实的环——去掉它们，`MpvConf` 对 `Settings` 的出度为 0。环表按实测列出，
但这一条要按「脚本读数」而非「真实依赖」理解。

---

## 4. 与 `data` 配置层的分工

| 谁 | 读什么 | 写什么 | 时机 |
|---|---|---|---|
| `ConfigDeployer`（C#） | `data/` 全树 | `%LOCALAPPDATA%\mpv-winui\mpv-winui\mpv` | 每次启动，`AppContext.Init` 与首次 `MpvPlayerPage.CreateAsync` 各一次 |
| `ManagedMpvConfig`（C#） | 部署后的 `mpv.conf` | `mpv.conf` 的两个标记块 | 启动 + 任何设置改动（合并写） |
| `MpvSettings.LoadFromConfig`（C#） | 部署后的 `mpv.conf` | 内存中的 `AppSettings` | 启动 + `MpvConfWatcher` 触发时 |
| `MpvConfOverrides`（C#） | 部署后的 `mpv.conf` | 无（只读判定） | 每次写入前后 |
| `PluginConfigWriter`（C#） | `AppSettings` | `script-opts/*.conf` | 启动 + 设置改动 |
| `mpv`（原生） | 部署后的整个配置目录 | `_cache/`、`watch_later/`、截图 | 运行期 |

**用户覆盖规则**（三条，按优先级）：

1. 用户手改 `mpv.conf` 标记块**之外**的任何活动行 → 该选项归用户，程序不写、不下发。
2. 用户手改托管块**内**某行（与上次记录不一致）→ 该行原样保留，该项归用户。
3. 其余 → 程序拥有。未改动的 body 行（与打包模板逐字相同）也算程序拥有，不重复写入托管块。

判定按**整行文本**而非选项名（`script-opts=a=b` 每行都解析成 `script-opts`）。详见
[`mpv-conf.md`](mpv-conf.md)。

**部署时机**：`ConfigDeployer.EnsureDeployed` 是**同步**的，且在 `MpvSettings.LoadFromConfig`
之前——配置层必须在任何写入之前落盘（`AppContext.cs:105-136`）。

---

## 5. 域 README 与本文的关系

`src/mpvw-app/DOMAINS.md` 与 15 份域/层 `README.md` 是**索引**，不是契约。
与本文冲突时以本文与代码为准。它们不参与构建、不被任何检查器读取（实测
`git grep DOMAINS.md` 在 `.md` 之外无命中）。

索引的定位是**导航**：告诉你改某个区该打开哪几个文件、别通读哪个大文件。它们**不**
重复本文的数字——同一个数字写在两处，就有一处会先变旧，而读者无法判断是哪一处。

---

## 6. 已知冲突

- **8 个 IDL 事件声明但从不 raise**：`TrackChanged`、`NetworkInfoChanged`、
  `TrackListChanged`、`TrackListCountChanged`、`MediaLoaded`、`PlaybackFailed`、
  `Seeked`、`VoConfigured`。不是缺陷，是 ABI——删它们会改变投影的公开表面。
- **4 个事件 raise 但无人订阅**：`FileEnded`、`FileStopped`、`BufferingChanged`、
  `SwapChainChanged`。
- **两个基线检查器只报数量、不区分新增与既存**：见
  [`verification.md`](verification.md) §4.2。

## 7. 重算本文每个数字

行数一律按「数 `\n`，末尾无换行则 +1」。`Measure-Object -Line` 不计空行，会少报约 10%。

```powershell
# 四层与本层文件数
git ls-files src/mpvw-app | Measure-Object                  # 418
git ls-files src/mpvw-native | Measure-Object               # 60
git ls-files src/mpvw-native-projection | Measure-Object    # 2
git ls-files data | Measure-Object                          # 58

# 代码行数：只数【已跟踪】的 .cs / .xaml。
# 不要用 glob('src/mpvw-app/**/*')——bin/obj 也在树里，那种写法会报出一个
# 比真实代码量大得多的数字，而且它随构建状态变化。
function Measure-Lines($prefix) {
    git ls-files $prefix | Select-String '\.(cs|xaml)$' | ForEach-Object {
        $d = [System.IO.File]::ReadAllBytes($_.ToString())
        $n = 0; foreach ($b in $d) { if ($b -eq 10) { $n++ } }
        if ($d.Length -gt 0 -and $d[-1] -ne 10) { $n++ }
        [pscustomobject]@{ N = $n }
    } | Measure-Object N -Sum | Select-Object Count, Sum
}
Measure-Lines src/mpvw-app                           # 319 / 105217
Measure-Lines src/mpvw-app/Domains/Settings          # 66 / 28791
Measure-Lines src/mpvw-app/Domains/Playback          # 88 / 38880
Measure-Lines src/mpvw-app/Infrastructure            # 40 / 4161
# 其余域与层照此替换前缀，见 §2 两张表

# XAML 与 IDL
(git ls-files 'src/mpvw-app/*.xaml' | Measure-Object).Count          # 42
(git ls-files 'src/mpvw-native/Types/*.idl' | Measure-Object).Count  # 11
(git ls-files 'src/mpvw-native/Events/*.idl' | Measure-Object).Count # 12
```

依赖边表用下面这段脚本重算（放在仓库外跑，不要提交）。要点：
去掉块注释/行注释，提取 `using mpv_winui.*` 与全限定引用，按**目录**归并，
`Domains/<name>` 折成 `Domains.<name>`，其余取第一段
（`Infrastructure` / `Platform` / `Lexicon` / `Shell`），自引用跳过。

**`known` 那一行是必须的，别按直觉简化。** `AREAS` 存的是裸域名（`Playback`），
而折出来的目标是 `Domains.Playback`；直接写 `tgt in AREAS` 会把每一条跨域边都判成
未知并丢弃，脚本于是打印一张**只有层间边、没有任何域间边**的表——看起来像跑成功了。
这个缺陷在本仓库存在过整整一版文档，那张表就是它的产物。

```python
import re, collections, subprocess
AREAS = ['Library','MediaInfo','Menu','MpvConf','Playback','Playlist','Settings','SettingsModel']
DOMAIN_TARGETS = {'Domains.'+a for a in AREAS}
LAYERS = ('Infrastructure','Platform','Lexicon','Shell')
def area(rel):
    p = rel.replace('\\','/').split('/')
    return 'Domains.'+p[1] if p[0]=='Domains' and len(p)>1 and p[1] in AREAS else p[0]
edges = collections.defaultdict(set)
for p in [x for x in subprocess.run(['git','ls-files','src/mpvw-app'],
          capture_output=True,text=True).stdout.split('\n') if x.endswith(('.cs','.xaml'))]:
    s = open(p, encoding='utf-8-sig').read()
    s = re.sub(r'/\*.*?\*/','',s,flags=re.S)
    s = re.sub(r'<!--.*?-->','',s,flags=re.S)
    s = re.sub(r'(?m)^\s*//.*$','',s)
    src = area(p[len('src/mpvw-app/'):])
    for m in re.finditer(r'\bmpv_winui\.((?:Domains\.\w+|[A-Z]\w*)(?:\.\w+)*)', s):
        bits = m.group(1).split('.')
        tgt = 'Domains.'+bits[1] if bits[0]=='Domains' and len(bits)>1 else bits[0]
        known = tgt in DOMAIN_TARGETS or tgt in LAYERS
        if tgt != src and known:
            edges[(src,tgt)].add(p)
for (a,b),fs in sorted(edges.items()): print(f'{a:22} -> {b:22} {len(fs)}')
```

脚本数的是**文件里出现了这个命名空间**，不是「用了这个命名空间的类型」。未使用的
using 会变成一条边，§3.2 记了两个这样的文件。看边表时按这个口径读。

IDL 事件统计：

```bash
python tools/check-winrt-events.py
```

---

## 8. 原因不明的部分

以下约束**读遍代码也找不到原因**，如实记录，不要当成设计意图：

- `src/mpvw-native-projection/README.md` 只有一行文字 `mpv-winrt`。这个工程为什么独立成层
  （而不是并入原生层）在仓库里没有任何记录。
- `MpvConf` 域的 `MpvConfValueCodec` 既被 `MpvConf` 用也被 `Settings` 用，但它放在
  `MpvConf`（`Infrastructure/Common/README.md` 说\"名字像工具但只有设置树用，所以放 Settings\"，
  与实况不符）。放在哪一层更好的判断依据，代码里没有。

---

## 9. 规范层的承载方式

本仓库把文档分成两层，`specs/` 回答「系统必须做到什么」，`docs/` 回答「它现在是怎么
组织的」。两者的判据见 [`../specs/README.md`](../specs/README.md)。

### 9.1 为什么用目录约定而不是 openspec 的完整工作流

[openspec](https://github.com/fission-ai/openspec) 的形态是 `openspec/specs/<capability>/spec.md`
（长期真相）+ `openspec/changes/<change>/{proposal,design,tasks}.md`（变更增量），归档时把增量
合回 specs。它的核心价值是**把变更过程制度化**：提案、设计、任务、delta 各自有模板和校验。

本项目**只取它的 `specs/` 那一半，不取 `changes/`**：

| openspec 的部件 | 本仓库的处理 | 理由 |
|---|---|---|
| `specs/<capability>/spec.md` | 采用，见 [`../specs/`](../specs/) | 长期的行为约束确实需要一个与 `docs/` 分开的落点 |
| `changes/<change>/proposal.md` | **不要** | 「为什么改」属于 PR 描述与提交信息，不属于工作树 |
| `changes/<change>/design.md` | **不要** | 设计稿在合并后就是历史；留下的是第二份会腐烂的副本 |
| `changes/<change>/tasks.md` | **不要** | 任务清单的生命周期是那次提交，之后每条都是过期的复选框 |
| `changes/archive/` | **不要** | 「归档」是「我们不敢删」的委婉说法。git 已经是归档 |
| `openspec validate` / CLI | **不引入** | 多一个 Node 工具链依赖；本仓库的五个 doc 检查器已经覆盖同样的失效模式 |

结论：**目录约定按 openspec 的 `specs/` 布局，不安装它的 CLI，也不建 `changes/`。**
这不是折中——`changes/` 正是本仓库刚刚清理掉的那类内容（四份实施计划、一整棵调研目录、
一份 77 KB 的只增不改记录），重新引入它等于把清理掉的负担装回去。

### 9.2 目录结构

```
specs/
  README.md                      索引与写法约定（可达性由 check-doc-links.py 强制）
  <capability>/spec.md           一条能力的规范
```

`<capability>` 用用户能认出的功能名（kebab-case），不是模块名：模块会改目录，能力不会。

### 9.3 迁移方案

`specs/` 当前是空的。迁移按能力逐条进行，**不批量搬 `docs/` 的段落**——两者的判据不同，
搬错会把架构描述伪装成规范：

| 步骤 | 做什么 | 判据 |
|---|---|---|
| 1 | 挑一条能力，写下它**必须成立**的行为 | 每条都能判真假；写不出判据的条目不写 |
| 2 | 每条行为配判据：优先检查器，其次测试，最后「人工」并说明原因 | 判据可执行 |
| 3 | 在 `specs/README.md` 登记 | `check-doc-links.py` 会验证可达性 |
| 4 | 把 `docs/` 里与它重复的**约束性**表述删掉，只留架构描述 | 同一事实不再有两处 |

优先迁移的三条能力（它们在 `docs/` 里已经有可判真假的内容，只是混在架构描述里）：

1. `settings-persistence` —— `settings-contract.md` §1.2 与 §3 的强制规则。
2. `mpv-conf-ownership` —— `mpv-conf.md` §4 的所有权判定与让路规则。
3. `motion-tokens` —— `motion.md` §1 的时长/曲线/通道约束。

迁移完成后，`docs/` 里这几份文档应当只剩「模块边界与数据流」，规范条文移入 `specs/`。
**不做这一步也不算失败**：`docs/` 已经能自洽，`specs/` 是给「实现被重写后仍然成立的
约束」准备的落点，不是必须立刻填满的空格。
