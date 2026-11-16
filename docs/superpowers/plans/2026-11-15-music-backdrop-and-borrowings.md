# 音乐页动态背景改大面积彩色氛围 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use subagent-driven-development (recommended) or executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 把音乐页的「模糊封面墙 + 同色压暗层 + 保底染色」三层替换为「由封面强调色派生的三停止点对角渐变」；顺带把本轮调研里已获准的四处代码逻辑改造落地（歌词索引二分、歌词滚动尊重「减少动画」、切主题后重算配色、封面切换 450 ms 交叉淡入），并清掉上一轮遗留的两处 `[DBG-*]` 插桩与临时侧车文件。

**Architecture:** 渐变本身是纯算术：`MusicBackdropGradient`（纯 BCL）把 `AlbumColorExtractor.Palette.Accent` 喂给 Material Color Utilities 的 `CorePalette.Of(accent, TonalSpot)`，取出 `Primary`/`Tertiary`/`Secondary` 三条色相不同、tone 各钉一档的调色板，再按主题把三个 tone 压进 WCAG 允许的区间（深色 22/30/44，浅色 92/74/62）。因为 HCT 的 tone 就是 CIE L\*，每个停止点的相对亮度在生成时即可解析算出，所以「文字能不能过 4.5:1」不再需要在真机上逐像素量墙——把最坏端交给既有的 `LyricPalette.WorstWall` 即可。XAML 侧退化成两个交替的 `Rectangle`（双缓冲交叉淡入），原本的 `Image` 模糊墙、`MusicBackdropScrim` 压暗层、`WashTintWeight` 染色、`CoverBackdrop`/`MeasureWall` 整套按列测墙机制全部删除。

**Tech Stack:** WinUI 3 / Windows App SDK 2.5.1 / .NET 10（`net10.0-windows10.0.26100.0`）、`MaterialColorUtilities 0.3.0`、NUnit 4.6.1（`tests/conf`，`net10.0` 纯 BCL 目标）。Win2D 在本计划结束时失去最后一个使用者并被移除。

**Spec:** 无独立 spec。依据是 `docs/research/12-reference-implementations.md`（参考实现取证）与 `docs/research/11-playing-page-design.md`（历史结论，其中「模糊 + 压暗比 0.42」两条被本计划取代）。

**范围边界（用户已裁定，不得越界）：** 用户 2026-11-15 在「八页美术可借鉴项」里**只勾选了一项**——「动态背景改成大面积彩色氛围而非模糊封面」。其余七项（竖版海报封面 / 加大行距 / 播放条去实色底 / 无图露占位图标 / 引入 0-641-861 三档断点 / 半透明白卡）**全部未选，本计划一律不动**。代码逻辑类改造按同一轮授权可直接落地，无需再问。

## Global Constraints

- **不做没被授权的排版改动。** 除了删除背景三层、加一层渐变，`MusicStage` 的两列、`MusicSleeve` 的方形封面、`MusicReading` 的宽度、字号（24/16/13/17/14）、间距（`Spacing=2`、`Margin="0,20,0,0"`、`MinHeight=160`）一律保持现值。改到这些等于超出授权。
- **只有一处真源。** 渐变的一切（tone 值、停止点偏移、最坏亮度）只在 `MusicBackdropGradient` 里定义；`MpvPlayerPage_Music.cs` 只调用，不重复写数字。文字对比度的地板值继续只在 `LyricPalette` 里定义。
- **新算术必须纯 BCL。** `tests/conf/mpv-conf-test.csproj` 的目标是 `net10.0`（无 Windows 目标），所以 `MusicBackdropGradient.cs` 与 `LyricIndex.cs` 不得出现 `Microsoft.UI.*` / `Windows.*` / `Microsoft.Graphics.*`。WinRT 的刷子与元素只能在 `MpvPlayerPage_Music.cs` / `ArtworkPalette.cs` 里碰。
- **改 XAML 前先跑 `python tools\check-xaml.py`。** XAML 注释里出现 `--` 会触发 `WMC9997`；本计划新增的注释里出现多个连字符时必须拆开或改写。
- **图标字体与字号纪律照旧。** `FontFamily` 只写 `MpvIconFontFamily` 或 `SymbolThemeFontFamily`；`FontSize` 字面量不得等于 12/14/16/20。本计划不新增任何字号。
- **构建判据。** `.\build.ps1 -Configuration Release -Platform x64`（必须全名参数）。**退出码 1 是沙箱噪声**（`dotnet test` 步骤的 `Win32Exception (5): 拒绝访问`，`AGENTS.md` 已记载，不要重试、不要改测试基础设施）。真正的判据是 `0 个错误`、`0 个警告`，且 `src/mpvw-app/bin/x64/Release/net10.0-windows10.0.26100.0/win-x64/mpvw.dll` 存在。
- **部署必须在工作区外。** `$env:MPVW_DEPLOY_DIR='C:\Apps\mpvw'; .\tools\deploy-test.ps1 -Verify -CloseRunning`，判据 `copied 512`、`xbf 42`、`differing: 0`。没走到这一步不算交付。
- **提交前 `grep -rn "\[DBG-" src\ tests\` 必须无输出。** 上一轮的两处插桩（`MpvPlayerPage_Music.cs:518`、`:585`）在本计划里被删，删完要复验。
- **`.md` 一律 UTF-8 无 BOM + 纯 CRLF。** 每写完一个文件跑 `python C:\Users\z2637\AppData\Local\Temp\mpvw-probe\eol.py <path>`；`edit` 类工具会丢 BOM、会翻转换行，改完看 `git diff --check`。
- **只暂存仓库文件。** 临时探针脚本在 `C:\Users\z2637\AppData\Local\Temp\mpvw-probe\`，不进仓库。`stash@{0}: On main: regress-test` **绝不要 drop**。
- **不动 `docs/research/11-playing-page-design.md`。** 它是历史记录，`0.42` 与「CPU 预模糊」两条已经过时，但那是当时的结论，不改；只在 `12` 的文件清单里同步本轮改动。
- **不抄 AGPL/GPL 源码。** 无羁是 AGPL-3.0、wiina 是 GPL-3.0-only，应用是 LGPL-2.1。本计划只借「双缓冲交叉淡入」这类通用做法，以及自己重算一遍的数字；不复制任何源码行。

## Review Focus

1. **渐变真的能让文字过 4.5:1 吗？** 这是本计划存在的全部理由。上一轮的死结是「文字列覆盖的墙区亮度跨度 0.0213–0.1944，任何单一文字色都不可能同时满足 4.5:1」。渐变方案把亮度从「不可控」变成「由 tone 锁定」，所以必须有一组测试直接断言「每一个停止点上的白字（深色）/ 黑字（浅色）对比度都 ≥ 4.5」，而不是断言某个中间函数返回了什么。（→ Task 2）
2. **交叉淡入会不会重演本 build 的两条动画崩溃路径？** `0xc000027b`（Compositor `StartAnimation`）与 `0x80070578`（代码构造 Storyboard）都踩过。但 `MotionBehaviors` 现有 20 个方法全走 `ScalarKeyFrameAnimation` 且已在真机上跑通，所以本计划的交叉淡入必须**复用 `MotionBehaviors` 的私有 `Scalar`/`Batch` 工厂**，不新开动画路径，也不碰 `Storyboard`。（→ Task 1）
3. **切主题时会不会停在旧渐变上？** 这是 `docs/research/12` 第 8 条不确定性里已经确认的 bug：音乐页从未订阅 `ActualThemeChanged`，`ApplyLyricColors()` 只在封面到达与歌词到达时被调用。渐变方案让这个 bug 更明显（深色 tone 22/30/44 与浅色 92/74/62 是两套颜色），所以主题订阅必须与渐变同批落地。（→ Task 5）
4. **删掉 Win2D 会不会把构建搞坏？** Win2D 的 nuspec 要 `Microsoft.WindowsAppSDK.WinUI 1.8.260204000`，靠 restore 提升到本树的 2.3.9 才装配得上；移除它意味着 `mpv-winui.csproj` 里那段长注释与包引用一起消失，且 AOT 发布链路少一个原生 dll。风险不在功能而在构建，所以这一步单独成一个 Task，且**验证不过就退回保留包**。（→ Task 7）
5. **「减少动画」关掉时歌词还弹不弹？** `git grep MotionGate` 在 `MpvPlayerPage_Music.cs` 零命中，说明歌词滚动是唯一绕过 `MotionGate` 的动效路径，这是已确认的无障碍缺陷。修法必须是「降级为瞬时」而不是「缩短时长」——`Infrastructure/Motion/README.md` 明确要求。（→ Task 6）

## 文件结构

**新建**

| 文件 | 职责 |
| --- | --- |
| `src/mpvw-app/Domains/Playback/Audio/MusicBackdropGradient.cs` | 纯 BCL。把强调色变成三个停止点（偏移 + ARGB）与两端亮度。含 tone 常量、主题判定、亮度上下界。 |
| `src/mpvw-app/Domains/Playback/Audio/LyricIndex.cs` | 纯 BCL。在「已排序的时间秒数组」里二分找最后一个 `<= position` 的下标。 |
| `tests/conf/MusicBackdropGradientTests.cs` | 断言每个停止点的文字对比度、插值不出界、灰度封面不出渐变、偏移有序、全不透明。 |
| `tests/conf/LyricIndexTests.cs` | 断言空表、边界前、精确命中、两行之间、最后一行之后、负时间。 |

**修改**

| 文件 | 改什么 |
| --- | --- |
| `src/mpvw-app/Infrastructure/Motion/MotionBehaviors.cs` | 新增 `CrossFade(incoming, outgoing, duration, completed)`；复用私有 `Scalar`/`Batch`/`VisualOf`/`Opacity`。 |
| `src/mpvw-app/Infrastructure/Motion/MotionTokens.cs` | 新增 `BackdropCrossFadeMs = 450` 与 `BackdropCrossFade`。 |
| `src/mpvw-app/Domains/Playback/Audio/ArtworkPalette.cs` | 新增 `GradientBrush(IReadOnlyList<GradientStop>)`；删除只服务旧方案的 `Tinted`。 |
| `src/mpvw-app/Domains/Playback/MpvPlayerPage.xaml` | 三层背景（`MusicBackdrop` / `MusicBackdropScrim`）换两个交替的渐变 `Rectangle`；封面 `Border` 里加第二个 `Image` 供交叉淡入。 |
| `src/mpvw-app/Domains/Playback/MpvPlayerPage_Music.cs` | `ApplyPalette` 改产渐变；删 `ApplyBackdrop`、`ReadingColumnWorst`、`BackdropScrimOpacity`、`WashTintWeight`、`_backdrop`、两处 `[DBG-*]`；`UpdateArtwork` 加交叉淡入；`ApplyLyricColors` 改用渐变的亮度上下界；`UpdateLyricsHighlight` 用 `LyricIndex`；`ScrollLyricsTo`/`LyricScrollTick` 尊重 `MotionGate`；`ReadingPosition` 0.35 → 0.50。 |
| `src/mpvw-app/Domains/Playback/Audio/LyricPalette.cs` | `NeutralCrossover`（`:55`）与 `MinAccentChroma`（`:61`）从 `private const` 改成 `internal const`——新代码要跨类读这两个门槛。只改可见性，不改值与注释。 |
| `src/mpvw-app/Domains/Playback/MpvPlayerPage.xaml.cs` | 构造函数里订阅 `ActualThemeChanged` 与 `MotionGate.Changed`。 |
| `src/mpvw-app/mpv-winui.csproj` | 删 `Microsoft.Graphics.Win2D` 包引用与其长注释块。 |
| `tests/conf/mpv-conf-test.csproj` | 加两行 `<Compile Include=… Link=…>`（`MusicBackdropGradient.cs`、`LyricIndex.cs`）。 |
| `docs/research/12-reference-implementations.md` | 文件清单里 `CoverBackdrop.cs` 那行改成新文件；注明模糊墙与 0.42 压暗已被渐变取代。 |

**删除**

| 文件 | 理由 |
| --- | --- |
| `src/mpvw-app/Domains/Playback/Audio/CoverBackdrop.cs` | 渐变替代模糊墙后，`CreateAsync`/`MeasureWall`/`BackdropResult` 三个公开成员全部失去调用方；它是 Win2D 的唯一使用者。 |

## Task 1: 给 `MotionBehaviors` 加一个能指定时长的交叉淡入

**Files:**
- Modify: `src/mpvw-app/Infrastructure/Motion/MotionBehaviors.cs`
- Modify: `src/mpvw-app/Infrastructure/Motion/MotionTokens.cs`

**Interfaces:**
- Produces: `MotionBehaviors.CrossFade(UIElement incoming, UIElement outgoing, TimeSpan duration, Action? completed = null)`
- Produces: `MotionTokens.BackdropCrossFadeMs`（`const double = 450`）、`MotionTokens.BackdropCrossFade`（`TimeSpan`）

**为什么不用现成的 `FadeIn`：** 它把时长写死成 `MotionTokens.Short`（83 ms），而用户批准的是 450 ms。修改 `FadeIn` 的签名会波及全部现有调用点，所以新增一个只服务背景/封面的方法。

- [ ] **Step 1: 加时长令牌**

在 `MotionTokens` 的 `LongMs`（`:41`）之后，按同样的注释风格加：

```csharp
/// <summary>
/// A background swap: long enough that two different covers read as one
/// thing dissolving into another rather than as a cut, short enough that a
/// track skipping quickly does not stack two fades on top of each other.
/// </summary>
public const double BackdropCrossFadeMs = 450;

