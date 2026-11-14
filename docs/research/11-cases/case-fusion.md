# zoinve/Fusion「正在播放」页 · 视觉与排版拆解

对象：`zoinve/Fusion`（C# WinUI 3，`net9.0-windows10.0.19041.0`，MIT，0★，单人项目，最后推送 2026-08-23）
commit `07f41ae65a893f220cc68e870d3140562b8873df`

**定位声明（必读）**：这不是一个「成熟案例」，是一个 0 star 的个人 WinUI 3 网易云客户端原型。选它只有一个理由——**它和我们是同一个技术栈（WinUI 3 + XAML）**，所以它能回答一个别处问不到的问题：一个人在 WinUI 3 里写播放页，会写出什么，会踩哪些坑。它的数值**不能当设计标准引用**，只能当「同栈实现的参照样本」引用。下文凡涉及「好不好」的判断都标注为判断。

---

## A. 结构与层级

整页是一个 `Grid x:Name="RootGrid"`（`NowPlayingPage.xaml:56`），五个星号比例列（`:70-76`）：

```
14*  |  34*          | 9*  |  30*        | 13*
左留白   左播放器列        中缝    歌词列        右留白
```

左列内部再分六个星号比例行（`:79-87`）：

```
13*  顶部空白
56*  封面（Grid.Row=1，:90-102）
12*  信息区（:104-155）
4*   进度区（:157-205）
8*   控制区（:207-259）
7*   底部空白
```

右列 `Grid.Column="3"`（`:263`）只放歌词；右上角另有一个浮层 `StackPanel`（`:337-376`，`Column="3" ColumnSpan="2"`，两个按钮）。

**全部是星号比例，没有一个固定像素列**——这一点和 elisa 的「减法公式」、官方播放器的「全幅模糊 + 左下角卡片」都不同，是第三种思路：整页按窗宽窗高**等比切分**。代价见 E 节。

视觉主体的判定：封面 `Border` 是唯一带 `Viewbox` 的元素（`:91`），也是唯一有 `CornerRadius="20"`（`:92`）和唯一被 `Viewbox Stretch="Uniform"` 主动缩放的元素。面积上它占 `56% × 窗高`，而在 3864×2088 这种超宽窗口下会涨到 1169 DIP 边长——**它有成长为整个屏幕的潜力，这是设计缺陷不是设计目标**（判断）。

## B. 视觉层级

层级由「字号 + 不透明度」两个维度叠加，共 6 档：

| 档 | 元素 | 字号 | 字重 | 不透明度 | 出处 |
|---|---|---|---|---|---|
| 1 | 曲名 | 24 | SemiBold | 1.0（默认） | `:109-116` |
| 2 | 歌词当前行 | 24 | SemiBold | 1.0 | `:299-304` |
| 3 | 歌手 | 15 | Normal | 0.6 | `:120-128` |
| 4 | 歌词非当前行 | 24 | SemiBold | 0.42 | `:15`（转换器）`:299-304` |
| 5 | 译文 | 16 | SemiBold | 0.45 | `:305-311` |
| 6 | 专辑 / 音质 / ID / 时间码 | 13 / 13 / 13 / 11 | Normal | 0.45 | `:129-154`、`:192-202` |

### 值得注意的一处

曲名和歌词用了**同一个字号 24**（`:111`、`:300`），区分靠的是颜色通道：曲名是主题主文字色，歌词当前行也是主文字色——两者完全同级。也就是说在 Fusion 里「正在播放的曲名」和「正在唱的那句词」**视觉权重相等**。官方播放器没这个问题（它根本没有歌词列）。

### 层级靠不透明度而不是字号

从 24 到 15 是 1.6 倍，但 15→13→11 挤在 1.36 倍内（`:122`、`:131`、`:194`）。真正的降级手段是 alpha：`0.6`（`:123`）、`0.45`（`:132`、`:141`、`:148`、`:195`、`:201`）、`0.42`（`:15`）、`0.35`（`:272`）、`0.4`（`:330`）。**八个不透明度字面值，没有一个是令牌**。这和 elisa 的结论相反（elisa 明确拒绝在模糊背景上用 alpha 降级，改用字重），原因也清楚：Fusion **没有模糊背景**，背景是一个纯色（见 C 节），所以 alpha 不会掉对比度。

## C. 间距

### 结构间距：全部来自星号比例

在官方播放器实测的同一个窗口尺寸（1429 × 823 DIP）下解这套比例：

