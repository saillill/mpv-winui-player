# 12 参考实现取证：无羁（TheUntamedMusicPlayer）与 wiina，附 MediaPlayerElement 官方口径

> 取证方式：两个仓库均 `git clone --depth 1 --filter=blob:none --no-checkout` 到临时目录，用
> `git show HEAD:<path>` / `git grep -nE <pat> HEAD -- <pathspec>` 读源码；官方文档用 web_fetch 取正文。
> 所有引用都给 `path:line`。**凡未实测到的都写进第六节，不写成结论。**

- 无羁：`LanZhan-Harmony/WindowsMusicPlayer-TheUntamedMusicPlayer`，HEAD `8818eb43e4d0b833777be133dccb5413e7e5e105`，467 文件，**AGPL-3.0**
- wiina：`RareSpecies233/wiina`，HEAD `6482f42e5c5098fb593dc5cebd128653dfce3072`，396 文件，**GPL-3.0-only**
- 本仓库：LGPL-2.1。**两个仓库的代码都不能抄，只能当行为规格读**（见第七节）

---

## 一、结论先行

### 1.1 无羁是 WinUI 3 自研重建，不是逆向/反编译官方播放器

判定依据（八条互相独立，任一条单独都足以否掉「逆向复用」）：

| # | 证据 | 出处 |
|---|---|---|
| 1 | 全仓**零个** `.g.cs` / `.g.i.cs` / `.xbf` / `.designer.cs` / `.resx` | `git ls-tree -r HEAD` 全量列举 |
| 2 | `PrivateImplementationDetails` / `GeneratedCode` / `ILSpy` / `dnSpy` / `decompil` / `反编译` / `DotPeek` / `Reflector` 全部 **0 命中** | `git grep -nE` 全仓 |
| 3 | `Zune` / `Microsoft.Media` / `MediaPlayer.exe` / `WindowsMediaPlayer` / `MediaPlayerUI` 全部 **0 命中** | 同上 |
| 4 | **`MediaPlayerElement` 0 命中**；`MediaPlayer` 仅 1 处，且只用来借 SMTC | `Playback/SMTCManager.cs:23` `private readonly MediaPlayer _tempPlayer = new();`（注释「用于获取SMTC的临时播放器」） |
| 5 | 播放内核是自研 C++ BASS 引擎，不是 Windows 媒体栈 | `BassAudioEngine/bass_audio_engine.cpp:166` `BASS_StreamCreateFile(...)`、`:323` `BASS_Mixer_StreamCreate(...)`；`Playback/AudioEngine.NativeMethods.cs:7` `NativeLibraryName = "BassAudioEngine.dll"`；`UntamedMusicPlayer.slnx:8` 引用该 vcxproj |
| 6 | 33 个 `.xaml` 的 `x:Class` 与文件名/命名空间逐一匹配，无错位 | 逐文件比对 |
| 7 | 清单身份是商店分配的 Partner Center id，与微软无关 | `Package.appxmanifest` `<Identity Name="C19A3696.28439CB846862" Publisher="CN=D8BFD4E9-…">`、`<PublisherDisplayName>蓝忘机</PublisherDisplayName>` |
| 8 | 根目录有 12 条 WinUI 踩坑笔记，其中「template 里用 VisualStateManager 要用 UserControl 包裹」在代码里可逐条验证 | `温泉日志.txt` ↔ `Views/LyricPage.xaml:21-22` |

补充：`README.md:138-145` 致谢的是离幻 UWP 音乐播放器、ScreenBox、Character-Map-UWP，**不含微软官方播放器**；
`Docs/` 全 14 个文件只有 README/CONTRIBUTING 与截图，**无设计稿、无 Figma、无参考说明**；
5 处 `Strings/*/Resources.resw` 里出现「"媒体播放器"正在尝试打开"设置"」是**本应用请求打开系统设置时的提示语**，不是官方文案。

「看起来像官方」的原因是**排版数值撞上了**，而不是复用资源：见 2.2 里 `FontSize=20 SemiBold` 的歌名、
`50×50 BorderThickness=4` 的播放键、`117` 的底栏高——这三项与我们上一轮对官方客户区的像素实测
（曲名墨迹 20.00 DIP、播放键 50.29 DIP、底栏 98.29 DIP）高度接近。**这是同一套 Fluent 度量习惯，不是同一份 XAML。**

### 1.2 wiina 也是自研，且是 IINA 的 Windows 重写

- README 自述：WinUI 3 + libmpv 0.41 + .NET 10，「不复刻 AppKit，而是把 IINA 的窗口层级、浮动 OSC、侧栏快速设置、OSD、小窗与状态机，按 Windows 11 Fluent 规范重新实现」。
- `docs/licensing/AUDIT.md:3` 明确声明「不复制 IINA 的 Swift/AppKit 源码、图片资产、SF Symbols 或应用图标」。
- 与我们同栈（libmpv），但**它把 mpv 帧抓出来做 UI 背景**，这一条对我们不适用（见 3.4）。

### 1.3 两个项目都不是 MediaPlayerElement

这点对你第 3 问最关键：**两个「看起来像官方」的 WinUI 3 播放器，一个用 BASS，一个用 libmpv，没有一家用
`MediaPlayerElement`。** 官方文档描述的那套标准做法（`MediaSource` / `MediaPlaybackList` / `CommandManager`）
在这两个项目里都不是主路径——它们只借了 `SystemMediaTransportControls` 这一层。

---

## 二、无羁：功能 / 布局 / 实现方式

### 2.1 功能（README 自述 + 源码交叉验证）

| 功能 | 说明 | 实现落点 |
|---|---|---|
| 20+ 音频格式 | mp3/flac/ogg/m4a/wav/opus/dsf/dff/mid/cda/ape/webm/wv/mp2/mp1/aif/aiff/m2a/m1a/mp3pro/bwf | `Package.appxmanifest` 的 `fileTypeAssociation` 22 项 |
| 在线音乐 API | 搜索/播放歌曲·专辑·歌单·艺术家 | `OnlineAPIs/`（24 个文件） |
| 双模式歌词 | 「内嵌」与「灵动词岛」 | `LyricRenderer/`（8 个文件） |
| 变速 / WASAPI 独占 | 独占模式需切设备 | `MusicPlayer.cs:371-383` 用 `_updatable` 开关包住 |
| 主题 | 云母/亚克力多套 + 封面取色动态背景 | `Services/MaterialSelectorService.cs`、`DynamicBackgroundService.cs` |
| SMTC | 系统媒体传输控件 | `Playback/SMTCManager.cs` |
| 桌面歌词 | 独立小窗 | `Views/DesktopLyricWindow.xaml` |

### 2.2 布局（可直接照用的度量）

**底栏 `Views/RootPlayBarView.xaml`（628 行）**

- 高度**由宿主固定**：`MainWindow.xaml:38` `<RowDefinition x:Name="PlayBarRow" Height="117"/>`，
  内容区 `:43-46` `<Frame Margin="0,0,0,117">`。117 = 32（进度行）+ 80（内容行）+ 5 余量。
- 三列 `2* / Auto / 2*`（`:18-22`）⇒ 中间播放组恒居中、左右天然对称。**不用 Grid 逐列摆按钮**，
  组内一律 `StackPanel Orientation="Horizontal" Spacing="7"`（`:241-244`、`:346-348`）。
- **间距只有 3 个值**：组内 `7`、窄屏 `ColumnSpacing=5`（`:30`）、主 Grid `ColumnSpacing=10`（`:13`）。
- **字号只有 5 档**：12（时间码/音量值）、16（普通图标）、20（歌名，`FontWeight=SemiBold`）、22（主播放图标）、25（封面占位图标）。
- 播放键 `Width=50 Height=50 BorderThickness=4 FontIcon FontSize=22`（`:287-301`）；窄屏备用组里缩到 `37×37 BorderThickness=2`（`:365`）。
- 封面 `Border 70×70 CornerRadius=3 Margin="4,0,0,0"`（`:176-181`），内部 `Canvas` + `Image Stretch="UniformToFill"`
  （`:183-187`）+ 底下一层 70×70 占位 `Grid`（`SolidBackgroundFillColorSecondaryBrush` + `FontIcon Glyph=E940 FontSize=25`，`:192-200`）
  ⇒ **图未加载时露占位图标，不是空白**。
- 进度行（`:82-111`）三列 `Auto/*/Auto`：左时间 `Margin="16,0,0,0" FontSize=12`、`Slider Margin="27,0,27,0" Padding="-4"`、
  缓冲中 `ProgressBar Margin="23,0,23,0" IsIndeterminate`、右剩余 `Margin="0,0,16,0"`。
  **时间码在两侧、进度条在中间**——与我们实测官方「时间码与进度轨同带、文字压在轨上」是两套做法。
- 单行标题垂直居中靠**负下边距**：`RootPlayBarView.xaml.cs:71-88` `GetSongTitleMargin` 返回
  `new Thickness(11, 0, 4, -8)`（无歌手名）或 `(11, 0, 4, 4)`；不改 RowDefinition。