public static TimeSpan BackdropCrossFade => TimeSpan.FromMilliseconds(BackdropCrossFadeMs);
```

- [ ] **Step 2: 加 `CrossFade`**

在 `MotionBehaviors` 的 `FadeOut`（`:202-222`）之后插入。它必须复用同一套私有工厂（`VisualOf`、`Scalar`、`Batch`、`Opacity`），不得新开动画路径：

```csharp
/// <summary>
/// One element replacing another in place: the incoming fades 0 to 1 while
/// the outgoing fades to 0, over the same duration, so the combined opacity
/// across the pair stays near 1 and the page underneath never shows through.
///
/// Both elements keep XAML Opacity = 1; only the composition value moves, as
/// everywhere else in this file. The outgoing element is left at opacity 0
/// when this returns; the caller collapses it in <paramref name="completed"/>,
/// which is also where it should drop the stale brush.
/// </summary>
public static void CrossFade(
    UIElement incoming,
    UIElement outgoing,
    TimeSpan duration,
    Action? completed = null)
{
    var inVisual = VisualOf(incoming);
    var outVisual = VisualOf(outgoing);
    var compositor = inVisual.Compositor;

    if (!MotionGate.Resolve())
    {
        inVisual.StopAnimation(Opacity);
        outVisual.StopAnimation(Opacity);
        inVisual.Opacity = 1f;
        outVisual.Opacity = 0f;
        completed?.Invoke();
        return;
    }

    inVisual.StopAnimation(Opacity);
    outVisual.StopAnimation(Opacity);

    Batch(
        compositor,
        () =>
        {
            inVisual.StartAnimation(
                Opacity,
                Scalar(compositor, 0f, 1f, duration, MotionEasing.Linear(compositor), TimeSpan.Zero));
            outVisual.StartAnimation(
                Opacity,
                Scalar(compositor, outVisual.Opacity, 0f, duration, MotionEasing.Linear(compositor), TimeSpan.Zero));
        },
        completed);
}
```

- [ ] **Step 3: 补文档**

`src/mpvw-app/Infrastructure/Motion/README.md` 与 `docs/motion.md` 里若列了时长表，补一行 `BackdropCrossFadeMs = 450`（背景/封面交叉淡入专用）。若表里明确只有 83/167/250 三档，则加一句「另有一个 450 的两层交叉淡入令牌，不参与组件动效」。

- [ ] **Step 4: 构建**

Run: `.\build.ps1 -Configuration Release -Platform x64`
Expected: `0 个错误`、`0 个警告`；退出码可能是 1（沙箱噪声），判据见 Global Constraints。

- [ ] **Step 5: 提交**

```bash
git add src/mpvw-app/Infrastructure/Motion/MotionBehaviors.cs src/mpvw-app/Infrastructure/Motion/MotionTokens.cs
git commit -m "Give the motion toolbox a timed cross-fade for layer swaps"
```

## Task 2: 写 `MusicBackdropGradient`（本计划的核心算术）

**Files:**
- Create: `src/mpvw-app/Domains/Playback/Audio/MusicBackdropGradient.cs`
- Create: `tests/conf/MusicBackdropGradientTests.cs`
- Modify: `tests/conf/mpv-conf-test.csproj`

**Interfaces:**
- Produces: `internal readonly record struct GradientStop(double Offset, uint Argb)`
- Produces: `internal readonly record struct BackdropGradient(IReadOnlyList<GradientStop> Stops, double DarkestLuminance, double BrightestLuminance)`
- Produces: `BackdropGradient.Empty`、`BackdropGradient.IsEmpty`
- Produces: `MusicBackdropGradient.For(uint accentArgb, bool darkTheme) -> BackdropGradient`
- Produces: `MusicBackdropGradient.MiddleOffset`（`0.55`）、`DarkDark`/`DarkMiddle`/`DarkBright`（22/30/44）、`LightBright`/`LightMiddle`/`LightDark`（92/74/62）——常量，供测试引用

**tone 是怎么定的（写进文件头注释，不要只留在计划里）：**

| 主题 | 停止点 tone | 该 tone 上的最坏文字对比度 |
| --- | --- | --- |
| 深色（页底 `#17171A`） | 22 / 30 / **44** | 白字 12.33 / 9.35 / **5.57** |
| 浅色（页底 `#F7F5F2`） | **92** / 74 / 62 | 黑字 **17.14** / 10.34 / 7.08 |

**这张表已经用真实色值验过了**（`CorePalette.Of(accent, TonalSpot)` 跑五个强调色：`#0B92D6` / `#DC1E1E` / `#00A86B` / `#ED7525` / `#4285F4`）：