| 列 | 比例 | 实得 DIP |
|---|---|---|
| 左留白 | 14* | 200.1 |
| 左播放器列 | 34* | 485.9 |
| 中缝 | 9* | 128.6 |
| 歌词列 | 30* | 428.7 |
| 右留白 | 13* | 185.8 |

| 行（左列内） | 比例 | 实得 DIP |
|---|---|---|
| 顶部空白 | 13* | 107.0 |
| 封面 | 56* | 460.8 |
| 信息区 | 12* | 98.7 |
| 进度区 | 4* | 32.9 |
| 控制区 | 8* | 65.8 |
| 底部空白 | 7* | 57.6 |

左右留白合计 27%（=386 DIP），而内容（封面 + 歌词）占 64%。**两侧留白比中缝的 4 倍还多**，这是把内容「挤在中间」的做法，视觉上像一张封面页而不是一个播放器（判断）。

### 元素间距：全是字面值

| 值 | 用处 | 出处 |
|---|---|---|
| `2` | 曲名/歌手/专辑三行之间（`StackPanel Spacing`） | `:108` |
| `2` | 进度条与时间码之间（`RowSpacing`） | `:159` |
| `16` | 五个控制键之间（`StackPanel Spacing`） | `:212` |
| `0,12` | 歌词每项的内边距 | `:298` |
| `0,16,24,0` | 右上角浮层的内边距 | `:341` |
| `0,0,12,20` | 译文开关的边距 | `:325` |

**这六个值一个都没走 `Spacing.xaml`**——原因见 G 节第 1 条，那是这份报告里最该引以为戒的发现。

### 圆角与命中区

| 值 | 用处 | 出处 |
|---|---|---|
| 20 | 封面 | `:96` |
| 20 / 28 | 控制键 40×40 / 播放键 56×56（即半径恒定 = 边长的一半） | `:219`、`:228`、`:237` … |
| 18 | 右上角 36×36 按钮 | `:353`、`:373` |
| 16 | 译文开关 32×32 | `:329` |
| 2 | 进度条轨道/填充 4 高 | `:180`、`:188` |

进度条的**命中区是 20 DIP，视觉高度只有 4 DIP**（`:168` 的 `ProgressBarHost Height="20"` 包着 `:177` 的 `Border Height="4"`）。命中区/可视比 = 5:1。这是这份代码里**最值得直接抄走的一个技巧**。

## D. 配色

### 背景：不是模糊，是「从封面算出来的纯色」

`NowPlayingBackgroundBrush` 初始 `#FF121212`（`NowPlayingPage.xaml:67`），运行时被改写成从封面提取的色调（`NowPlayingPage.xaml.cs:624`）。**全文件 `Blur` 关键字命中 0 次**（我 grep 过 `src/YPM.UI/*`），所以它不是毛玻璃，也不是渐变——是**单一纯色**。

提取流程（`NowPlayingPage.xaml.cs`）：

1. 封面缩到不超过 **96×96**（`:528-532` 的 `BitmapTransform ScaledWidth/ScaledHeight = Math.Min(96, …)`），解码为 `Bgra8`（`:534-539`）。
2. 遍历采样，**每 16 字节取一个像素**（`:552`），跳过 `alpha < 32`（`:559-562`）、跳过亮度 `<0.08` 或 `>0.92`（`:569-572`）。
3. 加权平均，权重 = `max(0.05, (0.35 + 饱和度×0.65) × (1 − |亮度−0.55|×1.4))`（`:574-576`）——**偏爱中等亮度的高饱和像素**。
4. `ToMonetTone()`（`:595-620`）：向灰色回撤 28%（`:598-600`），再压成 `18 + c×0.62`（`:602-604`），最后若最大通道仍 `< 72` 则整体放大到 72（`:606-613`）。

**最终背景 = 封面加权平均色 → 去饱和 28% → 压暗到 (c×0.62 + 18) → 亮度下限 72。** 用我们官方播放器的实测值对照：官方背景 luma **53.7**，封面 luma **143.8**，比值 **0.373**；Fusion 的映射 `18 + 143.8×0.62 = 107.2`——**比官方亮了整整一倍**（判断：这是它页面看起来「发灰」的直接原因之一）。

### 进度条颜色也是算出来的

`NowPlayingAccentBrush` `#FFD7D7D7`（`:62`）、`NowPlayingTrackBrush` `#66FFFFFF`（`:63`）都是初始值，运行时重算（`:625-626`）：