- 圆角：封面 `3`、主播放键 `100`（圆形）、封面按钮 `5`、普通按钮 `{ThemeResource ControlCornerRadius}`。
- 颜色**不造自定义色键**，全走 MUX 内置 `ThemeResource`（`TextFillColorSecondaryBrush` 等）。
- 每个按钮都挂 `AccessKey` + `KeyboardAccelerator`，`KeyTipPlacementMode="Top"`。

**响应式（`:23-74`）——只有三档，全部 `MinWindowWidth`**

| 状态 | 触发 | 关键 Setter |
|---|---|---|
| `Narrow` | `0` | `ColumnSpacing=5`；跳过/快进/全屏**按钮→菜单**；隐藏 `PlayStackPanel`、显示 `RightControlStackPanel`；`SongInfoColumn.Width=*`、`OtherControlsColumn.Width=Auto` |
| `Normal` | `641` | 恢复 `PlayStackPanel`，隐藏 `RightControlStackPanel` |
| `Wide` | `861` | 恢复全部按钮 |

全 `Views/` 共 **54 处 `AdaptiveTrigger`，全部 `MinWindowWidth`，无 `MinWindowHeight`**；断点值只有
`0 / 641 / 820 / 850 / 861 / 930`。窗口最小尺寸 `MainWindow.xaml:10` `MinWidth=500 MinHeight=500`。
**视觉状态只改布局与可见性，不改字号**（字号归设置项 `Settings.LyricPageCurrentFontSize`）——
「响应式改位置、设置项改字号」职责分离，这一条值得直接照搬。

**歌词页 `Views/LyricPage.xaml`——注意：线上版是 XAML `ListView`，Win2D 版被注释掉了**

- 生效的是 `:167-175` `<ListView x:Name="LyricView" ItemsSource="{x:Bind ...CurrentLyricSlices}" ItemTemplate="{StaticResource LyricViewTemplate}" SelectionMode="None"/>`；
  模板 `:44-52` 是**单个 TextBlock**，`Margin`/`FontSize`/`Opacity` 全绑数据对象（`LyricRenderer/LyricSlice.cs:43-48` `UpdateStyle()`：
  当前行 `Margin=(0,40,0,40)`、非当前 `(0,20,0,20)`）⇒ **模板里不需要 Converter**。
- `<lyricRenderer:AdvancedLyricRenderer .../>` 整段在 `<!-- 新版歌词渲染器 -->` 注释内（`:154-158`），配套 VisualState Setter
  在 `:85-89`、`:112-116` 也被注释 ⇒ **作者写好 Win2D 立即模式歌词渲染器后回退了**。这是本轮最有价值的一条情报：
  Win2D 自绘歌词在真实产品里被放弃过。
- 当前行居中的土办法：`ScrollViewer` 里上下各塞一个 `<StackPanel Height="600">` 占位（`:164-166`、`:176-178`）。
- 定位公式 `LyricPage.xaml.cs:641-646`：`targetOffset = LyricViewer.VerticalOffset + topInViewport - LyricViewer.ActualHeight / 2 + 40;`
  （走容器那条路径用 `+80`，`:698-699`）⇒ 命中点约在容器中心 + 40/+80，**不是我们用的 35%**。
- 用户滚动会打断自动跟随，**3 秒后恢复**（`:608` `_autoScrollDelayTimer.Change(3000, Timeout.Infinite)`）。
- 对付 ListView 虚拟化容器未生成：`:118` `const int maxRetryCount = 10;` + `Task.Delay(200)` 重试。
- 标题栏 **2 秒自动隐藏 + 顶部 33 px 热区**（`:326`、`:274-293` `if (position.Y < 33)`）。
- 封面尺寸变化无跳变：`:522` `var scalingMargin = baseNum < 300 ? 50 : baseNum * 0.4;`，`:589`
  `visual.CenterPoint = new Vector3(targetWidth / 2, targetHeight / 2, 0)` 后用 Scale 反向补偿。
- 页面主体 `Grid` 两行 `*` / `0.7*`、两列 `*` / `1.2*`（`ContentGrid`，`:143-152`）⇒ **左封面右歌词，比例 1 : 1.2**。

**9 个 `Styles/*.xaml` 的实际内容（比想象中少得多）**

- `FontSizes.xaml` **只有 2 个键**：`LargeFontSize=24`、`MediumFontSize=16`。其余字号就地硬编码。
- `Thickness.xaml` 21 个键，基准值只有 **4 / 8 / 12 / 24 / 36** 五个（`XSmall=8`、`Small=12`、`Medium=24`、`Large=36`、`XXSmall=4`）。
- `ColorStyle.xaml` **只有 3 个自定义色键**：`AlternateBackgroundBrush`（Light `#FDFEFE` / Dark `#323232`，`Opacity=0.8`）、
  `RequiredBrush`（`#c50500` / `#fff000`）、`PlayButtonDisabledBrush`（`#eaeaea` / `#7b7b7b`）。
  **没有动态背景色键、没有强调色渐变键**。
- `AnimationStyle.xaml` 882 行，但全文件只有 4 个 `Duration`：`DefaultSelectorTransition`（`KeySpline="0.8,0,0.2,1"`，`0:0:0.4`）、
  `QuickBrushTransition`（`0:0:0.06`）、RadioButton 状态过渡 `0:0:0.2`。动效主体是自定义附加属性
  `animations:FluentAnimation.PointerOver/PointerOverOffset=3/PointerDownScale=0.95`（`:35-37`、`:271-272`、`:405`）。
- `ToggleSwitchStyle.xaml` 内部动画**一律 `Duration="0"`** ⇒ 关掉系统自带动画，交给自己那套附加属性。
- 注册顺序 `App.xaml:7-16`：`<XamlControlsResources/>` 先，再合并 9 个 `Styles/*`（覆盖 MUX 默认模板）。
  图标字体自带：`App.xaml:17-19` `<FontFamily x:Key="UntamedFontFamily">ms-appx:///Assets/Fonts/UntamedFluentIcons.ttf#…</FontFamily>`
  ⇒ 换机器不会因 Segoe Fluent Icons 版本差异缺字形。

### 2.3 实现方式

**（1）封面取色 → 动态背景：没有 ColorThief、没有高斯模糊、没有多层压暗**

- 取色是自写八叉树：`Services/ColorExtractionService.cs:26` `ExtractColorsAsync(byte[], int maxColors = 8)` →
  `:44` 缩放 → `:46` `GetPixelColors()` → `:48` `ExtractColorsUsingOctree(pixels, maxColors)`，树深 8 层（`:293` `if (level == 7)`）。
- 亮度 `:260` `0.299r + 0.587g + 0.114b`；强调色排序键 `:117` `Saturation × (1 - |Luminance - 0.5|)`（饱和度 × 亮度居中程度）。
- 渐变 `:98` `new GradientConfig(gradientColors, -45)` ⇒ **最多 4 色、角度固定 -45°**；兜底 `:87` 单色 `#2C2C2C`。
- 双层 `SpriteVisual` 双缓冲交叉淡入：`Services/DynamicBackgroundService.cs:30` `_useFirstVisual`；
  挂载 `:159` `ElementCompositionPreview.SetElementChildVisual(_targetElement, _containerVisual)`（挂 `MainWindow.xaml:40-42` `BackgroundGrid`，跨两行铺满）。
- 淡入 `:222-224`：`InsertKeyFrame(0f, 0f); InsertKeyFrame(1f, 0.5f); Duration = 800ms` ⇒ **新层峰值只有 0.5**（底下还有 Mica/Acrylic）。
- **压暗只有一行**：`:254` `hsv.Value = Math.Max(0.5f, Math.Min(0.9f, hsv.Value * 0.8f));`，饱和度不动。
- 代价：八叉树 + 一个 Composition 线性渐变 + 800 ms 双缓冲，**没有一张纹理、没有一个 shader**。

> 对比：我们用的是 Google Material Color Utilities + Win2D 高斯模糊。它的方案更便宜但**没有模糊**，
> 且 `Value × 0.8` 夹到 `[0.5, 0.9]` 无法保证文字对比度（这正是我们踩过的坑）。**取色部分不值得换**，
> 但「双层交叉淡入、新层峰值只到 0.5」这个过渡手法值得借。

**（2）播放层：BASS 非线程安全 → 专用线程 + 队列串行化（最值得抄的一条）**

- `Playback/AudioEngine.cs:19-24` `Thread _playbackThread` / `BlockingCollection<Action> _taskQueue`；
  `:38-44` `new Thread(PlaybackThreadProc) { Name = "Bass Playback Thread", IsBackground = true, Priority = ThreadPriority.AboveNormal }`；
  `:58-75` `foreach (var task in _taskQueue.GetConsumingEnumerable(...))`；
  `:80-105` `ExecuteOnPlaybackThreadAsync` 判断 `Thread.CurrentThread == _playbackThread` 时就地执行，否则入队 + TCS。

**（3）唯一时钟是 250 ms 轮询，歌词/SMTC/UI 共用同一次位置读取**

- `Playback/MusicPlayer.cs:304-322` `new Timer(UpdateTimerHandler, null, 0, 250)`；
  `:356-365` 每 tick 三件事 `await _audioEngine.UpdatePositionAsync(); _lyricManager.UpdateCurrentLyric(); _smtcManager.UpdateTimelinePosition();`