| 强调色 | 深色三档（白字） | 浅色三档（黑字） |
| --- | --- | --- |
| `#0B92D6` | 12.35 / 9.34 / 5.57 | 17.19 / 10.32 / 7.09 |
| `#DC1E1E` | 12.35 / 9.35 / 5.56 | 17.19 / 10.37 / 7.08 |
| `#00A86B` | 12.40 / 9.35 / 5.57 | 17.07 / 10.30 / 7.06 |
| `#ED7525` | 12.33 / 9.36 / 5.58 | 17.09 / 10.34 / 7.05 |
| `#4285F4` | 12.29 / 9.31 / 5.58 | 17.16 / 10.31 / 7.09 |

**五个色相、两个主题，同一 tone 的对比度只差 0.11。** 这就是 HCT 的用处：tone 是 CIE L\*，换色相不动亮度。所以「字体能不能读」与「封面是什么颜色」彻底解耦，那正是上一轮反复调参却调不出来的东西。

实测得到的六个色值（`#0B92D6` → 深色 `#FF003856` / `#FF4D4162` / `#FF5A6A79`，浅色 `#FFD6EBFF` / `#FFBFAFD6` / `#FF8798A8`）可以直接用来写测试期望值，但**不要硬编码进测试**——那样测的是 Material 库的版本，不是我们的约束。测试只断言对比度，让它对色相无感。

WCAG 门槛换算：白字 4.5:1 要求合成后 `Y <= 0.18333`（tone 49.9），黑字 4.5:1 要求 `Y >= 0.17500`（tone 48.9）。所以深色的**最亮**停止点必须 ≤ 44（白字 5.57，留 1.07 余量），浅色的**最暗**停止点必须 ≥ 62（黑字 7.08）。上一轮把墙压到 0.42 时最亮端是 0.1944，白字只有 4.30——差 0.2 就过不了，这正是本计划要彻底换掉机制的原因。

- [ ] **Step 1: 让两个门槛常量可被跨类读取**

`LyricPalette` 里 `NeutralCrossover`（`:55`）与 `MinAccentChroma`（`:61`）现在是 `private const`。新代码要在 `MusicBackdropGradient`（灰度封面的判定）与 `MpvPlayerPage_Music.ApplyPalette`（亮/暗主题判定）里读它们，所以把这两个的修饰符从 `private` 改成 `internal`——**只改可见性，不改值，也不改注释**。`ActiveFloor` 与 `OtherFloor` 保持 `private`（它们只在本类里用）。

这样做的理由：这两个数字是「什么算灰」「什么算明暗分界」的定义，属于一处真源。复制一份到调用方，将来改了一边就分叉了。

- [ ] **Step 2: 先写测试（此时应全红）**

`tests/conf/MusicBackdropGradientTests.cs`：

```csharp
using mpv_winui.Domains.Playback.Audio;

namespace mpv_winui_test;

/// <summary>
/// The backdrop gradient, by number.
///
/// The page used to show a blurred copy of the cover, and every text colour
/// decision had to be taken after measuring that picture - which is how the
/// page ended up with a wall whose brightest column was 0.1944 and whose
/// darkest was 0.0213, a spread no single text colour clears 4.5:1 across.
/// A generated gradient removes the measurement: HCT tone is CIE L star, so
/// the luminance of every stop is known before a single pixel is drawn. These
/// tests hold that promise, not the implementation.
/// </summary>
[TestFixture]
public class MusicBackdropGradientTests
{
    private const uint Blue = 0xFF0B92D6u;
    private const uint Red = 0xFFDC1E1Eu;
    private const uint Green = 0xFF00A86Bu;
    private const uint Orange = 0xFFED7525u;
    private const uint Grey = 0xFF808080u;

    private static readonly uint[] Accents = [Blue, Red, Green, Orange];

    /// <summary>AA for normal-size text, the floor the lyric column already uses.</summary>
    private const double Floor = 4.5;

    [Test]
    public void EveryDarkStopCarriesWhiteTextAtAaOrBetter(
        [ValueSource(nameof(Accents))] uint accent)
    {
        var gradient = MusicBackdropGradient.For(accent, darkTheme: true);

        Assert.That(gradient.IsEmpty, Is.False);

        foreach (var stop in gradient.Stops)
        {
            Assert.That(
                LyricPalette.Contrast(0xFFFFFFFFu, stop.Argb),
                Is.GreaterThanOrEqualTo(Floor),
                $"stop at {stop.Offset} ({stop.Argb:X8})");
        }
    }

    [Test]
    public void EveryLightStopCarriesBlackTextAtAaOrBetter(
        [ValueSource(nameof(Accents))] uint accent)
    {
        var gradient = MusicBackdropGradient.For(accent, darkTheme: false);

        Assert.That(gradient.IsEmpty, Is.False);

        foreach (var stop in gradient.Stops)
        {
            Assert.That(
                LyricPalette.Contrast(0xFF000000u, stop.Argb),
                Is.GreaterThanOrEqualTo(Floor),
                $"stop at {stop.Offset} ({stop.Argb:X8})");
        }
    }

    [Test]
    public void TheReportedBoundsAreTheActualBoundsOfTheStops(
        [ValueSource(nameof(Accents))] uint accent)
    {
        foreach (var dark in new[] { true, false })
        {
            var gradient = MusicBackdropGradient.For(accent, dark);
            var lum = gradient.Stops.Select(s => LyricPalette.Luminance(s.Argb)).ToArray();

            Assert.That(gradient.DarkestLuminance, Is.EqualTo(lum.Min()).Within(1e-12));
            Assert.That(gradient.BrightestLuminance, Is.EqualTo(lum.Max()).Within(1e-12));
        }
    }

    /// <summary>
    /// The stops are three dots; the page is the whole surface between them.
    /// This samples the segments and asks the same question of every sample.
    ///
    /// Sampling in sRGB is the pessimistic case, and deliberately so. Relative
    /// luminance is a convex function of the sRGB channels, so an sRGB
    /// interpolation can only be lower than its endpoints suggest - the mid
    /// point of pure red and pure blue sits nearer the blue's luminance than a
    /// linear blend would. The brush itself interpolates in scRGB linear, which
    /// keeps luminance exactly between the two stops. So if the hard case
    /// passes, the painted case passes.
    /// </summary>
    [Test]
    public void EveryInterpolatedPixelCarriesThePagesOwnTextAtAaOrBetter(
        [ValueSource(nameof(Accents))] uint accent)
    {
        foreach (var dark in new[] { true, false })
        {
            var gradient = MusicBackdropGradient.For(accent, dark);
            var text = dark ? 0xFFFFFFFFu : 0xFF000000u;

            for (var i = 0; i + 1 < gradient.Stops.Count; i++)
            {
                var a = gradient.Stops[i];
                var b = gradient.Stops[i + 1];

                for (var step = 0; step <= 64; step++)
                {
                    var t = step / 64.0;
                    var contrast = LyricPalette.Contrast(text, Mix(a.Argb, b.Argb, t));

                    Assert.That(
                        contrast,
                        Is.GreaterThanOrEqualTo(Floor),
                        $"dark={dark} segment {i} at t={t:F3}: {contrast:F2}:1");
                }
            }
        }
    }

    [Test]
    public void ACoverWithNoUsableHueProducesNoGradient()
    {
        // Same rule the accent extraction already follows: a grey sleeve has
        // no hue to tint from, and three greys at three tones is just a
        // dirtier version of the page colour.
        Assert.That(MusicBackdropGradient.For(Grey, darkTheme: true).IsEmpty, Is.True);
        Assert.That(MusicBackdropGradient.For(Grey, darkTheme: false).IsEmpty, Is.True);
        Assert.That(MusicBackdropGradient.For(0x00000000u, darkTheme: true).IsEmpty, Is.True);
    }

    [Test]
    public void TheStopsAreOpaqueAndInOrder(
        [ValueSource(nameof(Accents))] uint accent)
    {
        var gradient = MusicBackdropGradient.For(accent, darkTheme: true);

        Assert.That(gradient.Stops.Count, Is.GreaterThanOrEqualTo(2));

        for (var i = 0; i < gradient.Stops.Count; i++)
        {
            Assert.That((gradient.Stops[i].Argb >> 24) & 0xFFu, Is.EqualTo(0xFFu));
            Assert.That(gradient.Stops[i].Offset, Is.InRange(0.0, 1.0));

            if (i > 0)
            {
                Assert.That(
                    gradient.Stops[i].Offset,
                    Is.GreaterThan(gradient.Stops[i - 1].Offset));
            }
        }

        Assert.That(gradient.Stops[0].Offset, Is.EqualTo(0.0));
        Assert.That(gradient.Stops[^1].Offset, Is.EqualTo(1.0));
    }

    [Test]
    public void TheTwoThemesAreNotTheSameGradient()
    {
        // A dark tone set painted on a light page would put a 5:1 wall under
        // black text - the bug the ordering exists to prevent.
        var dark = MusicBackdropGradient.For(Blue, darkTheme: true);
        var light = MusicBackdropGradient.For(Blue, darkTheme: false);

        Assert.That(
            dark.BrightestLuminance,
            Is.LessThan(light.DarkestLuminance),
            "the dark theme must stay entirely below the light theme");
    }

    private static uint Mix(uint first, uint second, double t)
    {
        uint Channel(int shift) =>
            (uint)Math.Round(
                (((first >> shift) & 0xFFu) * (1 - t)) + (((second >> shift) & 0xFFu) * t));

        return 0xFF000000u | (Channel(16) << 16) | (Channel(8) << 8) | Channel(0);
    }
}
```