- 已播部分：`LiftChannel(bg, 0.42)` 再 `饱和度×1.2`，alpha 255（`:629-637`）
- 未播轨道：`LiftChannel(bg, 0.18)` 再 `饱和度×0.82`，**alpha 150**（`:639-647`）
- `LiftChannel(c, a) = c + (255 − c) × a`（`:649-652`）——向上提亮，不是向下压

即：**已播/未播的区分靠同一色相的两种提亮量 + 两种 alpha**，不是两个不同颜色。这个做法在纯色背景上很干净，可以借。

### 切换动效

换歌时三个 brush 各自做 `ColorAnimation`：**420 ms，`CubicEase EaseOut`，`EnableDependentAnimation = true`**（`:680-686`）。`EnableDependentAnimation` 意味着它在 UI 线程上跑——**这是 420 ms 的唯一代价，也是它不能被 Composition 化的原因**（判断）。

### 三套主题令牌都在，但播放页一个没用

`Colors.xaml`（32 个 `Color` 键，`:6-38`）、`Fonts.xaml`（8 个字号 + 2 个字族，`:10-19`）、`Spacing.xaml`（间距 7 档、圆角 4 档、图标 4 档、封面 5 档、`PlayerBarHeight` 72、`NavBarWidth` 220/48、`PagePadding 32,24,32,24`、`CardPadding 16`、`ListItemPadding 12,8,12,8`，`:5-35`）— 设计令牌系统是**齐全的**。

但逐键统计这些令牌在仓库里被几个文件引用：

| 令牌 | 定义处 | 被引用文件数 |
|---|---|---|
| `SpacingXS` … `SpacingXXXL`（7 个） | `Spacing.xaml:5-11` | **1**（只有自己） |
| `CoverSizeXS/MD/XL` | `Spacing.xaml:23-27` | **1**（只有自己） |
| `PlayerBarHeight` / `NavBarWidth` | `Spacing.xaml:29-30` | **1**（只有自己） |
| `PagePadding` | `Spacing.xaml:33` | **1**（只有自己） |
| `CornerRadiusSM/MD` | `Spacing.xaml:13-14` | 2（`Spacing.xaml` + `Styles.xaml`） |
| `CaptionFontSize` / `BodyFontSize` / `TitleFontSize` | `Fonts.xaml:13-17` | 2（`Fonts.xaml` + `Styles.xaml`） |

**`NowPlayingPage.xaml` 对三个令牌文件的引用数：零。** 它的 `StaticResource` 只用了 `MonoFont`（2 次，`:193`、`:199`）和三个转换器 + 三个 `Playback*Style`；`ThemeResource` 只用了 `TextFillColorSecondaryBrush` 与 `PlayerBarSubtleFillBrush` 各 1 次。页面上**所有**字号、所有间距、所有圆角、所有不透明度都是字面值。

## E. 字体

`PrimaryFont = Segoe UI Variable, Microsoft YaHei UI, Yu Gothic UI, Noto Sans SC, Noto Sans JP`（`Fonts.xaml:10`），注释（`:6-8`）说明这是「西文用 Segoe UI Variable，中文落 Microsoft YaHei UI，日文落 Yu Gothic / Noto Sans JP」的**逗号回退链**，因为「WinUI resolves comma-separated FontFamily names left-to-right」。

树里定义的 8 档字阶是 12 / 14 / 16 / 18 / 22 / 28 / 36（`Fonts.xaml:13-19`），播放页实际用了 11 / 13 / 14 / 15 / 16 / 18 / 22 / 24 八种字号，**八个值与令牌表全部不重合**：

| 播放页字号 | 出现次数 | 令牌表里有吗 |
|---|---|---|
| 11 | 2（时间码，等宽字体） | 无 |
| 13 | 4（专辑/音质/ID/译文开关） | 无（令牌是 12） |
| 14 | 4（无歌词提示/全屏图标×2/歌词字号回退） | 无（令牌是 14 ✓ 但未引用） |
| 15 | 1（歌手） | 无 |
| 16 | 3（译文/模式图标/关闭图标） | 无（令牌 16 ✓ 未引用） |
| 18 | 2（上一首/下一首图标） | 无（令牌 18 ✓ 未引用） |
| 22 | 1（播放图标） | 无（令牌 22 ✓ 未引用） |
| 24 | 2（曲名/歌词） | 无 |

即：**令牌表漂亮、播放页裸奔**。这是「有设计系统但没人遵守」的教科书案例。