- `_updatable` 开关包住会打架的操作：`:371-383`（切独占模式）、`:388-405`（±10s/30s）。
- 拖进度条**先只改显示不改播放**：`:411-419` `LyricUpdateByPercentage(double sliderValue, bool stopUpdate)`，松手才 seek。

**（4）单一状态载体 + 构造函数注入**

- `Playback/SharedPlaybackState.cs:9` `public sealed partial class SharedPlaybackState : ObservableObject`，
  `:14-49` 属性全 `[ObservableProperty] public partial`（C# 13 partial property，全仓 97 处）。
  同文件 `:51-96` `LoadStateAsync()`/`SaveStateAsync()`，`try{}catch{}` 静默（不因设置读失败崩启动）。
- `MusicPlayer.cs:60-77` `State = Data.PlayState = new();` 后 `new AudioEngine(State)`、`new PlayQueueManager(State)`、
  `new SMTCManager(State)`、`new LyricManager(State)` ⇒ **构造函数注入，不是全局单例散落**。
- 播完/失败：`:82-96` `OnPlaybackEnded`（`RepeatOne` 归零重播，否则 `PlayNextSong()`）；`:109-126` 连败保护
  `_failedCount++`，`if (_failedCount >= 3) { _failedCount = 0; await Stop(); }`。
- 迁移显式：`:195-222` `PlaySongByIndex` 里 `await Stop()` → `State.PlayState = MediaPlaybackState.Buffering` → … → `SetSource()` → `_lyricManager.GetSongLyric()`。

**（5）SMTC 借壳技巧（WinUI 3 + 非 Windows 媒体栈的关键）**

`Playback/SMTCManager.cs:23` 只 `new MediaPlayer()` 用来拿 `SystemMediaTransportControls`，**不放音**。
`MediaPlayer.SystemMediaTransportControls` 是目前在 WinUI 3 里拿到 SMTC 最省事的路径；
若不想借壳，就必须走 `SystemMediaTransportControls.GetForWindow(hwnd)` 手动路线（见 4.4）。

**（6）队列：两份同时维护，切随机不丢原序**

`Playback/PlayQueueManager.cs:29-30` `CurrentQueue => ShuffleMode == Normal ? NormalPlayQueue : ShuffledPlayQueue;`；
`:350-351` `ShuffledPlayQueue = [.. NormalPlayQueue.AsValueEnumerable().OrderBy(x => Guid.NewGuid())];`；
`:342-348` `RepeatModeUpdate()` 三态轮转 `NoRepeat → RepeatAll → RepeatOne`。

**（7）MVVM 的实际用法（比常见教程克制得多）**

- `[RelayCommand]` **全仓只有 1 处**；交互一律 `x:Bind` 直绑方法（`Click="{x:Bind model:Data.MusicPlayer.PlayPauseUpdate}"`），全仓 `x:Bind` 632 处 ⇒ 编译期绑定、AOT 友好。
- 跨组件广播用 `ObservableRecipient` + `StrongReferenceMessenger`：`LyricRenderer/LyricManager.cs:12-14` 实现
  `IRecipient<FontSizeChangeMessage>`/`IRecipient<LyricOffsetChangeMessage>`，`:65-68` register，`:217-222` Dispose 时 Unregister。
  `Messages/` 只有 10 个语义单一的消息类型。常驻对象（桌面歌词、弹窗）也实现 `IRecipient<ThemeChangeMessage>` 来跟主题。

**（8）歌词数据模型（比我们薄）**

- 只解析普通 LRC 与增强 LRC：`LyricRenderer/LyricParser.cs:53` `var enhanced = lines.Any(line => line.Contains('<'));`；
  五个源生成正则 `:9` `.*\](.*)`、`:12` `\[\s*([0-9.:]+)\s*\]`、`:15` `<\s*([0-9.:]+)\s*>`、`:18`、`:21` `\[offset:\s*([+-]?\d+)\]`。
  **无 LRC-A2 / SRT / ASS / KRC / QRC / TXT 支持。**
- 翻译不是独立字段：`LyricLine.cs:97-98` `MainText = lines[0]`、`TranslationText = string.Join("\n", lines.Skip(1))`。
- >5000 ms 空白插 `"•••"`；`[ti:/ar:/al:/by:]` 丢弃；`[offset:]` 进整体偏移；全部 `CultureInfo.InvariantCulture`。
- 全局偏移与手动偏移两级：`LyricManager.cs:50` `TotalLyricOffset => _isManuallyAdjusted ? _manualLyricOffset : _globalLyricOffset`；`:196-198` 每次 ±300 ms 并显示 `+/-x.xs`。
- 索引变了才改 UI：`:147-168` `if (newIndex == CurrentLyricIndex) return;` 再 `_dispatcher.TryEnqueue` 只改前后两行 ⇒ 每 250 ms 不会全列表重绘。
- **可优化点（不是优点）**：查当前行是**线性扫描** `:125-135`，千行歌词每 250 ms 扫一遍，应改二分或单调游标。

**（9）Win2D 歌词渲染器（已注释，但参数可用）**

- 唯一子元素 `<canvas:CanvasAnimatedControl Background="Transparent" ClearColor="Transparent" IsFixedTimeStep="True"/>`（`AdvancedLyricRenderer.xaml:11-19`）⇒ 立即模式自绘。
- 常量：`LineSpacing=40f`、`TranslationSpacing=10f`、`MinFontSize=18f`、`HoverBorderRadius=12f`、`HoverBorderPadding=16f`、
  `BaseFontSize=48f`、`TranslationFontScale=0.6f`、`FontFamilyName="Segoe UI"`。
- 垂直排布：`centerY = canvasHeight/2`（`:116-120`）→ `scrollOffset = ScrollAnimator.CurrentValue + UserScrollOffset`（`:137`）→ `currentY = centerY - scrollOffset`（`:140`）→ 越界行 `continue` → `currentY += lineHeight + LineSpacing`（`:210`）。
- **远近三层衰减**（`LyricRenderer/BlurShaders.cs:14-60`）：
  模糊 `Math.Min(distanceFromCenter * 2, maxBlurRadius=8)`；
  字号 `var scale = Math.Max(0.4f, 1f - distanceFromCenter * 0.1f); return Math.Max(minFontSize, baseFontSize * scale);`（每远一行 -10%，下限 40%）；
  透明度当前行 `1f`，否则 `Math.Max(0.2f, 0.5f - distanceFromCenter * 0.05f)`。
- **模糊不是滤镜，是偏移叠绘**：`AdvancedLyricRenderer.xaml.cs:351` `var steps = Math.Min(blurAmount, 4);` →
  `dx/dy ∈ [-steps, steps]` 以 `x + dx * 0.5f` 低 alpha 重绘，中心再叠 0.6 alpha（`:356-373`）⇒ 无 Win2D 特效、无高斯核。
- **逐字高亮三段式 alpha**（`:283-334`）：`CanvasTextLayout` + `layout.GetCharacterRegions(0, text.Length)` 定位每字；
  `charProgress = (float)i / text.Length`；`progress >= charProgress + 1f/text.Length` → 满不透明；
  `progress > charProgress` → `t = (progress - charProgress) * text.Length; charOpacity = opacity * (0.5f + 0.5f * t)`；
  否则 → `opacity * 0.5f`。无进度时整行 0.5 alpha 一次 `DrawTextLayout`。
- **逐字进度是均分不是逐字时间**：`LyricRenderer/LyricLine.cs:31,36-37` `TimePerCharacter => (EndTime - StartTime) / CharacterCount`
  ⇒ 即使增强 LRC 有 `<mm:ss.xx>` 也不用。
- hover 高亮画圆角矩形：`:416-432` `CanvasGeometry.CreateRoundedRectangle`，圆角 12，填充 `ARGB(40,255,255,255)`、描边 `ARGB(60,…)` 宽 1。
- 用户交互期间关模糊省算力：`:160-168` `var blurAmount = _renderState.IsUserInteracting ? 0 : BlurHelper.CalculateBlurRadius(...)`；`InteractionTimeout = 3.0`。
- **性能债（抄时必须改）**：每个字符都 `new CanvasTextFormat`（`:321-326`，在 `for` 循环体内）⇒ 一行 30 字 30 次分配。应按字号缓存 2–3 个实例。
- **滚动物理**：`LyricRenderer/LyricRenderState.cs:12` `SpringAnimator(float stiffness = 200f, float damping = 20f, float mass = 1f)`；
  实用值 `:121` `new(180f, 22f, 1.2f)`。积分器**半隐式欧拉**（`:63-87`）：
  `var displacement = _currentValue - _targetValue; var springForce = -_stiffness * displacement; var dampingForce = -_damping * _velocity; var acceleration = (springForce + dampingForce) / _mass; _velocity += acceleration * deltaTime; _currentValue += _velocity * deltaTime;`
  收敛 `:37-38` `|Δ| > 0.1f || |v| > 0.1f`，静止时吸附并清零；用户拖拽用**冲量注入** `:92-95` `AddImpulse(float impulse) => _velocity += impulse;`。