- [ ] **Step 3: 让测试工程认得新文件**

`tests/conf/mpv-conf-test.csproj` 在 `LyricPalette.cs` 那条（`:77`）之后加：

```xml
<Compile Include="..\..\src\mpvw-app\Domains\Playback\Audio\MusicBackdropGradient.cs" Link="Player\Audio\MusicBackdropGradient.cs" />
```

- [ ] **Step 4: 跑测试确认是红的**

Run: `dotnet test tests\conf\mpv-conf-test.csproj`
Expected: 编译失败 `CS0246`（找不到 `MusicBackdropGradient`）。**这是预期的红**，说明测试先于实现存在。

- [ ] **Step 5: 写实现**

`src/mpvw-app/Domains/Playback/Audio/MusicBackdropGradient.cs`：

```csharp
using System;
using System.Collections.Generic;
using MaterialColorUtilities.ColorAppearance;
using MaterialColorUtilities.Palettes;

namespace mpv_winui.Domains.Playback.Audio;

/// <summary>One colour on the backdrop, and where it sits along the diagonal.</summary>
/// <param name="Offset">0 at the top-left corner, 1 at the bottom-right.</param>
/// <param name="Argb">An opaque colour.</param>
internal readonly record struct GradientStop(double Offset, uint Argb);

/// <summary>
/// The painted backdrop as arithmetic: three colours and the luminance range
/// they span.
/// </summary>
/// <param name="DarkestLuminance">The darkest stop's relative luminance.</param>
/// <param name="BrightestLuminance">The brightest stop's relative luminance.</param>
internal readonly record struct BackdropGradient(
    IReadOnlyList<GradientStop> Stops,
    double DarkestLuminance,
    double BrightestLuminance)
{
    /// <summary>No accent to tint from; the page shows its own flat colour.</summary>
    public static readonly BackdropGradient Empty = new([], 0.0, 0.0);

    public bool IsEmpty => Stops.Count == 0;
}

/// <summary>
/// Turns a cover's accent colour into the large soft colour field the music
/// page sits on.
///
/// The page used to show a blurred copy of the cover under a same-colour scrim
/// at 0.42. That picture was honest but unmeasurable in advance: the wall was
/// 0.0213 in one corner and 0.1944 in the sky, and white text only reaches
/// 4.30:1 on the bright end while black text reaches 1.43:1 on the dark one.
/// No single text colour clears AA across that spread, which is why every
/// previous attempt at the problem moved the numbers around without settling
/// them.
///
/// A generated gradient has no such spread. Material's HCT is built so that
/// tone is CIE L star, which means the luminance of a stop is fixed by the
/// tone it was asked for - the same tone 44 is the same brightness whether the
/// cover was blue or red. So the ceiling is chosen once, here, and the text
/// colour solver downstream only has to look at two numbers.
///
/// The three pans are Material's own Primary / Tertiary / Secondary at one
/// tone each: same brightness, three hues, which is what reads as atmosphere
/// rather than as a photograph. Their chroma is lower than the cover's own
/// (TonalSpot pulls Primary to about 36, Tertiary to about 24, Secondary to
/// about 16) - the field sits behind text, it does not compete with the sleeve.
/// </summary>
internal static class MusicBackdropGradient
{
    /// <summary>
    /// Where the middle stop sits. Not 0.5: a field split dead centre reads as
    /// two halves, while an off-centre one reads as light coming from a corner.
    /// </summary>
    internal const double MiddleOffset = 0.55;

    /// <summary>Tones for a dark page, darkest first.</summary>
    /// <remarks>
    /// The bright end is 44 and not 46: white text needs the composited
    /// luminance at or under 0.1833 for 4.5:1, which is tone 49.9, and 44 is
    /// where the margin is still 1.07 (5.57:1) instead of 0.05. The two darker
    /// stops (22, 30) are 12.33:1 and 9.35:1 and exist for depth, not for
    /// legibility.
    /// </remarks>
    internal const uint DarkDark = 22;
    internal const uint DarkMiddle = 30;
    internal const uint DarkBright = 44;

    /// <summary>Tones for a light page, brightest first.</summary>
    /// <remarks>
    /// Mirrored: black text needs the composited luminance at or over 0.1750,
    /// which is tone 48.9, and the darkest stop here is 62 (7.08:1) rather
    /// than 52 (5.03:1) so the light theme keeps the same kind of margin.
    /// </remarks>
    internal const uint LightBright = 92;
    internal const uint LightMiddle = 74;
    internal const uint LightDark = 62;

    /// <summary>
    /// The gradient for an accent, or <see cref="BackdropGradient.Empty"/> when
    /// the accent has no hue worth spreading.
    /// </summary>
    /// <param name="accentArgb">The scored accent from
    /// <see cref="AlbumColorExtractor"/>, or 0 when there was none.</param>
    /// <param name="darkTheme">Which tonal band the page is currently on.</param>
    internal static BackdropGradient For(uint accentArgb, bool darkTheme)
    {
        if (accentArgb == 0)
        {
            return BackdropGradient.Empty;
        }

        var accent = Hct.FromInt(accentArgb);

        if (accent.Chroma < LyricPalette.MinAccentChroma)
        {
            // Same rule the accent already follows: below this chroma the
            // colour is a grey, and three greys at three tones is just a
            // dirtier version of the page colour.
            return BackdropGradient.Empty;
        }

        var palette = CorePalette.Of(accentArgb, Style.TonalSpot);

        var stops = darkTheme
            ? new[]
            {
                new GradientStop(0.0, Opaque(palette.Primary.Tone(DarkDark))),
                new GradientStop(MiddleOffset, Opaque(palette.Tertiary.Tone(DarkMiddle))),
                new GradientStop(1.0, Opaque(palette.Secondary.Tone(DarkBright))),
            }
            : new[]
            {
                new GradientStop(0.0, Opaque(palette.Primary.Tone(LightBright))),
                new GradientStop(MiddleOffset, Opaque(palette.Tertiary.Tone(LightMiddle))),
                new GradientStop(1.0, Opaque(palette.Secondary.Tone(LightDark))),
            };

        var darkest = double.MaxValue;
        var brightest = double.MinValue;

        foreach (var stop in stops)
        {
            var luminance = LyricPalette.Luminance(stop.Argb);

            darkest = Math.Min(darkest, luminance);
            brightest = Math.Max(brightest, luminance);
        }

        return new BackdropGradient(stops, darkest, brightest);
    }

    private static uint Opaque(uint argb) => argb | 0xFF000000u;
}
```

> `TonalPalette.Tone` 的签名**已实测**为 `UInt32 Tone(UInt32)`，所以 `Tone(DarkDark)` 直接传 `uint` 常量即可，不需要 `(int)` 强转。`CorePalette.Of` 有两个重载——`Of(UInt32)` 与 `Of(UInt32, Style)`——本计划用后者。

- [ ] **Step 6: 跑测试**

Run: `dotnet test tests\conf\mpv-conf-test.csproj`
Expected: 全绿。若 `EveryDarkStopCarriesWhiteTextAtAaOrBetter` 失败，**不要调低 `Floor`**——把失败的 tone 往暗处挪一格（22/30/44 → 20/28/42），并把实测对比度写进 `DarkBright` 的注释。

- [ ] **Step 7: 全量构建**

Run: `.\build.ps1 -Configuration Release -Platform x64`
Expected: `0 个错误`、`0 个警告`。

- [ ] **Step 8: 提交**

```bash
git add src/mpvw-app/Domains/Playback/Audio/MusicBackdropGradient.cs tests/conf/MusicBackdropGradientTests.cs tests/conf/mpv-conf-test.csproj
git commit -m "Derive the music backdrop from tone, not from a measured picture"
```

## Task 3: 歌词当前行改用二分查找

**Files:**
- Create: `src/mpvw-app/Domains/Playback/Audio/LyricIndex.cs`
- Create: `tests/conf/LyricIndexTests.cs`
- Modify: `tests/conf/mpv-conf-test.csproj`
- Modify: `src/mpvw-app/Domains/Playback/MpvPlayerPage_Music.cs`

**Interfaces:**
- Produces: `LyricIndex.FindLastAtOrBefore(ReadOnlySpan<double> seconds, double position) -> int`

**为什么单独成文件：** `LyricLine` 定义在 `LyricsLoader.cs` 里，而那个文件碰 `IRandomAccessStream`，进不了 `net10.0` 测试工程。把「在一串已排序的时间点里找位置」抽成只吃 `double` 的纯函数，就能被单测覆盖，页面侧只多维护一个 `double[]`。

- [ ] **Step 1: 先写测试**

`tests/conf/LyricIndexTests.cs`：