字重只有两档：`SemiBold`（曲名 `:112`、歌词 `:301`、译文 `:307`）与默认 Normal。全页无 `Bold`、无 `Light`。

等宽字体（`Cascadia Code, Consolas, monospace`，`Fonts.xaml:11`）只用在时间码（`:193`、`:199`）——**但没有用 `tnum` 特性**，Consolas 的数字本身等宽已足够。

## F. 响应式

### 播放页没有任何断点

grep `AdaptiveTrigger` / `VisualState` / `MinWindowWidth`：`NowPlayingPage.xaml` 与 `.xaml.cs` **命中 0**。全仓只有三个页面有断点，值都是 `920`：

- `src/YPM.UI/Pages/AlbumPage.xaml:32` — `<AdaptiveTrigger MinWindowWidth="920" />`
- `src/YPM.UI/Pages/ArtistPage.xaml:32` — 同值
- `src/YPM.UI/Pages/PlaylistPage.xaml:30` — 同值

播放页的「响应式」全部交给星号比例：窗口变宽 → 五列按 14:34:9:30:13 等比放大；窗口变高 → 六行按 13:56:12:4:8:7 等比放大。**没有任何东西会塌掉、折行、隐藏或重排**，唯一的行为是「所有东西一起变大变小」。

### 副作用：封面会无限长

封面 `Border` 写死 `500×500`，但外层套了 `Viewbox Stretch="Uniform"`（`:91`），所以它按 `min(56%窗高, 34%窗宽)` 缩放：

| 窗口 DIP | 封面边长 DIP | 占窗高 | 曲名/封面比 |
|---|---|---|---|
| 900 × 648 | 306.0 | 47% | 7.8% |
| 1100 × 700 | 374.0 | 53% | 6.4% |
| 1429 × 823 | 460.9 | 56% | 5.2% |
| 1646 × 913 | 511.3 | 56% | 4.7% |
| 2880 × 1598 | 894.9 | 56% | 2.7% |
| 3864 × 2088 | 1169.3 | 56% | 2.1% |

**字号是固定 DIP，封面是比例 DIP，两者不同步**：在全屏窗口下曲名只有封面的 2.1%，页面看起来是「一张巨大的图 + 一行很小的字」。这不是我的推测，是把 `:111` 的 `FontSize="24"` 和 `:91` 的 `Viewbox` 放在一起直接算出来的。

同样的问题也在圆角上：`CornerRadius="20"`（`:92`）写在 `500×500` 的 `Border` 里，被 `Viewbox` 一起放大，所以实际视觉圆角 = `20 × 封面边长 / 500`，**在 3864 宽窗口下是 46.8 DIP**，在 900 宽窗口下是 12.2 DIP。

### 歌词的居中靠代码补

`ListView` 的 `Header` / `Footer` 初始 `Height="0"`（`:285`、`:288`），由 `UpdateLyricsPadding()` 在 `SizeChanged` 时写成 `halfHeight − 40` 与 `halfHeight`（`NowPlayingPage.xaml.cs:207-218`）：

```csharp
var halfHeight = RightPanel.ActualHeight / 2;
LyricsHeader.Height = halfHeight - 40;
LyricsFooter.Height = halfHeight;
```

注释自认「A typical lyric line with padding is about 60-80px. For now, we use halfHeight as a base.」（`:212-214`）——**那个 `−40` 是拍的**。第 40 行的区别让首句与末句的居中位置不等高。

滚动居中另有一套 `CenterCurrentLyric()`：`targetVerticalOffset = currentOffset + position.Y − viewportHeight/2 + itemHeight/2`（`:242`），配 `FindScrollViewer` 递归查视觉树（`:253-260`）。

### 进出场动画

| 动作 | 位移 | 时长 | 缓动 | 淡入淡出 | 出处 |
|---|---|---|---|---|---|
| 进入 | `TranslateY 2000 → 0` | 0.4 s | `ExponentialEase EaseOut Exponent=7` | 0.25 s 平行 | `:21-34` |
| 退出 | `TranslateY 0 → 2000` | 0.3 s | `ExponentialEase EaseIn Exponent=7` | 0.2 s 平行 | `:38-51` |

`TranslateY` 从 2000 开始——**一个远大于任何窗口高度的数**，等价于「从屏幕外滑入」。`Exponent=7` 的指数缓动前 10% 走完约 50% 的距离（`1−2^(−7×0.1) ≈ 0.38`，按 ExponentialEase 定义），尾巴极长。入场 0.4 s / 出场 0.3 s 的 4:3 比例是常见做法。