- 手搓补间（XAML 版用）：`LyricPage.xaml.cs:369-415` 16 ms `DispatcherQueueTimer` + EaseOutCubic/EaseInCubic（`:399-402`）。

**（10）动画工具箱里的两个可移植点子**

- `Helpers/Animations/Animation.cs:582-607` `extension(KeySpline keySpline) { public KeySpline Reverse() => new KeySpline { ControlPoint1 = new Point(cp1.Y, cp1.X), ControlPoint2 = new Point(cp2.Y, cp2.X) }; }`
  ⇒ **控制点 X/Y 互换即得反曲线**（展开 ease-out、收起自动 ease-in，不必手写第二条）。
- `:744-781` `CubicBezierPoints`：FluentAccelerate `(0.07,0,1,0.5)`、FluentDecelerate `(0.1,0.9,0.2,1)`、
  FluentStandard `(0.8,0,0.2,1)`、FluentEntrance `(0,0,0,1)`；注释标了官方出处与推荐时长（Exit 150 ms / Entrance 300 ms / Translation ≤500 ms）。
- `:618-742` `TargetProperty` 常量带注释「Don't add CPU bound properties here please」⇒ **只允许 GPU 合成属性进动画**。
- `CompositionFactory.cs:20` `DEFAULT_STAGGER_MS = 83`、`:11` `DefaultOffsetDuration = 0.325`（Fluent 官方 stagger 83 ms）。
- 材质切换防抖：`Services/MaterialSelectorService.cs:26-28` `DEBOUNCE_DELAY_MS = 100`；`:60-67` `_mainWindow.As<ICompositionSupportsSystemBackdrop>()`；
  `:89-90` 先 `SystemBackdrop = null` 再 `RemoveAllSystemBackdropTargets()` ⇒ **换材质不残留、不闪**（我们切主题时值得照做）。

### 2.4 无羁值得学 / 不要学

**值得学**：三列 `2*/Auto/2*` 的对称底栏、117 的高构成、间距只有 3 个值、字号只有 5 档、
`VisualState.Setters` 做响应式（代码零介入）、窄屏把按钮换成菜单而不是删功能、封面底下垫占位图标、
负 margin 做单行垂直居中、专用线程 + 队列串行化、单钟 250 ms 三系统共用一次位置读取、
`KeySpline.Reverse()`、「动画只允许 GPU 属性」、材质切换先置 null 再摘。

**不要学**：线性扫描查当前行、每字符 `new CanvasTextFormat`、`Value × 0.8` 那种不保证对比度的压暗、
把 `PlayBarRow` 高度写死在宿主里（我们是 `MusicHost` 自带行高，已经踩过「高度减两次」的坑）。

---

## 三、wiina：功能 / 布局 / 实现方式

### 3.1 功能（README 十项卖点，逐项给实现落点）

| 功能 | 关键做法 | 落点 |
|---|---|---|
| 自带运行库 + 硬解 | `d3d11va` 默认、软解回退、便携 zip + 安装包、就地升级 | `Wiina.Mpv/`、`installer/` |
| **浮动 OSC** | 不横贯底部；可拖动可停靠；记忆位置；鼠标静止自动隐去；失焦立即收起；**5 px 手抖不唤醒**；悬停进度条显示缩略图；左右时间分行 | `Controls/OscFloatingView.*`、`Core/State/OscVisibilityController.cs` |
| WinUI 3 亚克力 | 标题栏/OSC/侧栏/OSD/设置共用一套 Fluent 令牌，跟随系统主题与重点色 | `Themes/Tokens.xaml` |
| **毛玻璃 / 纯色两套质感** | 「固定 / 动态 / 始终 / 纯色」四档；毛玻璃把视频帧模糊后垫在控件下；纯色档零抓帧 | `Interop/ChromeBlur.cs` |
| 记忆播放位置 | — | `Core/History/` |
| 字幕 | 同集外挂字幕全入列 + assfonts 优先 + 双字幕 | `Core/Subtitles/` |
| 缩略图 | 预生成 + 磁盘缓存 + 即时预览 | `Core/Caching/`、`Controls/ThumbnailPeek.*` |
| 无边框 PiP | 快捷键一致、贴边吸附 | `PipWindow.xaml`、`MainWindow.Modes.cs` |
| 设置 | 搜索、快捷键编辑器、播放列表、章节、统计面板 | `Views/SettingsWindow.*`、`Core/Settings/` |
| 可达性 | 11 页设置全键盘可达 + High Contrast + 屏幕阅读器名称 + 减少动态实时响应 | `Themes/Tokens.xaml`、`MainWindow.xaml.cs:137-158` |

### 3.2 布局

**浮动 OSC（`Controls/OscFloatingView.xaml`）**

- 根 `MinWidth="460"`、内容 `Grid Margin="12,6"` 两行（操作行 `*`、进度行 `Auto MinHeight=18`）（`:8`、`:23-27`）。
- 操作行三列 `Auto/*/Auto`：左音量、中按钮组、右工具栏（`:29-70`）；中列 `StackPanel Spacing="16" HorizontalAlignment="Center"`，
  播放/暂停 `FontSize="18"`，速度文字固定 `Width="30"`（`:39-66`）。
- 进度行三列 `Auto/*/Auto`，**时间码在两侧**各 `Width="46" TextAlignment="Center"`，进度条 `Margin="4,0"`（`:73-93`）。
- **窄宽压缩优先级（重要，直接决定小窗体验）**：`< 420` 隐工具栏 → `< 340` 隐音量 → `< 290` 隐两侧时间码；
  **时间轴永不主动压窗口宽度**（`OscFloatingView.xaml.cs:95-116`）。
- 宽度自适应并夹紧：`Width = Math.Clamp(windowWidth - 24, 220, 460)`（`OscFloatingView.xaml.cs:30-33`）。
- 拖动热区是整个 `Border`（`MinHeight=64`），模糊层与 tint 是它的子元素 ⇒ 不挡指针（`:12-22`、`:27`）。
- 定位用 `Canvas.SetLeft/SetTop` 绝对定位（`MainWindow.xaml:74-76` 的 `OscCanvas` ↔ `MainWindow.xaml.cs:1505-1506`、`:1575-1576`），**不用 TranslateTransform、不用 Margin 动画**；
  位置以**归一化中心**（0..1 分数）持久化（`OscPositioning.cs:37-47` 的 `ToFraction`/`FromFraction`）。
- 吸附 **5 DIP** 吸水平中心（`OscPositioning.cs:31` `SnapToCenter(double center, double containerSize, double threshold = 5)`）；
  侧栏让位间距 **8 DIP**、垂直重叠容差 **0.5 DIP**（`MainWindow.xaml.cs:1579-1583`）；侧栏「滑出中」不算遮挡（`IsHiding` 排除，`:1586-1602`）。
- 抖动阈值 **5 DIP**：`OscVisibilityController.cs:24` `public const double MovementThreshold = 5;`，
  判定 `:145-146` `Math.Abs(x - anchorX) <= MovementThreshold && Math.Abs(y - anchorY) <= MovementThreshold` 时保持旧锚点；
  注释「a hand resting on the mouse still produces sub-pixel movement」。
- 默认隐藏 **2.5 s**（`DefaultAutoHideSeconds`，可配 `0.5–30 s`：`Min/MaxAutoHideSeconds`，`:26-30`）；四态机 `Hidden / WillShow / Shown / WillHide`；
  `CanHide => AutoHideEnabled && !IsDragging && !IsSuppressed`；`ShouldHideOnDeactivate(docked, sidebarVisible) => !docked && !sidebarVisible`。
- 另有 **200 ms 指针看门狗**轮询真实光标位置，离开窗口即 `HideChrome(force: true)`（`MainWindow.xaml.cs:837-865`）。

**OSD 胶囊（`Controls/OsdText.xaml`）**

`MinWidth=120` / `MaxWidth=460`、**圆角 12**、内容层 `Padding="16,8"`、底色 `ChromeSolidBrush`、边线 `PanelBorderBrush` 1 px、
图标 `FontSize=16`、主文案 **20 / SemiBold**、次文案 10 / Secondary、进度轨 **Height=4 / CornerRadius=2 / Margin="0,4,0,0"**、
`StackPanel Spacing="2"`、全链路 `IsHitTestVisible=False`/`IsTabStop=False`（`OsdText.xaml:6-7`、`:9-21`、`:32-76`）；
宿主在 `MainWindow.xaml:150-154`，右下 `Margin="0,0,8,76"`（76 正好让开 64 高的浮动 OSC）；
**淡入 120 ms**（`OsdText.xaml.cs:137-147`）、**淡出 0.5 s**（`OsdQueue.cs:63` `FadeOutSeconds = 0.5` → `OsdText.xaml.cs:160-176`）；
已可见时不重播淡入（`:126-134` `wasVisible` 原地更新）。

**侧栏（`Controls/SidebarHost.xaml` + `QuickSettingsView.xaml`）**