```csharp
using mpv_winui.Domains.Playback.Audio;

namespace mpv_winui_test;

/// <summary>
/// Finding the line that is on air.
///
/// The page called this a linear scan, and with a few hundred lines at four
/// ticks a second that is fine - but the scan is also the thing that decides
/// which line is highlighted, so it has to agree with itself at the edges.
/// These are the edges.
/// </summary>
[TestFixture]
public class LyricIndexTests
{
    private static readonly double[] Lines = [1.0, 4.5, 4.5, 10.0, 61.25];

    [Test]
    public void AnEmptySheetHasNoCurrentLine()
    {
        Assert.That(LyricIndex.FindLastAtOrBefore([], 12.0), Is.EqualTo(-1));
    }

    [Test]
    public void BeforeTheFirstLineNothingIsCurrent()
    {
        Assert.That(LyricIndex.FindLastAtOrBefore(Lines, 0.9), Is.EqualTo(-1));
        Assert.That(LyricIndex.FindLastAtOrBefore(Lines, -3.0), Is.EqualTo(-1));
    }

    [Test]
    public void TheFirstLineBecomesCurrentExactlyOnItsTimestamp()
    {
        Assert.That(LyricIndex.FindLastAtOrBefore(Lines, 1.0), Is.EqualTo(0));
    }

    [Test]
    public void BetweenTwoLinesTheEarlierOneIsCurrent()
    {
        Assert.That(LyricIndex.FindLastAtOrBefore(Lines, 7.25), Is.EqualTo(2));
        Assert.That(LyricIndex.FindLastAtOrBefore(Lines, 4.4999), Is.EqualTo(0));
    }

    [Test]
    public void TwoLinesOnTheSameTimestampResolveToTheLaterOne()
    {
        // Translation pairs share a timestamp; the second row is the one the
        // page scrolls to, so the search has to prefer it.
        Assert.That(LyricIndex.FindLastAtOrBefore(Lines, 4.5), Is.EqualTo(2));
    }

    [Test]
    public void PastTheLastLineTheLastLineStaysCurrent()
    {
        Assert.That(LyricIndex.FindLastAtOrBefore(Lines, 61.25), Is.EqualTo(4));
        Assert.That(LyricIndex.FindLastAtOrBefore(Lines, 9_999.0), Is.EqualTo(4));
    }

    [Test]
    public void ASingleLineSheetBehavesLikeTheGeneralCase()
    {
        double[] one = [3.0];

        Assert.That(LyricIndex.FindLastAtOrBefore(one, 2.99), Is.EqualTo(-1));
        Assert.That(LyricIndex.FindLastAtOrBefore(one, 3.0), Is.EqualTo(0));
        Assert.That(LyricIndex.FindLastAtOrBefore(one, 4.0), Is.EqualTo(0));
    }

    [Test]
    public void ManyLinesStillLandOnTheRightOne()
    {
        var many = Enumerable.Range(0, 1_000).Select(i => i * 0.5).ToArray();

        for (var i = 0; i < many.Length; i++)
        {
            Assert.That(LyricIndex.FindLastAtOrBefore(many, many[i]), Is.EqualTo(i));
            Assert.That(LyricIndex.FindLastAtOrBefore(many, many[i] + 0.25), Is.EqualTo(i));
        }
    }
}
```

- [ ] **Step 2: 登记进测试工程**

`tests/conf/mpv-conf-test.csproj` 在 `MusicBackdropGradient.cs` 那条之后加：

```xml
<Compile Include="..\..\src\mpvw-app\Domains\Playback\Audio\LyricIndex.cs" Link="Player\Audio\LyricIndex.cs" />
```

- [ ] **Step 3: 确认红**

Run: `dotnet test tests\conf\mpv-conf-test.csproj`
Expected: `CS0103` 找不到 `LyricIndex`。

- [ ] **Step 4: 写实现**

`src/mpvw-app/Domains/Playback/Audio/LyricIndex.cs`：

```csharp
using System;

namespace mpv_winui.Domains.Playback.Audio;

/// <summary>
/// Which line of a sheet is on air at a given second.
/// </summary>
internal static class LyricIndex
{
    /// <summary>
    /// The index of the last entry at or before <paramref name="position"/>, or
    /// -1 before the first one.
    /// </summary>
    /// <remarks>
    /// Binary search rather than a scan. The scan was correct but it ran on
    /// every position tick, which is about ten times a second on this page,
    /// and it walked the whole sheet to do it. The sheet is sorted by
    /// construction - the parser emits timestamps in file order and
    /// translations share their parent's timestamp - so the answer is a
    /// boundary, and boundaries are what a search is for.
    ///
    /// Ties matter: a translated pair carries the same timestamp twice, and the
    /// second row is the one the page scrolls to, so this returns the LAST
    /// entry that is still at or before the position.
    /// </remarks>
    internal static int FindLastAtOrBefore(ReadOnlySpan<double> seconds, double position)
    {
        if (seconds.Length == 0)
        {
            return -1;
        }

        var low = 0;
        var high = seconds.Length - 1;
        var found = -1;

        while (low <= high)
        {
            var mid = low + ((high - low) / 2);

            if (seconds[mid] <= position)
            {
                found = mid;
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        return found;
    }
}
```

- [ ] **Step 5: 跑测试**

Run: `dotnet test tests\conf\mpv-conf-test.csproj`
Expected: 全绿。

- [ ] **Step 6: 接到页面上**

`MpvPlayerPage_Music.cs` 里：

1. 字段区（`_currentLyricIndex` 附近，`:62` 后）加：

```csharp
/// <summary>
/// The sheet's timestamps in seconds, sorted, so the current line can be
/// found by search instead of by walking the list on every tick.
/// Kept beside <see cref="_lyrics"/> because the rows carry TimeSpan and a
/// list, which is the wrong shape for a search.
/// </summary>
private double[] _lyricSeconds = [];
```

2. `ApplyLyrics`（`:596`）里，在 `_currentLyricIndex = -1;` 之后建表：

```csharp
_lyricSeconds = new double[lines.Count];

for (var i = 0; i < lines.Count; i++)
{
    _lyricSeconds[i] = lines[i].Time.TotalSeconds;
}
```

3. `UpdateLyricsHighlight`（`:797`）里，把 `:813-823` 的循环整段替换：

```csharp
var index = LyricIndex.FindLastAtOrBefore(_lyricSeconds, position);
```

其余分支（`if (index == _currentLyricIndex) return;`、只改前后两行、算 `interval`、`ScrollLyricsTo`）保持不变。

- [ ] **Step 7: 构建并手工确认歌词还跟着走**

Run: `.\build.ps1 -Configuration Release -Platform x64`
Expected: `0 个错误`、`0 个警告`。

部署后播一首带时间轴歌词的歌（`C:\Users\z2637\Music\DAOKO+-+打上花火+(FLAC+24bit／48kHz)` 里的三首），确认当前行仍然一行一行往下走、跳进度条后立刻落在正确的一行。

- [ ] **Step 8: 提交**

```bash
git add src/mpvw-app/Domains/Playback/Audio/LyricIndex.cs tests/conf/LyricIndexTests.cs tests/conf/mpv-conf-test.csproj src/mpvw-app/Domains/Playback/MpvPlayerPage_Music.cs
git commit -m "Find the current lyric line by search rather than by scan"
```

## Task 4: XAML 换背景层，并给封面加第二张图

**Files:**
- Modify: `src/mpvw-app/Domains/Playback/MpvPlayerPage.xaml`

**Interfaces:**
- Produces: `MusicBackdropWash` / `MusicBackdropWashAlt`（`Rectangle`）——交替承载渐变
- Produces: `MusicArtwork` / `MusicArtworkAlt`（`Image`）——交替承载封面
- Removes: `MusicBackdrop`（`Image`）、`MusicBackdropScrim`（`Rectangle`）

**为什么两个矩形：** 交叉淡入要求「旧的那层还在，新的那层淡上来」。一个矩形从 0 淡到 1 时，中间会露出底下那层平铺的页色，看起来像闪一下。两个交替的矩形是唯一不需要 Composition 层的做法——`Rectangle.Fill` 直接换刷子，两层的透明度互补。

- [ ] **Step 1: 先跑 XAML 检查器**

Run: `python tools\check-xaml.py`
Expected: `OK: 42 XAML files`。**改之前先跑一次**，这样改完如果数字变了就是自己引入的。

- [ ] **Step 2: 换掉背景三层**

把 `MpvPlayerPage.xaml:3173-3185`（`MusicPageWash`、`MusicBackdrop`、`MusicBackdropScrim` 三个元素）整段替换成：

```xml
                <Rectangle
                    x:Name="MusicPageWash"
                    Fill="{ThemeResource MpvMusicPageBrush}" />

                <!-- The colour field, as two layers rather than one.

                     A generated gradient replaced the blurred copy of the
                     cover that used to sit here. The reason is arithmetic: a
                     picture's brightness is only known after measuring it, and
                     the measured spread across the lyric column was 0.0213 to
                     0.1944 - white text reaches 4.30:1 on the bright end,
                     black reaches 1.43:1 on the dark one, and no single colour
                     clears AA across that. A gradient's brightness is chosen,
                     not measured: HCT tone is CIE L star, so tone 44 is tone 44
                     for any hue. The tones live in MusicBackdropGradient.

                     Two elements because a swap has to cross fade: collapsing
                     one and fading the other up from zero lets the flat page
                     colour show through in the middle, which reads as a flash
                     rather than as a dissolve. Alternate them instead and the
                     two opacities sum to roughly one throughout. -->

                <Rectangle
                    x:Name="MusicBackdropWash"
                    Visibility="Collapsed" />

                <Rectangle
                    x:Name="MusicBackdropWashAlt"
                    Visibility="Collapsed" />
```