## G. 可借鉴 / 不可借鉴

### 可借鉴

1. **进度条命中区 5 倍于可视高度**（`NowPlayingPage.xaml:168` 的 `Height="20"` 包 `:177` 的 `Height="4"`）。WinUI 里照抄：外层 `Grid Height="20" Background="Transparent"` 挂 `Pointer*` 事件，内层两条 `Border Height="4"`。**我们现在的传输条是 `Slider`，命中区已由框架保证；但页内若有自绘进度条，这个是标准做法。**
2. **已播/未播 = 同一色相两种提亮 + 两种 alpha**（`.xaml.cs:629-647`）。比「两个不同颜色」更容易在任意封面上都成立。
3. **配色只用一条 `ColorAnimation` 过渡，420 ms `CubicEase EaseOut`**（`.xaml.cs:680-686`）。这个时长在我们现有的 `MotionBehaviors` 里可以直接对上一个已有档位（我们的 `SpringPop`/`FadeIn` 都在 100–250 ms 区间，420 ms 属于「慢」档，适合整页换色这种低频事件）。
4. **字幕/译文开关做成右下角 32×32 圆钮，`Opacity="0.4"` 常驻**（`:319-333`）。不抢歌词，但永远够得着。
5. **等宽字体只给时间码**（`:193`、`:199`）。

### 不可借鉴

1. **「有令牌不用令牌」是这份代码最大的反面教材。** 三个令牌文件定义齐全（`Spacing.xaml` 的 7 档间距、4 档圆角、5 档封面尺寸；`Fonts.xaml` 的 7 档字阶），但播放页引用数为 0，八种字号全部字面值、六个间距全部字面值。**我们现在有 59 处字面值（`baseline-audit.md` D 节），如果照着这个案例的写法继续走，就会变成它。** 这条是警告，不是借鉴。
2. **整页星号比例 + 固定字号 = 封面无限长。** 3864 宽窗口下封面 1169 DIP、曲名只占其 2.1%（F 节表）。我们若采用「星号比例切分」，必须同时给封面加 `MaxWidth/MaxHeight`，或者像 elisa 那样让字号与封面同步缩放。
3. **纯色背景替代模糊，在深色主题上会让对比度全部压在 alpha 上。** Fusion 用了 8 个不透明度字面值（0.35/0.4/0.42/0.45×4/0.6），因为背景是纯色所以能成立；一旦换成模糊封面背景，0.45 的 alpha 立刻失去可读性（elisa 的 `Theme.subtitleOpacity = 0.75` 六处使用、**唯独正在播放页不用**，就是同一个结论的反面证据）。
4. **`EnableDependentAnimation = true` 的 `ColorAnimation`**（`.xaml.cs:685`）会在 UI 线程上每帧改 brush——在我们的应用里已有 `Composition API`，应该走 `Compositor.CreateColorKeyFrameAnimation`，不走 `Storyboard`。
5. **`PlaybackFlatButtonStyle` 完全没有 `VisualStateGroup`**（`Themes/Styles.xaml:101-128` 的模板里没有任何 `VisualState`，`Styles.xaml` 全文件 `VisualState` 命中 0）。也就是说这些按钮**没有 hover、没有 pressed、没有 focus 视觉**。这是 bug 级别的缺失，不能当「扁平化设计」学。
6. **`Viewbox` 缩圆角**：`CornerRadius="20"` 被 `Viewbox` 一起缩放（`:92` + `:91`），实际圆角随窗口从 12.2 DIP 变到 46.8 DIP。XAML 里 `CornerRadius` 不会自动按视觉尺寸归一，这是 WinUI 的坑，不是设计选择。
7. **`−40` 这类拍出来的常数**（`.xaml.cs:215` 的 `halfHeight - 40`，注释自认「For now」）。我们已有 `MpvSpace*` 令牌体系，不该引入第二个魔法数来源。

### 同栈实现会踩的坑（只有 WinUI 3 项目才问得出）

1. **主题令牌的 `StaticResource` 是一次性取值**，`ThemeDictionaries` 切主题时只有 `ThemeResource` 会重算。Fusion 把 `Colors.xaml` 的键写进 `SolidColorBrush` 时用的是 `StaticResource`（`Styles.xaml:98`、`:140`），所以它**无法跟随主题切换**——这解释了为什么它的 `Colors.xaml` 只有一套浅色值（`:15` `#FFF5F5F5` 等），全仓没有 `ThemeDictionaries`。