- 固定 `Width="360"`（`:8`），可调 300–500；快速设置四页 `Layout / Video / Audio / Subtitles`，默认 Video。
- 导航是一个 `SidebarNavTabStyle`（`:14-60`）撑起来的 **两排合计十一个 `ToggleButton`**：
  类型行 `SettingsTab`/`PlaylistTab`/`ChaptersTab`/`PluginsTab` 四个（`Click="OnTypeTabClick"`），
  页签行 `PageTabs`（`:183-253`，`Spacing="6"`）里 `Layout`/`Video`/`Audio`/`Subtitles`/`Playlist`/`Chapters`/`Plugins` 七个（`Click="OnPageTabClick"`）。
  样式：`Height=30`、`Padding="4,0"`、`FontSize=10`、`Background=Transparent`、`BorderThickness=0`、`UseSystemFocusVisuals=True`；
  **选中态把底部 2 px 导轨染成 `AccentBrush`、文字转 `PrimaryTextBrush`，未选中清零**（`:48-60` 的 `CheckStates`）；
  PointerOver 给 `SidebarTabHoverBrush` 底 + 转主文字色（`:31-36`）。
  XAML 里的注释明确写了它替换掉了「旧的双层（纯图标类型行 + 方框页签）」⇒ **这是返工后的简版，不是一开始就这么设计的**。
  注意：实际有 **11 个**（4 + 7）而不是文件注释里说的 7 个；子代理报的「七个」与注释一致，我按实测数改正。
- 页内 `ScrollViewer Padding="16,4,16,16"` + `StackPanel Spacing="14"`；卡片 `CardBorderStyle` + `Padding="12"` + 内部 `Spacing="10"`；
  卡片头统一：图标 14 + 小节标题 12 SemiBold + 右上 24×24 单卡重置；每行两列 `*`/`Auto` + `ColumnSpacing="12"`。

**设置窗口（`Views/SettingsWindow.xaml`）**

- **不用 `NavigationView`**：自绘 200 px 左栏 + `ScrollViewer` + `StackPanel Margin="8,8,8,8" Spacing="1"` + 右侧内容（`:183-198`）。
- 导航按钮 `Height=34`、`Padding="10,0"`、`CornerRadius=6`、`FontSize=13`、`UseSystemFocusVisuals=False`，
  **PointerOver 视觉状态故意留空，只有键盘焦点才画 2 px Accent 环**（`:22-111`）。
- 窗口 `MinWidth=600 MinHeight=440`；标题行 `MinHeight=48`；搜索框居中 280×32；
  搜索结果浮层 `Width=280 MaxHeight=320 Padding=4 CornerRadius=8 Canvas.ZIndex=20`。

### 3.3 实现方式

**（1）ChromeBlur：把 mpv 画面模糊成控件背景（1285 行，本仓库最值得读也最不能抄的一份）**

- 输入是 **`screenshot-raw` 同步返回的内存原始像素**（`ChromeBlur.cs:446`、`MpvPlayer.cs:525-577`），不是写文件、不是抓 `SwapChainPanel`。
- 不用 XAML acrylic 的原因写在类注释（`:23-28`）：**acrylic/backdrop 看不到 SwapChainPanel，像素在独立合成层**。
- 引擎 `Win2D GaussianBlurEffect`，专用后台线程，`CanvasDevice.GetSharedDevice()`，**`BlurAmount = 9f`**、`Optimization = Speed`、`BorderMode = Hard`。
- **先降采样再模糊**：长边压到 **`TargetPixels = 320`** ⇒ 9 px 半径作用在 320 宽图上。**这是它便宜的根因。**
- 抓帧 **4 Hz / 250 ms**；注释说明从 8 Hz 降到 4 Hz 是因为 GPU→CPU readback 减半，曾把 device loss 放大成 hang。
- 抓帧是 **worker 自旋 + `Thread.Sleep(delay)`**，不是定时器；合帧用 `Interlocked.Exchange(ref _queued, 1)` 单槽去重（`:895-899`）。
- 纹理→XAML：`CanvasRenderTarget.GetPixelBytes()` → `byte[]` → UI 线程 → **`WriteableBitmap` + `PixelBuffer.AsStream().Write` + `Invalidate()`** → `ImageBrush`（`:920-939`）。
  **不用 `SoftwareBitmapSource`、不用 `CompositionSurfaceBrush`。**
- 四档：`Fixed`（可见时抓一次 latch）/ `Dynamic`（默认，仅可见时抓）/ `Always` / `Solid`（**完全不抓，`Register` 直接 return 不启 worker**）。
- 暂停时不抓帧（`GetPropertyFlag("pause")` 且非 Fixed 首帧则跳过）；失败退避 2 s → 5 s（连续 3 次失败 / 20 空帧）。
- 黑边处理：读 `osd-dimensions/w|h|ml|mt|mr|mb`，把边缘像素**向外复制**铺满 letterbox/pillarbox 避接缝；扩展量要除以 `XamlRoot.RasterizationScale`。
- PiP/迷你自动挂起：`Suspend()` 把 mode 存进 `_pendingMode` 再强切 `Solid`；**用计数器而非布尔量**（`_chromeBlurSuspendCount++/--`），否则 mini→PiP 过渡中途会误恢复；`HideMiniPlayer` 第一行**无条件** `ResumeChromeBlur("mini")` 防进场失败留永久挂起。

> **对我们的判断**：音乐播放器没有视频帧，这条路线整体不可用。能借的只有「降采样到 ~320 再模糊」「后台线程 + 单槽合帧」
> 两条工程判断——而我们已经用 Win2D → `SoftwareBitmapSource` 实现了等价且更省的路径（`RenderWidth=200`、`BlurAmount=12`，
> 一次渲染不重抓），**不需要改**。

**（2）模式状态机：副作用委托注入、失败可回滚**

- `Core/State/ModeStateMachine.cs`：`enum ModeTransitionReason { None, SameMode, Reentrant, ApplyFailed, RolledBack }`（`:6`）；
  `readonly record struct ModePlan(PlayerMode Mode, bool IsAlwaysOnTop, bool HidesMainVideo, bool ShowsChrome, bool UsesCompactWindow)`（`:41-46`）；
  策略表 `static class ModePolicy.For`（`:49-80`，`Fullscreen` 保留 chrome、`PiP` 隐藏主画面、`Mini` 是紧凑且置顶）。
- `public ModeTransitionResult Request(PlayerMode target, Func<PlayerMode, bool>? apply = null)`（`:122`）：
  重入 → `Reentrant`（`:126`）；同态 → `SameMode`（`:131`）；`apply` 返回 false → `ApplyFailed`（`:159`）；
  **失败后状态不变，并 best-effort 反向调用一次 `apply(previous)`，记 `RolledBack`**（`:178`，注释「so partial side effects do not strand the UI」）。
- ⇒ 状态机本身不碰 WinUI（纯 BCL，191 行），可单测、可回滚。

**（3）mpv 线程边界**

- 专用后台线程 `mpv-event`；**`mpv_wait_event(_handle, 1.0)` 超时 1 s**，返回 0 就 `continue`（靠超时保证 token 能被检查）；
- 事件在 mpv 线程上**同步 `Invoke`**，marshal 责任明确划给消费侧；消费侧每个 handler 第一件事就是 `DispatcherQueue.TryEnqueue`。
- 命令回值用 `ConcurrentDictionary<ulong,string> _pendingCommands` + `ev.ReplyUserData` 作 correlator。
- **阻塞型 API 只允许后台线程调**：`ScreenshotRaw` 注释「Only call this off the UI thread; a 4K frame is tens of megabytes」。

**（4）主题令牌**

- `Themes/Tokens.xaml`（241 行，167 个 `x:Key`）三套 `ThemeDictionaries`：`Dark`/`Light`/`HighContrast`，**键名完全一致**（约 60 个 brush 键，其余是 `x:Double`/`FontFamily`/`CornerRadius`）。
- 价值观注释（`:72-74`）：「brushes (not raw colours) so HighContrast can swap in a flat system brush」⇒ **令牌给 brush 不给裸色**。
- HighContrast 全映射系统色；渐变的 `MiniCoverFallbackBrush` 在 HighContrast 降级为 `SolidColorBrush`；`AccentBrush` 用 `SystemAccentColor`。
- 尺寸/字号令牌（`:219-241`）：`TitleBarHeight=40`、`BottomOscHeight=64`、`FloatingOscWidth=460`、`OscButtonSize=28`、`SidebarWidth=360`、
  `IconSize=14`、`PanelCornerRadius=8`、`CardCornerRadius=8`、`ThumbCornerRadius=4`、`BodyFontSize=13`、`CaptionFontSize=11`、`TitleFontSize=13`；
  `AppFont=Segoe UI Variable Text`、`DisplayFont=Segoe UI Variable Display`。
- **没有动画时长令牌、没有间距令牌**（时长硬编码、间距散落在各 XAML）——这点与我们相同，不必羡慕。
- 主题切换：`Application.RequestedTheme` 启动时锁死 ⇒ App 级监听器驱动；System 档解析成**具体** Dark/Light（`luminance=(R*299+G*587+B*114)/1000`，`<128` 为 Dark）；
  `ColorValuesChanged` 在 worker 线程触发必须 `TryEnqueue`；去重键 `(ThemeMode, ElementTheme)`。