- [ ] **Step 3: 给封面加第二张图**

把 `MpvPlayerPage.xaml:3229-3234` 那个只放 `MusicArtwork` 的 `Border` 换成：

```xml
                        <Border CornerRadius="8">
                            <Grid>
                                <Image
                                    x:Name="MusicArtwork"
                                    Stretch="UniformToFill"
                                    Visibility="Collapsed" />
                                <Image
                                    x:Name="MusicArtworkAlt"
                                    Stretch="UniformToFill"
                                    Visibility="Collapsed" />
                            </Grid>
                        </Border>
```

- [ ] **Step 4: 检查器与构建**

Run: `python tools\check-xaml.py`
Expected: `OK: 42 XAML files`（文件数不变，改的是内容）。

Run: `.\build.ps1 -Configuration Release -Platform x64`
Expected: **编译失败**，报 `MusicBackdrop` / `MusicBackdropScrim` 在代码里找不到——这是预期的，Task 5 会清理。若报的是 XAML 解析错误（`WMC*`），说明注释里有非法字符，先修注释。

- [ ] **Step 5: 提交**

```bash
git add src/mpvw-app/Domains/Playback/MpvPlayerPage.xaml
git commit -m "Give the music page two background layers and two artwork layers"
```

## Task 5: 改写 `MpvPlayerPage_Music.cs` 的背景与配色路径

**Files:**
- Modify: `src/mpvw-app/Domains/Playback/MpvPlayerPage_Music.cs`
- Modify: `src/mpvw-app/Domains/Playback/Audio/ArtworkPalette.cs`
- Modify: `src/mpvw-app/Domains/Playback/MpvPlayerPage.xaml.cs`

**Interfaces:**
- Produces: `ArtworkPalette.GradientBrush(IReadOnlyList<GradientStop> stops) -> LinearGradientBrush`
- Consumes: `MusicBackdropGradient.For`、`BackdropGradient`、`MotionBehaviors.CrossFade`、`MotionTokens.BackdropCrossFade`
- Removes: `ApplyBackdrop`、`ReadingColumnWorst`、`BackdropScrimOpacity`、`WashTintWeight`、`_backdrop`、`[DBG-wall]`、`[DBG-region]`、`ArtworkPalette.Tinted`

**这是本计划最大的一步，也是最容易漏引用的一步。** 删之前先把所有引用点列出来（`Select-String` 的实测清单见 `docs/research/12`），删完用同一个 grep 复验为零。

- [ ] **Step 1: `ArtworkPalette` 换刷子工厂**

删掉 `Tinted`（唯一调用点是旧 `ApplyPalette` 的染色）。新增：

```csharp
/// <summary>
/// A brush for a generated backdrop: opaque stops along the diagonal, from the
/// top-left corner to the bottom-right.
/// </summary>
/// <remarks>
/// RelativeToBoundingBox so the same brush works at every window size without
/// being rebuilt on resize. The default ColorInterpolationMode is scRGB linear,
/// which keeps luminance exactly linear between stops - the property the
/// gradient's contrast ceiling relies on.
/// </remarks>
internal static LinearGradientBrush GradientBrush(IReadOnlyList<GradientStop> stops)
{
    var brush = new LinearGradientBrush
    {
        MappingMode = BrushMappingMode.RelativeToBoundingBox,
        StartPoint = new Point(0, 0),
        EndPoint = new Point(1, 1),
    };

    foreach (var stop in stops)
    {
        brush.GradientStops.Add(new Microsoft.UI.Xaml.Media.GradientStop
        {
            Offset = stop.Offset,
            Color = Color.FromArgb(
                (byte)((stop.Argb >> 24) & 0xFF),
                (byte)((stop.Argb >> 16) & 0xFF),
                (byte)((stop.Argb >> 8) & 0xFF),
                (byte)(stop.Argb & 0xFF)),
        });
    }

    return brush;
}
```

**`GradientStop` 有两个同名类型**——`mpv_winui.Domains.Playback.Audio.GradientStop`（本计划新增的纯 BCL record struct）与 `Microsoft.UI.Xaml.Media.GradientStop`（XAML 那个）。`ArtworkPalette.cs` 就在本命名空间里，所以裸写 `new GradientStop` 会命中前者并编译失败。**必须写全名**，如上。

- [ ] **Step 2: 字段与常量**

`MpvPlayerPage_Music.cs`：

- 删 `private const double BackdropScrimOpacity = 0.42;`（`:265`）与其上 `:255-264` 的三档实测注释。**那段注释里的三个数字是有价值的取证**——把结论压缩成两行留在 `ApplyPalette` 上（见 Step 3）。
- 删 `private BackdropResult? _backdrop;`（`:272`）。
- 删 `private const double WashTintWeight = 0.30;`（`:281`）。
- 新增：

```csharp
/// <summary>The gradient currently painted, or Empty when the cover had no hue.</summary>
private BackdropGradient _gradient = BackdropGradient.Empty;

/// <summary>
/// Which of the two background rectangles is on top. False means
/// MusicBackdropWash, true means MusicBackdropWashAlt.
/// </summary>
private bool _washOnAlt;

/// <summary>Which of the two artwork images is on top.</summary>
private bool _artworkOnAlt;
```

- [ ] **Step 3: `ApplyPalette` 改产渐变**

把 `:231-253` 整段替换成：

```csharp
/// <summary>
/// Paints the colour field from the current palette.
///
/// The page used to tint a flat wash from the accent and then lay a blurred
/// copy of the cover over it under a same-colour scrim at 0.42. That is gone:
/// a blurred picture has a brightness that can only be measured after it
/// exists, and the measured spread across the lyric column (0.0213 darkest,
/// 0.1944 brightest) admits no single text colour at 4.5:1. The gradient's
/// stops have a tone each, so the same two numbers are known before the first
/// frame - see MusicBackdropGradient.
/// </summary>
private void ApplyPalette()
{
    var pageColor = ThemeColor("MpvMusicPageBrush");

    _gradient = MusicBackdropGradient.For(
        _palette.Accent,
        LyricPalette.Luminance(PackColor(pageColor)) < LyricPalette.NeutralCrossover);

    ApplyBackdropGradient(_gradient, animate: true);
}
```

- [ ] **Step 4: 新增 `ApplyBackdropGradient`，删 `ApplyBackdrop`**

删 `ApplyBackdrop`（`:386-422`）整段。新增：

```csharp
/// <summary>
/// Puts a gradient on the background, cross-fading from whatever was there.
///
/// The two rectangles alternate rather than one being reused: with a single
/// element there is a moment where the new brush has been assigned and the
/// element is still at opacity zero, so the flat page colour shows through and
/// the swap reads as a flash. With two, the incoming layer fades up while the
/// outgoing one fades down and the sum stays near one.
/// </summary>
private void ApplyBackdropGradient(BackdropGradient gradient, bool animate)
{
    var incoming = _washOnAlt ? MusicBackdropWashAlt : MusicBackdropWash;
    var outgoing = _washOnAlt ? MusicBackdropWash : MusicBackdropWashAlt;

    if (gradient.IsEmpty)
    {
        // No hue to tint from: the page keeps its flat colour.
        MusicBackdropWash.Visibility = Visibility.Collapsed;
        MusicBackdropWashAlt.Visibility = Visibility.Collapsed;

        _gradient = gradient;

        return;
    }

    incoming.Fill = ArtworkPalette.GradientBrush(gradient.Stops);
    incoming.Visibility = Visibility.Visible;

    _washOnAlt = !_washOnAlt;
    _gradient = gradient;

    if (!animate)
    {
        // Theme changes and the first paint: no dissolve, just the new field.
        MotionBehaviors.Reset(incoming);
        outgoing.Visibility = Visibility.Collapsed;

        return;
    }

    MotionBehaviors.CrossFade(
        incoming,
        outgoing,
        MotionTokens.BackdropCrossFade,
        () => outgoing.Visibility = Visibility.Collapsed);
}
```

> `MotionBehaviors.Reset(UIElement)` 会把 composition 的透明度/位移/缩放清回 1/0/0。以实读的实现为准；若它同时改 `Visibility`，就用 `incoming.Opacity = 1` 代替。

- [ ] **Step 5: `UpdateArtwork` 加封面交叉淡入**

改写 `:357-367` 那段（`BitmapImage.SetSourceAsync` 之后的赋值）：

```csharp
var bitmap = new BitmapImage();

await bitmap.SetSourceAsync(stream);

var incoming = _artworkOnAlt ? MusicArtworkAlt : MusicArtwork;
var outgoing = _artworkOnAlt ? MusicArtwork : MusicArtworkAlt;

incoming.Source = bitmap;
incoming.Visibility = Visibility.Visible;

_artworkOnAlt = !_artworkOnAlt;

MusicArtworkFallbackIcon.Visibility = Visibility.Collapsed;

MotionBehaviors.CrossFade(
    incoming,
    outgoing,
    MotionTokens.BackdropCrossFade,
    () => outgoing.Source = null);
```