2. **`Viewbox` 对文本无效**：Fusion 把封面放进 `Viewbox` 但把文字放在 `Viewbox` 外面（`:90-102` vs `:104-155`），所以文字不缩放。想在 WinUI 里让文字跟着封面缩放，只能代码算字号或用 `ScrollViewer` + `ZoomFactor`——后者会糊。

3. **`ListView` 的 `Header`/`Footer` 是给「居中当前项」用的**，这是 WinUI 里实现卡拉OK式居中最省事的做法（不用自己算 scroll offset 的边界）。Fusion 两套都写了（`:285`/`:288` 的 Header/Footer + `.xaml.cs:220-251` 的 `CenterCurrentLyric`），**实际只需要一套**，这是冗余。

4. **`<Run>` 混排两个颜色**（`:117-118`）：曲名主体 + 别名，用 `Run Foreground=` 单独改色。WinUI 的 `TextBlock` 里 `Run` 可以独立设 `Foreground/FontSize/FontWeight`，但**不能独立设 `Opacity`**，所以 Fusion 在这里用 `Foreground` 而不用 alpha——这是唯一被「WinUI 逼着」写对的地方。

## H. 引用索引

| 结论 | 引用 |
|---|---|
| 五列比例 14:34:9:30:13 | `src/YPM.UI/Pages/NowPlayingPage.xaml:70-76` |
| 左列六行比例 13:56:12:4:8:7 | `:79-87` |
| 封面 500×500 / 圆角 20 / Viewbox Uniform | `:91-96` |
| 封面图 `Stretch=UniformToFill` | `:97-99` |
| 曲名 24 SemiBold，别名用 Run 改色 | `:109-119` |
| 歌手 15 / 0.6 | `:120-128` |
| 专辑 13 / 0.45 | `:129-138` |
| 音质 13 / 0.45；ID 13 / 0.45 | `:139-154` |
| 进度命中区 20 / 可视 4 / 圆角 2 | `:165-188` |
| 时间码 MonoFont 11 / 0.45 | `:192-202` |
| 控制键 40×40 r20 icon18/16/14；播放 56×56 r28 icon22；间距 16 | `:209-258` |
| 歌词字号 24 SemiBold，opacity 转换器 1/0.42 | `:15`、`:299-304` |
| 译文 16 SemiBold / 0.45 | `:305-311` |
| 歌词项 `Padding 0,12` | `:298` |
| 无歌词提示 14 / 0.35 | `:268-274` |
| 译文开关 32×32 r16 / 0.4 | `:319-333` |
| 进场 0.4s Exp7 EaseOut + 0.25s 淡入 | `:20-35` |
| 出场 0.3s Exp7 EaseIn + 0.2s 淡出 | `:37-52` |
| 背景初始色 #FF121212 | `:67` |
| 进度条初始色 #FFD7D7D7 / #66FFFFFF | `:62-63` |
| 封面缩到 ≤96×96 取色 | `NowPlayingPage.xaml.cs:528-539` |
| 取色权重：偏爱中亮度高饱和 | `.xaml.cs:559-576` |
| ToMonetTone：灰化28% → ×0.62+18 → 下限72 | `.xaml.cs:595-620` |
| 已播提亮0.42/饱和1.2/a255；未播0.18/0.82/a150 | `.xaml.cs:629-647` |
| `LiftChannel = c + (255−c)×a` | `.xaml.cs:649-652` |
| 换色 420ms CubicEase EaseOut，EnableDependentAnimation | `.xaml.cs:668-693` |
| 歌词首尾 Padding = halfHeight−40 / halfHeight | `.xaml.cs:207-218` |
| 歌词滚动居中公式 | `.xaml.cs:220-251` |
| 播放页无 AdaptiveTrigger（0 命中）；其他页断点 920 | `AlbumPage.xaml:32`、`ArtistPage.xaml:32`、`PlaylistPage.xaml:30` |
| Spacing 令牌 7 档 / 圆角 4 档 / 封面 5 档 / Bar 72 / Nav 220,48 | `Themes/Spacing.xaml:5-35` |
| 字阶 12/14/16/18/22/28/36 + 回退链字族 | `Themes/Fonts.xaml:10-19` |
| 32 个颜色键，单套浅色值，无 ThemeDictionaries | `Themes/Colors.xaml:6-38` |
| `PlaybackFlatButtonStyle` 无 VisualStateGroup | `Themes/Styles.xaml:101-128` |