- **单窗口设 `RootGrid.RequestedTheme` 后还要额外给 `Osd` 再设一次**——`OsdText` 在首次主题 pass 前已加载，`ThemeResource` 会保留构造时的 dark 值。
  **这条对我们直接适用**：我们 `MusicBackdropScrim.Opacity` 与 `ThemeColor("MpvMusicPageBrush")` 都是在代码里读的，主题切换时必须重算一遍。

**（5）减少动态**

- `private bool AnimationsEnabled => _settings.AnimationsEnabled && SystemAnimationsEnabled;`（`MainWindow.xaml.cs:137-158`），
  `SystemAnimationsEnabled` 懒读 `new Windows.UI.ViewManagement.UISettings().AnimationsEnabled` 并缓存（try/catch 兜底 true）。
- 语义在三档 `SidebarAnimationMode{ None, Fade, Slide }`，注释「Reduced motion: cross-fade only」→ Fade。
- 关闭动画时**直接跳终态**而非缩短时长。

**（6）分层：`Wiina.Core` 对 WinRT/WinUI 零引用**

`git grep -lE "using (Windows|Microsoft\.UI|WinRT|System\.Windows)" HEAD -- src/Wiina.Core` 无命中，`net10.0`。
纯 BCL 可移植清单（仍受 GPL，只读不抄）：`State/OscVisibilityController.cs`、`State/OscPositioning.cs`、
`State/ThumbnailHoverState.cs`、`State/ThumbnailPolicy.cs`、`State/VolumeMapping.cs`、`State/FrameMargins.cs`、
`State/MiniPlayerLayout.cs`、`State/SidebarState.cs`、`State/ModeStateMachine.cs`、`Text/TimeFormatter.cs`、
`Settings/SettingsSearch.cs`、`Settings/SettingsNavigation.cs`、`Settings/QuickSettings.cs`、`Osd/OsdQueue.cs`、
`Input/KeyChord.cs`、`Files/PlaylistMove.cs`、`Playback/RenderWatchdog.cs`。
拆分原则：**纯规则进 Core（可单测），partial 只做 WinUI 桥**。九个 partial（行数为 `git show` 实测）：
`MainWindow.xaml.cs` 3846、`Playback` 2938、`Menu` 1162、`Sidebar` 1175、`Modes` 1117、`Settings` 874、`Osd` 862、`Stats` 347、`Watchdog` 286、`Power` 76。

**（7）文档方法论（这条对我们的调研交付直接有用）**

- `docs/acceptance/README.md:5-11` 定模板，`v1.1.0.md … v1.3.11.md` 每版一页；模板字段固定为
  「分支 / 提交 / 日期 / 环境（Windows build + .NET + libmpv + GPU）/ 交付范围 checklist / 验收清单表 `| # | 项目 | 结果 | 证据 |`（✅/❌/n/a）/ 运行方式 / 已知问题与偏离规格 / 许可证检查 / 下一步」。
- **残余风险显式留在表里**（「真实鼠标/多显示器/150% DPI 验收待人工」「自绘 caption 仍可能比 DWM 非客户区晚 ≥1 帧」）。
- 归档页引用的截图**留在原目录不动**、只重算链接深度。
- `docs/PLAN.md` 只有 12 行是重定向 stub；真正有价值的是 `docs/archive/planning/PLAN.md`（600 行，含 3.2 视频管线 / 3.3 线程与事件模型 / 3.4 显式状态机），
  且归档版头部自带一张「计划中的说法 | 实际」校正表。

### 3.4 wiina 值得学 / 不适用

**值得学**：窄宽压缩优先级（420/340/290，时间轴永不被压）、绝对定位 + 归一化持久化、5 DIP 抖动阈值与 200 ms 指针看门狗、
「先 Measure 再定位」防漂移、缩略图三态机防黑闪、状态机副作用委托注入可回滚、`mpv_wait_event` 超时 1 s + 消费侧 marshal、
主题令牌给 brush 不给裸色、主题切换要补一次「已加载控件」的二次设置、`AnimationsEnabled = 用户开关 && 系统开关`、
「纯规则进 Core、UI 只做桥」、每版一页验收 + 残余显式列出。

**不适用**：ChromeBlur 整条链路（我们没有视频帧）；浮动 OSC 的拖动/停靠（我们暂缓交互）；
它的亚克力四档质感（我们的模糊墙来自封面，不走 mpv 帧）；11 页设置（我们设置页暂不重构）。

---

## 四、MediaPlayerElement 标准做法与必须处理的边界

官方文档 `https://learn.microsoft.com/zh-cn/windows/apps/develop/ui/controls/media-playback` 的正文要点，
加上两篇它没覆盖的（`integrate-with-systemmediatransportcontrols`、`background-audio`）：

### 4.1 控件与布局

- 播放音视频用 `MediaPlayerElement`；**深色主题对多数娱乐场景更好**（暗背景对比度更好、控制栏不干扰观感）；
  播放视频时鼓励全屏而非嵌入式；**有屏幕空间就用双行布局**（比压缩单行布局控件空间更多、更易用）。
- 传输控件是 `MediaTransportControls`，`AreTransportControlsEnabled` 开关；支持单行/双行；可自定义。
- `Stretch` 四值：`None`（原始分辨率，可能裁剪/黑边）/ `Uniform`（保纵横比，可能黑边）/ `UniformToFill`（填满，可能裁剪）/ `Fill`（填满不保纵横比）。

### 4.2 媒体源切换（最容易踩的一条）

- **`Source` 设相对 URI（`ms-appx`/`ms-resource`）只对用 Windows Application Packaging Project 打包的应用有效。**
  非打包应用必须把 `ms-appx:///` 转成完全解析的 `file:///` URI。**我们是非打包 AOT 部署，这条直接影响我们。**
- 设源三种形态：`MediaSource.CreateFromUri(Uri)`、`MediaSource.CreateFromStorageFile(StorageFile)`、
  高级场景（播放列表、切换音频语言、自定义元数据轨道）把 `Source` 设为 `MediaPlaybackItem` 或 `MediaPlaybackList`。
- 从 Internet 打开需在 `Package.appxmanifest` 声明 **Internet (Client)** 能力。
- `FileOpenPicker` **不需要任何能力**；只需 `WinRT.Interop.InitializeWithWindow.Initialize(openPicker, WindowNative.GetWindowHandle(this))`。
  **只有需要无交互枚举 Music/Video 文件夹时才声明「音乐库/视频库」能力。**

### 4.3 状态管理与周边

- `MediaPlayerElement.MediaPlayer.PlaybackSession`（`MediaPlaybackSession`）持有 `PlaybackRate`/`PlaybackState`/`Position`；
  用 `PlaybackStateChanged` 事件驱动周边逻辑。
- **`PosterSource` 的四种显示时机**：① 未设有效源（未设 / null / 源无效即 `MediaFailed`）② 已设源但 `MediaOpened` 未发生
  ③ 流式传输到另一台设备 ④ **媒体为纯音频**。——第 ④ 条说明「音乐播放器的封面应当走 `PosterSource` 语义」。
- **屏幕常亮**：`DisplayRequest.RequestActive()` / `RequestRelease()`；释放时机是「因带宽/用户操作/缓冲/调整尺寸而暂停」「播放停止」「播放错误」；
  判定视频用 `playbackSession.NaturalVideoHeight != 0`；Windows 会在应用移出屏幕时自动停用、回前台自动恢复。
  （**音乐播放器不应请求常亮**——我们目前也没有，正确。）
- 低延迟：`MediaPlayer.RealTimePlayback = true`（更耗资源、更不省电）。

### 4.4 SMTC

- **自动集成**：从 Windows 10 1607 起，用 `MediaPlayer` 播放的应用默认自动与 SMTC 集成。`new MediaPlayer()` + 赋 `Source` 即可。
- **多个 `MediaPlayer` = SMTC 里多个选项卡**；当前选中的那个才受控件影响。
- 元数据：`mediaPlaybackItem.GetDisplayProperties()` → **必须设 `props.Type`**（`MediaPlaybackType.Music`/`Video`）→
  `props.MusicProperties.Title/Artist/Genres` → `mediaPlaybackItem.ApplyDisplayProperties(props)`。
  **`Type` 即使不提供其他元数据也必须设**，它帮系统正确处理媒体，包括**防止屏保在播放期间激活**。
- 改/替代默认命令：`mediaPlayer.CommandManager`（`MediaPlaybackCommandManager`），每命令一对 `XxxReceived` + `XxxBehavior`；
  `XxxBehavior.EnablingRule = MediaCommandEnablingRule.{Auto,Never,Always}`；
  `IsEnabledChanged` 可同步自己的 UI（`sender.IsEnabled`）。
- 完全覆盖某命令：`PreviousReceived` 里 `var deferral = args.GetDeferral();` → `if (args.Handled != true) { args.Handled = true; …… }` → `deferral.Complete();`。
- **必须手动控制 SMTC 的三种情形**：① 用 `MediaTimelineController` ② 多个 `MediaPlayer` 但只想给一个 SMTC 条目
  ③ **用 `MediaPlayer` 以外的 API（如 `AudioGraph`）**。
  ⇒ 我们用 libmpv，字面上落在第 ③ 条。**但有个更省事的事实，见 4.4.1。**