**并且**把「无封面」分支（`:316-318`）改成两张图一起收：

```csharp
MusicArtwork.Visibility = Visibility.Collapsed;
MusicArtworkAlt.Visibility = Visibility.Collapsed;
MusicArtwork.Source = null;
MusicArtworkAlt.Source = null;
MusicArtworkFallbackIcon.Visibility = Visibility.Visible;
```

- [ ] **Step 6: `ApplyLyricColors` 改用渐变的亮度上下界，删两处插桩**

把 `:503-518` 那几行替换成：

```csharp
var pageColor = ThemeColor("MpvMusicPageBrush");

// Bounded, not measured. The gradient's darkest and brightest stops are the
// whole story for a surface painted from three opaque colours; WorstWall
// picks the end that is harder for the text colour it is about to choose.
var wall = _gradient.IsEmpty
    ? LyricPalette.Luminance(PackColor(pageColor))
    : LyricPalette.WorstWall(_gradient.DarkestLuminance, _gradient.BrightestLuminance);
```

`:520` 之后的 `primary` / `quiet` / `current` 三段赋值**保持不变**。

删 `:518` 的 `[DBG-wall]` 与 `:585` 的 `[DBG-region]` 两行。

- [ ] **Step 7: 删 `ReadingColumnWorst`**

`:559-588` 整段删除。它的存在理由是「墙不是一种颜色，单靠均值必局部失败」——渐变让墙的亮度成为已知区间，这个理由随之消失。

- [ ] **Step 8: 加 `PackColor`**

`ThemeColor`（`:289-298`）后面加：

```csharp
/// <summary>ARGB for a colour that came out of a theme brush.</summary>
private static uint PackColor(Windows.UI.Color color) =>
    (uint)((color.A << 24) | (color.R << 16) | (color.G << 8) | color.B);
```

- [ ] **Step 9: 订阅主题变化**

`MpvPlayerPage.xaml.cs` 构造函数里，`MusicHost.SizeChanged += MusicHost_SizeChanged;`（`:93`）之后加：

```csharp
// The music page paints from the cover and from the page colour at the same
// time, and RequestedTheme under Auto does not resolve to a value until a
// frame or two after the element exists - so the first pass can run against
// the wrong theme. Asking again when the resolved theme changes is the only
// reliable hook; the shell already does the same thing for its own surfaces.
ActualThemeChanged += MpvPlayerPage_ActualThemeChanged;
```

在 `MpvPlayerPage_Music.cs` 里加处理器：

```csharp
/// <summary>
/// Repaints both the field and the words when the resolved theme changes.
///
/// Two things go stale otherwise: the tonal band the gradient is drawn from
/// (dark pages use tones 22/30/44, light pages 92/74/62) and every text
/// colour, which was solved against the old band.
/// </summary>
private void MpvPlayerPage_ActualThemeChanged(FrameworkElement sender, object args)
{
    if (_tornDown)
    {
        return;
    }

    ApplyPalette();

    ApplyLyricColors();
}
```

**注意：`ApplyPalette` 会走交叉淡入。** 主题切换时淡入是合理的（新主题整体渐入）；如果实测发现碍眼，再改成先 `ApplyBackdropGradient(_gradient, animate: false)` 后 `ApplyLyricColors()`。

- [ ] **Step 10: 复验引用面为零**

```powershell
Select-String -Path 'src\mpvw-app\Domains\Playback\*.cs' -Pattern 'MusicBackdropScrim|BackdropScrimOpacity|WashTintWeight|ReadingColumnWorst|CoverBackdrop|BackdropResult|ArtworkPalette\.Tinted|\[DBG-'
```

Expected: **无输出**。

- [ ] **Step 11: 构建**

Run: `.\build.ps1 -Configuration Release -Platform x64`
Expected: `0 个错误`、`0 个警告`。

- [ ] **Step 12: 部署并看一眼**

```powershell
$env:MPVW_DEPLOY_DIR='C:\Apps\mpvw'; .\tools\deploy-test.ps1 -Verify -CloseRunning
```

打开一首有封面的歌，确认：背景是一整片柔和的彩色渐变、没有模糊照片的轮廓、歌词仍然可读；切到浅色主题后背景变成浅色调而不是深色。

- [ ] **Step 13: 提交**

```bash
git add src/mpvw-app/Domains/Playback/MpvPlayerPage_Music.cs src/mpvw-app/Domains/Playback/Audio/ArtworkPalette.cs src/mpvw-app/Domains/Playback/MpvPlayerPage.xaml.cs
git commit -m "Paint the music backdrop from the palette instead of from a blurred cover"
```

## Task 6: 歌词滚动尊重「减少动画」，命中点 35% → 50%

**Files:**
- Modify: `src/mpvw-app/Domains/Playback/MpvPlayerPage_Music.cs`

**Interfaces:**
- Consumes: `MotionGate.IsEnabled`、`MotionGate.Changed`、`LyricSpring.Snap(double)`

**两件事，两个授权：**

- 尊重「减少动画」是用户在观感授权里勾选的（`歌词滚动尊重系统「减少动画」开关`）。`Infrastructure/Motion/README.md` 要求降级为**瞬时**而不是缩短时长。
- 命中点 35% → 50% 也是同一轮勾选的（`歌词命中点从 35% 改到约 50%（对齐无羁/amll 的另一读法）`）。注意两个参考实现其实不一致：amll 的 `alignPosition` 默认 **0.35**（它的 JSDoc 写 0.5 是错的）；无羁是在容器中点 **+40 DIP**（另有容器路径 +80）。用户选的是「约 50%」，按用户决定落地，并把这条分歧写进注释。

- [ ] **Step 1: 改命中点**

`：859` 附近：

```csharp
/// <summary>
/// Where the line that is on air sits in the viewport.
///
/// Half, per the user's decision. The two reference implementations disagree
/// here: AMLL's alignPosition defaults to 0.35 (its JSDoc says 0.5, which is
/// wrong), and the other player centres the row and then adds 40 DIP. Half is
/// the reading position a person expects from a lyrics view, and it also means
/// the same number of lines sit above and below whatever is being sung.
/// </summary>
private const double ReadingPosition = 0.50;
```

- [ ] **Step 2: 让滚动尊重 `MotionGate`**

`ScrollLyricsTo`（`:871`）开头加：

```csharp
if (!MotionGate.IsEnabled)
{
    // Reduced motion: no glide at all. Shortening the spring would still be
    // motion; the guidance in Infrastructure/Motion is to arrive, not to
    // arrive faster.
    ScrollLyricsInstantly(index);

    return;
}
```

```csharp
/// <summary>
/// Puts the current line under the reading position without animating.
///
/// Deliberately a sibling of ScrollLyricsTo rather than a flag inside it: the
/// two share nothing but the target arithmetic, and threading a "no motion"
/// boolean through the spring path would leave every branch of it carrying a
/// dead option.
/// </summary>
private void ScrollLyricsInstantly(int index)
{
    if (index < 0 || index >= _lyrics.Count)
    {
        return;
    }

    if (MusicLyricsView.ContainerFromIndex(index) is not ListViewItem container)
    {
        // Not realised yet: the same fallback the animated path takes.
        MusicLyricsView.ScrollIntoView(_lyrics[index]);

        _lyricScroll.Snap(0);

        return;
    }

    var scroller = FindScrollViewer(MusicLyricsView);

    if (scroller?.Content is not UIElement content)
    {
        return;
    }

    var rowTop = container
        .TransformToVisual(content)
        .TransformPoint(new Windows.Foundation.Point(0, 0)).Y;

    var target = rowTop - (scroller.ViewportHeight * ReadingPosition);

    target = Math.Clamp(target, 0, Math.Max(0, scroller.ScrollableHeight));

    _lyricScroll.Snap(target);

    scroller.ChangeView(null, target, null, disableAnimation: true);
}
```

上面每一条都照抄 `ScrollLyricsTo`（`:873-906`）：越界守卫、未实例化容器的 `ScrollIntoView` 回退、以 `scroller.Content` 而非列表本身做坐标基准、`ScrollableHeight` 钳制。**只有落位方式不同**：`Snap` + `disableAnimation: true`，一步到位。不要另造坐标换算。

- [ ] **Step 3: 动画中途被关掉也要落地**

`LyricScrollTick`（`:955`）开头加：

```csharp
if (!MotionGate.IsEnabled)
{
    _lyricScrollTimer?.Stop();

    ScrollLyricsInstantly(_currentLyricIndex);

    return;
}
```

并在订阅处（与 Task 5 Step 9 同一处）加：

```csharp
MotionGate.Changed += MpvPlayerPage_MotionGateChanged;
```

与处理器：

```csharp
private void MpvPlayerPage_MotionGateChanged()
{
    if (_tornDown || MotionGate.IsEnabled)
    {
        return;
    }

    _lyricScrollTimer?.Stop();

    ScrollLyricsInstantly(_currentLyricIndex);
}
```

- [ ] **Step 4: 构建**

Run: `.\build.ps1 -Configuration Release -Platform x64`
Expected: `0 个错误`、`0 个警告`。

- [ ] **Step 5: 真机验证两条路径**