#### 4.4.1 更正：我们的 SMTC 已经有人做了——是 libmpv 自己

先前的判断（「我们必须自己写 SMTC」）**不成立**，实测证据：

| 证据 | 位置 |
|---|---|
| 原生层在 `Initialize()` 里打开 mpv 自带的 SMTC 集成 | `src/mpvw-native/MpvPlayer.cpp:262` `SetOption("media-controls", "yes");` |
| 预览窗（`InitializeForPreview`）里关掉，避免多一个 SMTC 条目 | `src/mpvw-native/MpvPlayer.cpp:385` `SetOption("media-controls", "no");` |
| 默认 conf 也写着 | `src/mpvw-app/AppData/mpv/mpvw.conf:68` `media-controls=yes` |
| 设置项 `Mpv_media_controls` 默认 `true`，中文标签「系统媒体控制」，描述「接入系统的媒体控制面板（媒体键、音量浮层等），默认开启」 | `Domains/SettingsModel/AppSettings.Gen.cs:389-392`、`Languages/zh-CN.json:1064,708` |
| mpv 官方对该选项的定义 | `MpvConfOptions/mpv-options.json:5772-5780` `"name": "media-controls"`、`"desc": "Flag; Default: yes"`、`"group": "General"` |

mpv 的 `--media-controls` 就是 **Windows 专用的 SMTC 接入**（官方手册原文：「(Windows only) Enable integration of media control
interface SystemMediaTransportControls.」，与 `MpvConfOptions/manual-desc.en.json:344` 里我们抄下来的英文一致）。

⇒ 结论修正：**我们不需要从零实现 SMTC**。要做的是「验证它确实在工作，并把它的元数据喂好」。
mpv 从文件标签读曲名/艺术家/封面，无羁的做法（借壳 `MediaPlayer`）与我们无关。

**wiina 的写法（我也读了，作为对照）**：`src/Wiina.App/Services/SmtcService.cs:38-41`
`// A silent MediaPlayer gives us the desktop-friendly SMTC surface / (SystemMediaTransportControls.GetForCurrentView is UWP-only).`
→ `_mediaPlayer = new MediaPlayer(); _controls = _mediaPlayer.SystemMediaTransportControls;`，
然后 `DisplayUpdater.Type = MediaPlaybackType.Video`（`:73`）。
**注意它的类注释写着「Unpackaged WinUI apps obtain the per-window instance through `GetForWindow`」，但代码里并没有用 `GetForWindow`**
（全仓 `git grep GetForWindow` 只有这一行注释 + 一处无关的 `InputNonClientPointerSource.GetForWindowId`）。注释与实现不一致，属于可记录的坑。

若将来确实需要自己接管（比如要做「禁止 mpv 的 SMTC，改由我们显示更好的封面」），两条路都可行：
- **Win32 互操作**：`ISystemMediaTransportControlsInterop::GetForWindow(HWND, REFIID, void**)`，
  IID `ddb0472d-c911-4a1f-86d9-dc3d71a95f5a`，头文件 `systemmediatransportcontrolsinterop.h`，**非打包桌面应用可用**；
- **借壳**：`new MediaPlayer().SystemMediaTransportControls`（无羁与 wiina 都用这条）。

### 4.5 后台播放

- **单进程模型**（Windows 10 1607）：清单加 **`backgroundMediaPlayback`** 能力后，应用移到后台自动继续放音；
  `EnteredBackground` / `LeavingBackground` 让应用知道进出后台；后台内存上限更紧。
- **三项硬要求**：① 清单加能力 ② **若禁用 MediaPlayer 与 SMTC 自动集成（如 `CommandManager.IsEnabled = false`），
  必须自行实现 SMTC 手动集成，否则后台播放不生效**；用非 MediaPlayer API 同理 ③ 后台必须低于系统内存上限。
- 清单写法：`Package` 加 `xmlns:uap3="http://schemas.microsoft.com/appx/manifest/uap/windows10/3"` 且 `IgnorableNamespaces` 含 `uap3`，
  然后 `<Capabilities><uap3:Capability Name="backgroundMediaPlayback"/></Capabilities>`。
- 生命周期：`this.EnteredBackground += …; this.LeavingBackground += …;`（`App` 构造函数里注册）；
  handler 里**只设一个 `bool` 标志，不做长任务**（会让转后台变慢）。
- 内存：注册 `AppMemoryUsageIncreased` 与 `AppMemoryUsageLimitChanging`，在其中检查用量与上限并释放。
- 网络：`MediaStreamSource` 依赖应用通过 `SetBufferedRange` 正确上报缓冲范围；完全缓冲后不再占网络。
  后台需非媒体网络调用须包成 `MaintenanceTrigger`/`TimeTrigger`。

### 4.6 对我们（libmpv + 非打包 + AOT）逐条适用性

| 官方要求 | 我们是否适用 | 理由 |
|---|---|---|
| `MediaPlayerElement` 作为播放控件 | **不适用** | 我们播的是 mpv，画面在 `SwapChainPanel`；换控件等于换内核 |
| `ms-appx` 相对 URI 需打包 | **不适用（但结论有价值）** | 我们不设 `Source`，路径直接给 mpv |
| `PosterSource` 四时机 | **语义可借** | 「纯音频显示封面」正是我们 `MusicBackdrop`/`MusicSleeve` 要做的事 |
| `DisplayRequest` 常亮 | **不适用** | 音频不需要常亮，我们也没请求 |
| `Stretch` 四值 | **不适用** | 视频页由 mpv `keepaspect`/`panscan` 控制 |
| **SMTC 手动集成** | **不需要（已由 mpv 提供）** | `media-controls=yes` 已在 `MpvPlayer.cpp:262` 打开，见 4.4.1 |
| **`backgroundMediaPlayback` 能力** | **不适用（我们非打包）** | 我们的部署是 `C:\Apps\mpvw` 目录形态、`Get-AppxPackage -Name "*mpv*"` 返回 0 条 ⇒ 不是 MSIX 安装，清单能力不会生效。见第六节第 5 条 |
| `MediaPlaybackItem` 元数据 | **部分可借** | `props.Type` 与 `MusicProperties` 是 SMTC 显示曲名/歌手的标准写法 |

---

## 五、可执行实现建议清单

### 5.1 控件选型

| 需求 | 建议控件 | 依据 |
|---|---|---|
| 底栏整体 | `Grid` 三列 `2* / Auto / 2*`，组内 `StackPanel Spacing=7` | 无羁 `RootPlayBarView.xaml:18-22`、`:241-244`；中间组恒居中，无需算边距 |
| 进度条 + 时间码 | `Slider` 居中 + 两侧固定宽 `TextBlock` | 无羁 `:82-111`；wiina OSC `:73-93` 同为「时间码两侧、进度中间」 |
| 窄窗降级 | `VisualStateManager` + `AdaptiveTrigger MinWindowWidth`，只改 `Visibility`/列宽 | 无羁 54 处全 `MinWindowWidth`；我们已有 `MusicHost` 行内布局，加两档即可 |
| 歌词行 | `ListView`/`ItemsRepeater` + 单 `TextBlock` 模板，`Margin`/`FontWeight` 绑数据对象 | 无羁 `LyricPage.xaml:44-52`；**不要走 Win2D 自绘**（它自己都回退了） |
| 浮层/OSD | `Border` + `Canvas.SetLeft/Top` 绝对定位 | wiina；但本轮暂缓交互，仅记录 |
| 主题色 | `ThemeResource` 语义 brush，不造裸色键 | 无羁 `ColorStyle.xaml` 只有 3 个自定义键 |
| 设置页（后续） | **不要用 `NavigationView`** | wiina 自绘 200 px 左栏；`NavigationView` 在这个宽度下压缩得很难看 |

### 5.2 API / 技术点

1. **SMTC：先验证，再决定要不要重做**（见 4.4.1）。我们的 `media-controls=yes` 已经在跑，
   mpv 会带系统媒体键与音量浮层。**待查**：① 播放时 SMTC 里显示的是文件名还是标签里的曲名/艺术家
   ② 封面有没有出现（mpv 的 SMTC 会用 `metadata` 的 `coverart`，我们封面链路已经修过一圈，值得实测一次）。
   若显示不佳，再考虑「关掉 mpv 的、自己接管」，那时才需要 `GetForWindow` 或借壳。
2. **播放位置统一时钟**：单一 250 ms（或 100 ms）定时器读一次位置，再喂歌词/SMTC/UI 三处；
   我们现在歌词滚动是 16 ms `DispatcherQueueTimer`、位置来自 mpv 事件，两条时钟独立——**值得合并成「一次读、多处用」**。
3. **mpv 命令序列化到专用线程**（无羁 `AudioEngine.cs:19-105` 的 `BlockingCollection<Action>` 模式）：
   我们现在有 `_musicPath` 之类的补丁式修法（封面链路四根因），根上缺的是「所有 mpv 调用走同一线程 + 队列」。