1. 系统设置里关掉「动画效果」（设置 → 辅助功能 → 视觉效果 → 动画效果），或在应用内把 `MotionGate.AppEnabled` 置 false（若有 A/B 开关）。播歌、跳进度：当前行应当**瞬间**跳到新位置，没有滑行。
2. 恢复动画效果，重播：应当看到弹簧滑行，且当前行停在大约视口中线。

- [ ] **Step 6: 提交**

```bash
git add src/mpvw-app/Domains/Playback/MpvPlayerPage_Music.cs
git commit -m "Stop the lyric glide when reduced motion is on, and read at half height"
```

## Task 7: 删掉 `CoverBackdrop` 与 Win2D

**Files:**
- Delete: `src/mpvw-app/Domains/Playback/Audio/CoverBackdrop.cs`
- Modify: `src/mpvw-app/mpv-winui.csproj`

**Interfaces:**
- Removes: `CoverBackdrop`、`BackdropResult`、`MeasureWall`、`CreateAsync`
- Removes: 包引用 `Microsoft.Graphics.Win2D 1.4.0`

**为什么可以删：** Win2D 在本仓库只有 `CoverBackdrop.cs` 一个使用者（`Microsoft.Graphics.*` 的另一处是 `MpvPlayerPage_Display.cs` 的 `Microsoft.Graphics.Display`，那属于 Windows App SDK，不属 Win2D）。模糊墙一删，这个原生包就没有理由留在依赖树里。

**风险与退路：** Win2D 的 nuspec 要 `Microsoft.WindowsAppSDK.WinUI 1.8.260204000`，靠 restore 提升到本树的 2.3.9；移除它理论上只会让恢复更简单。但如果 `PublishAot` 或自包含发布因为别的原生依赖出问题，**先确认是不是本步引起的**：单独 revert 本 Task 的提交，重新构建；不影响 Task 1–6。

- [ ] **Step 1: 确认没有别的使用者**

```powershell
Select-String -Path 'src\mpvw-app\**\*.cs','src\mpvw-app\**\*.xaml' -Pattern 'Microsoft\.Graphics\.Canvas|CanvasDevice|CanvasBitmap|GaussianBlurEffect|CanvasRenderTarget'
```

Expected: 只命中 `Audio\CoverBackdrop.cs`。（`Microsoft.Graphics.Display` 不匹配这些模式。）

- [ ] **Step 2: 删文件**

```bash
git rm src/mpvw-app/Domains/Playback/Audio/CoverBackdrop.cs
```

- [ ] **Step 3: 删包引用与注释块**

`src/mpvw-app/mpv-winui.csproj`：删掉 `:173-199` 那段 `<!-- Win2D, for the blurred cover ... -->` 注释与 `:200` 的 `<PackageReference Include="Microsoft.Graphics.Win2D" Version="1.4.0" />`。

- [ ] **Step 4: 构建并发布 AOT**

Run: `.\build.ps1 -Configuration Release -Platform x64`
Expected: `0 个错误`、`0 个警告`。

Run（确认 AOT 链路没被拆）：
```powershell
dotnet publish src\mpvw-app\mpv-winui.csproj -c Release -p:Platform=x64 -r win-x64 --self-contained
```
Expected: 退出码 0，产出 `mpvw.exe`。

- [ ] **Step 5: 部署并跑一遍**

```powershell
$env:MPVW_DEPLOY_DIR='C:\Apps\mpvw'; .\tools\deploy-test.ps1 -Verify -CloseRunning
```
Expected: `copied` 数可能因少一个原生 dll 而略降（记录实际值），`differing: 0`。

启动应用、播一首歌、进音乐页、切主题各一次，确认没有 `0xc000027b`。

- [ ] **Step 6: 提交**

```bash
git add -A src/mpvw-app/mpv-winui.csproj
git commit -m "Drop Win2D; nothing blurs a bitmap any more"
```

## Task 8: 收尾——文档、遗留文件与最终验证

**Files:**
- Modify: `docs/research/12-reference-implementations.md`
- Delete（仓库外）: `C:\Users\z2637\Music\DAOKO+-+打上花火+(FLAC+24bit／48kHz)\03. Cinderella step.lrc`

- [ ] **Step 1: 同步 12 号文档的文件清单**

`docs/research/12-reference-implementations.md:560-567` 那个代码块里：

```
    CoverBackdrop.cs             # Win2D 模糊 + 按列测墙（保持）
```

改成：

```
    MusicBackdropGradient.cs     # 生成式渐变（纯 BCL，tone 锁定亮度）
```

并在同段附近加一条更新说明（保持文档自洽，不重写历史）：

```markdown
> 2026-11-16 更新：模糊封面墙与 0.42 压暗已被生成式渐变取代（`MusicBackdropGradient.cs`），
> `CoverBackdrop.cs` 与 Win2D 依赖同时移除。理由是算术的而不是审美的：实测墙区亮度跨度
> 0.0213–0.1944，白字在亮端只有 4.30:1、黑字在暗端只有 1.43:1，任何单一文字色都过不了 AA；
> 渐变的每个停止点亮度由 HCT tone 直接决定，最亮端钉在 tone 44（白字 5.57:1）。
```

- [ ] **Step 2: 删临时侧车歌词**

```powershell
Remove-Item 'C:\Users\z2637\Music\DAOKO+-+打上花火+(FLAC+24bit／48kHz)\03. Cinderella step.lrc'
Test-Path 'C:\Users\z2637\Music\DAOKO+-+打上花火+(FLAC+24bit／48kHz)\03. Cinderella step.lrc'
```
Expected: `False`。**这是上一轮为了验证歌词渲染临时写的测试文件，不是用户的资产。**

- [ ] **Step 3: 插桩复验**

```powershell
Select-String -Path 'src\**\*.cs','tests\**\*.cs' -Pattern '\[DBG-'
```
Expected: 无输出。

- [ ] **Step 4: 换行与 BOM 复验**

```powershell
python C:\Users\z2637\AppData\Local\Temp\mpvw-probe\eol.py docs\research\12-reference-implementations.md
git diff --check
```
Expected: `clean ... lines=…`；`git diff --check` 无输出。

- [ ] **Step 5: 全量构建 + 测试**

Run: `.\build.ps1 -Configuration Release -Platform x64`
Expected: `0 个错误`、`0 个警告`；`MusicBackdropGradientTests` 与 `LyricIndexTests` 全绿（`dotnet test` 那一步的退出码 1 仍是沙箱噪声，看输出不看码）。

- [ ] **Step 6: 部署并做最终目视清单**

```powershell
$env:MPVW_DEPLOY_DIR='C:\Apps\mpvw'; .\tools\deploy-test.ps1 -Verify -CloseRunning
```
Expected: `differing: 0`。

真机逐条确认（每一条都截图存档）：

1. 深色主题、有封面：背景是一整片彩色渐变，无模糊照片轮廓。
2. 浅色主题、同一首歌：背景是浅色调渐变，文字变深色，仍可读。
3. 无封面（或黑白封面）：背景退回纯页色，不出现灰渐变。
4. 切歌：背景与封面各自 450 ms 交叉淡入，中间不闪白/闪黑。
5. 切主题（运行中）：背景与文字颜色一起变，不需要切页。
6. 关「动画效果」：歌词不滑行，切歌不淡入。

- [ ] **Step 7: 提交并结束**

```bash
git add docs/research/12-reference-implementations.md
git commit -m "Record that the blurred wall became a gradient"
```

---

## 附：被本计划取代的历史结论

| 位置 | 原结论 | 现状 |
| --- | --- | --- |
| `docs/research/11-playing-page-design.md:247` | 模糊封面 + 压暗比 0.42（而不是官方的 0.373） | 被生成式渐变取代。0.42 那条取舍本身是对的（0.373 时非当前行掉到 4.3:1，0.50 时两张专辑看起来一样），但无论 0.373/0.42/0.50，最亮端都过不了 4.5:1——换机制而不是换数字。 |
| `docs/research/11-playing-page-design.md:288` | 「CPU 预模糊（32×32 放大）起步」 | 不再需要模糊。 |
| `docs/research/12-reference-implementations.md:564` | `CoverBackdrop.cs   # Win2D 模糊 + 按列测墙（保持）` | 文件已删，改为 `MusicBackdropGradient.cs`。 |
| `docs/research/11-playing-page-design.md:227` | 现状态「纯色 + 单色叠加 / 无模糊」 | 那是更早的基线，仍然准确（描述的是 11 号文档写作时的状态）。 |

## 附二：本计划**没有**做的事（用户未选，留待下一轮）

| 候选项 | 为什么没做 |
| --- | --- |
| 竖版海报比例封面 | 用户在八项里未勾选。无羁的歌词页封面是 348×714（比例 0.487），我们的是 1:1 方形。 |
| 加大歌词行距 | 未勾选。无羁当前页行间距实测 79/81 px（约 45 DIP），比我们大得多。 |
| 播放条去实色底 | 未勾选。无羁的歌词页底部控制键直接压在背景上，没有实色栏。 |
| 无图露占位图标 | 未勾选（我们其实已经有了：`MusicArtworkFallbackIcon`）。 |
| 引入 0-641-861 三档断点 | 未勾选。我们现在完全是比例算的，`MinWindowWidth` 零命中。 |
| 半透明白卡 | 未勾选。 |