4. **歌词索引查找改二分/游标**：无羁是线性扫描，我们不要学。
5. **`KeySpline.Reverse()`**：控制点 X/Y 互换。我们折叠/展开歌词面板时正好需要一对互反曲线。
6. **动画只允许 GPU 合成属性**（`Opacity`/`TranslateX`/`Scale`/`Rotation`），不要动 `Width`/`Height`/`Margin`。
7. **材质/主题切换**：先 `SystemBackdrop = null` 再 `RemoveAllSystemBackdropTargets()`，再设新的；切换后**对已加载控件补一次主题重算**
   （我们的 `MusicBackdropScrim.Opacity`、`ThemeColor("MpvMusicPageBrush")` 都属这一类）。
8. **减少动态 = 用户开关 && 系统开关**，关时直接跳终态而不是缩短时长。

### 5.3 代码结构

```
src/mpvw-app/
  Domains/Playback/Audio/        # 纯 BCL，可被 tests/conf 覆盖（现状已如此）
    AlbumColorExtractor.cs       # MCU 取色（保持）
    MusicBackdropGradient.cs     # 生成式渐变（纯 BCL，tone 锁定亮度）
    LyricPalette.cs              # 对比度求解（保持）
    LyricIndex.cs                # 当前行的二分查找（纯 BCL）
    LyricSpring.cs               # 弹簧（保持）
    MusicStageLayout.cs          # 版式算术（保持）
  Domains/Playback/Integration/  # ← 建议新增（照着 Wiina.Core 的边界）
    SmtcPresenter.cs             # SMTC 元数据 + 按钮转发，纯规则部分可单测
    PlaybackClock.cs             # 单一位置源，向歌词/SMTC/UI 广播
    MediaCommandRouter.cs        # 把 mpv/UI 动作映射成命令枚举，不碰 WinUI
  Domains/Playback/MpvPlayerPage*.cs  # 只做 WinUI 桥（现状接近）
```

理由：wiina 的 `Wiina.Core` 对 WinRT 零引用、纯规则可单测，而我们的 `tests/conf/mpv-conf-test.csproj` 是 `net10.0`（无 Windows 目标），
**任何要进单测的新文件必须纯 BCL**——这条边界两边完全一致，可以照抄结构而不抄代码。

> **2026-11-16 更新**：模糊封面墙与 0.42 压暗已被生成式渐变取代（`MusicBackdropGradient.cs`），
> `CoverBackdrop.cs` 与 Win2D 依赖同时移除；`ApplyLyricColors` 的「按列测墙」(`ReadingColumnWorst`) 也一并删除。
> 理由是算术的而不是审美的：实测墙区亮度跨度 0.0213–0.1944，白字在亮端只有 4.30:1、黑字在暗端只有 1.43:1，
> 任何单一文字色都过不了 AA；渐变的每个停止点亮度由 HCT tone 直接决定，最亮端钉在 tone 44（白字 5.57:1）。
> 上面 §5.2 第 7 条提到的 `MusicBackdropScrim.Opacity` 已不存在，主题重算改为 `ActualThemeChanged` 重画渐变与文字。
> 第 4 条「歌词索引改二分」已落地（`LyricIndex.cs`）。

---

## 六、不确定性（单列，请自行筛选）

| # | 不确定项 | 现状 | 还需看什么才能确认 |
|---|---|---|---|
| 1 | 无羁是否**借鉴过**官方播放器的设计稿（非代码） | 无法证伪。仓库无设计文档、无 Figma、无参考说明；但排版数值与官方高度接近 | 无法从公开仓库确认。**只能确认「没有复用代码/资源」** |
| 2 | 无羁「看起来像官方」的具体来源 | 我的推断是「同一套 Fluent 度量习惯 + 音乐播放器通用版式」，**这是推断不是实测** | 需要看官方 UWP 播放器的 XAML（不可得）或作者自述 |
| 3 | 无羁的 Win2D 歌词渲染器为何被注释 | 只知结果（`LyricPage.xaml:154-158` 在注释里），不知原因 | 需要读 commit 历史——但仓库 shallow clone 只有 1 个 commit（`8818eb4`），**不可得** |
| 4 | wiina 的 `ChromeBlur` 在 4K/HDR 下的实际开销 | README 只说「减半 readback」，未给 ms 数 | 需要实机 profile；与本任务无关 |
| 5 | `SystemMediaTransportControls.GetForWindow` 在当前 WASDK 2.5.1 + 非打包 AOT 下是否可用 | **未实测**。相关事实：`ISystemMediaTransportControlsInterop::GetForWindow(HWND,…)`（IID `ddb0472d-c911-4a1f-86d9-dc3d71a95f5a`）是 Win32 接口，不依赖打包；`SystemMediaTransportControls.GetForCurrentView` 才是 UWP-only | 写一个最小 AOT 探针实测（照我们验 Win2D 的方式）。**目前不需要**，因为 mpv 已经在做 |
| 6 | 非打包应用能否声明 `backgroundMediaPlayback` | **不适用**：我们就是目录部署（`C:\Apps\mpvw`，`Get-AppxPackage -Name "*mpv*"` = 0 条）⇒ 清单里的能力根本不会生效。当前能「最小化继续播」是因为 mpv 在进程内独立播放，与本能力无关 | 若要真正支持后台/关机续播，得换 MSIX 打包或做任务栏驻留；这是一个产品决策，不是代码问题 |
| 7 | 我们的 mpv 是否已有 SMTC 集成 | **已查清：有**。`MpvPlayer.cpp:262` `SetOption("media-controls","yes")`、`mpvw.conf:68` 同、设置项 `Mpv_media_controls` 默认 `true`。见 4.4.1 | 剩余待实测：SMTC 卡片里显示的是文件名还是标签、封面是否出现 |
| 8 | 我们的主题切换后，歌词配色与墙面测量会不会重算 | **已查清：不会，这是一个确定的 bug（两处）**。① `ApplyLyricColors()` 只在 `:369`（封面加载后）与 `:624` 被调用，`ApplyPalette()` 只在 `:324`、`:349` 被调用；全 `Domains/Playback/` 只有 `Controls/LibraryCard.xaml.cs:186` 订阅了 `ActualThemeChanged`，音乐页没有 ⇒ 切主题后 `ThemeColor("MpvMusicPageBrush")` 的读取值变了，但文字颜色不会重算。② `BackdropResult` 把创建时的 `Scrim` 存成字段（`CoverBackdrop.cs` 的 record 第 7 项），`Measure()` 用它算亮度 ⇒ 切主题后 `Measure` 仍用旧 scrim 的页底色，测出来的墙亮度是错的。**注意：scrim 本身没有烤进位图**——`CreateAsync` 只 `Clear` 黑再 `DrawImage(blur)`，叠加的暗色是 XAML 里独立的 `<Rectangle x:Name="MusicBackdropScrim" Fill="{ThemeResource MpvMusicPageBrush}" Opacity="0"/>`（`MpvPlayerPage.xaml:3182-3185`），它自己会跟主题走 | 修法：音乐页 `Loaded` 里加 `ActualThemeChanged += (_,_) => { ApplyBackdrop(上次的流) 或至少重测 Measure; ApplyLyricColors(); }`。**未做运行时验证**，仅代码路径确认 |
| 9 | 无羁的 `117` 底栏高与官方 `98.29` 差异 | 两者不是同一个东西：官方 98.29 是 client 内底栏，无羁 117 含 32 的进度行 | 已澄清，无需再查 |
| 10 | wiina 的 `TargetPixels=320 / BlurAmount=9` 能否直接搬到封面模糊 | **不建议**。它是 320 宽的**视频帧**、9 px 半径；我们的封面是 200 宽、12 px 半径，已实测够平滑 | 无需再查，我们上一轮半径扫描已确认 `12` 维持 |

---

## 七、许可证红线

- 无羁 = **AGPL-3.0**（`LICENSE:1-2`）；`Helpers/Animations/`、`LyricRenderer/`、`Services/` 三目录 grep
  `copyright|licensed under|MIT License|Apache License|ported from|based on` **0 命中** ⇒ 无「个别文件宽松」的例外可主张。
- wiina = **GPL-3.0-only**（`README.md:278`、`docs/licensing/AUDIT.md:3`）。
- 本仓库 = **LGPL-2.1**。**AGPL/GPL 与 LGPL 在「复制代码」这一动作上不兼容**：粘任何源码片段（哪怕 20 行、含注释）
  都会让本仓库落入 AGPL/GPL 传染范围。
- **不可抄**：两个仓库的任何 `.cs` / `.xaml` / `.md` 正文、XML 文档注释原文。
  特别是 wiina 的 `Tokens.xaml`、`Controls.xaml` 整份 XAML（键名体系也落在「选择与编排」的版权射程内）。
- **可用**：算法思想、几何常量、时长数值、交互决策（「5 px 不唤醒」「时间轴永不压窗口」这类），
  以及 `F = -kx - cv` 这种教科书公式。**但数值要按我们自己的体系重算一遍，不要整表照搬。**
- 若要留来源痕迹，在 NOTICE 写「参考自 <项目>（<许可证>）的公开行为描述，未复制代码」——不产生传染，但来源清晰。
