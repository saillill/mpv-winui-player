# 20261115-0939-cc1f-借鉴无羁与-wiina-的播放器界面重构: 借鉴无羁与 wiina 的播放器界面重构

- **Tags**: 界面重构, 参考实现, 调研
- **Status**: doing · 2026-11-16 00:45:37 · @a · f7b436ff-f7a4-4376-be47-2e0f73491fe1
- **Created**: 2026-11-15 09:39:54 · @a · f7b436ff-f7a4-4376-be47-2e0f73491fe1

<!-- Header lines are maintained by the script, fixed order: Tags → Status → Created → Sealed.
     The `- **Tags**: …` line is inserted at the top by new --tags; omitted when there are no tags
     (category goes to the ledger and history only, never into this document).
     The `- **Sealed**: …` line is appended on close. -->

## Background

用户要求：把两个参考实现（无羁 `LanZhan-Harmony/WindowsMusicPlayer-TheUntamedMusicPlayer`、wiina `RareSpecies233/wiina`）里值得学的东西收敛成一份可执行的修改方案。用户原话：「继续研究，定一份修改借鉴方案」。

用户分了两类授权：
- **代码逻辑类**：「如果有更优、有更规划的好的方案，可以直接用，不用问。」
- **布局排版类**：「需要我确认。」

调研产出已在 `docs/research/12-reference-implementations.md`（608 行）。

## To Do

- 计划文档待用户过目后再动工；未获批准前不改产品代码。
- 八个 Task 全部未开始（`docs/superpowers/plans/2026-11-15-music-backdrop-and-borrowings.md` 里 58 个 checkbox 全空）。
- 上一轮实现遗留的两处 `[DBG-*]` 插桩（`MpvPlayerPage_Music.cs:518`、`:585`）与临时侧车 `.lrc` 由 Task 8 清理，**目前仍在**。

## Next

`docs/superpowers/plans/2026-11-15-music-backdrop-and-borrowings.md` Task 2 Step 1：把 `LyricPalette` 的 `NeutralCrossover`（`src/mpvw-app/Domains/Playback/Audio/LyricPalette.cs:55`）与 `MinAccentChroma`（`:61`）从 `private const` 改成 `internal const`，然后按 Task 2 Step 2 落地 `tests/conf/MusicBackdropGradientTests.cs`。

## Process

### 用户裁定：八项美术候选只批了一项
给了八个多选项（竖版海报封面 / 加大行距 / 播放条去实色底 / 无图露占位图标 / 引入 0-641-861 三档断点 / 半透明白卡 / 动态背景改大面积彩色氛围），**只勾了最后一项**。⇒ 计划的范围边界就是这一条，其余六项写进「本计划没有做的事」。

### 上一轮的死结与它为什么能解开
真机实测（`reg1.png`，`[DBG-region]`）：文字列覆盖的墙区亮度 **0.0213–0.1944**。白字在亮端 4.30:1、黑字在暗端 1.43:1 ⇒ **任何单一文字色都不可能在这个跨度内满足 4.5:1**。这是算术，不是 bug。

解开的办法不是继续调 scrim（0.373/0.42/0.50 三档都试过，最亮端始终过不了），而是换机制：生成式渐变的每个停止点亮度由 HCT tone 直接决定。tone 就是 CIE L\*，所以「字体能不能读」与「封面是什么颜色」解耦。

实测验证（五个色相 × 两个主题，`CorePalette.Of(accent, TonalSpot)`）：

| 强调色 | 深色三档（白字） | 浅色三档（黑字） |
| --- | --- | --- |
| `#0B92D6` | 12.35 / 9.34 / 5.57 | 17.19 / 10.32 / 7.09 |
| `#DC1E1E` | 12.35 / 9.35 / 5.56 | 17.19 / 10.37 / 7.08 |
| `#00A86B` | 12.40 / 9.35 / 5.57 | 17.07 / 10.30 / 7.06 |
| `#ED7525` | 12.33 / 9.36 / 5.58 | 17.09 / 10.34 / 7.05 |
| `#4285F4` | 12.29 / 9.31 / 5.58 | 17.16 / 10.31 / 7.09 |

**同一 tone 跨五个色相只差 0.11。** 最坏端：深色 5.56（要求 4.5）、浅色 7.05。

### 写计划时被实测纠正的四处
1. `MotionBehaviors.Scalar` 是 **6 参数**（末位 `TimeSpan delay`），计划初稿的 `CrossFade` 只传了 5 个 —— 照抄 `FadeIn`（`:193-195`）才对。
2. `TonalPalette.Tone` 签名实测为 `UInt32 Tone(UInt32)`，不是 `int`；`CorePalette.Of` 有两个重载，要用 `Of(UInt32, Style)`。
3. `LyricPalette.NeutralCrossover` / `MinAccentChroma` 是 **`private const`**，跨类读会编译失败 ⇒ 计划里加了 Step 1 把它们改成 `internal const`（只改可见性）。
4. `ScrollLyricsInstantly` 初稿比真实实现简单：漏了越界守卫、未实例化容器的 `ScrollIntoView` 回退、以 `scroller.Content` 而非列表本身做坐标基准、`ScrollableHeight` 钳制。按 `ScrollLyricsTo`（`:873-906`）逐条补齐。

### 环境陷阱（本轮踩过）
- `pwsh` heredoc 写 1500 行文档 → `spawn ENAMETOOLONG`。长文档必须用 `write` 工具。
- 控制台是 GBK：`pwsh` 里内联中文会变乱码，`[System.IO.File]::ReadAllText` 用相对路径会落到进程当前目录而不是 `cd` 的位置。⇒ 中文内容用 `edit` 工具或纯 ASCII + `\u` 转义写。
- `MaterialColorUtilities` 的 `UInt32` 参数：PowerShell 里 `0xFF0B92D6` 字面量是负数，必须 `[uint32]::Parse($hex, [NumberStyles]::HexNumber)`。

### 无羁本体的实机状态（影响「怎么看美术」）
从 Microsoft Store 装上了（`winget install --id 9NCFN17F3LXJ --source msstore`），但 **左栏导航点不动**。日志根因：

```
System.ArgumentException: 参数错误。 familyName
   at Microsoft.UI.Xaml.Media.FontFamily..ctor(String)
   at UntamedMusicPlayer.Helpers.FontHelper.GetSystemFontFamilies()
   at UntamedMusicPlayer.ViewModels.SettingsViewModel..ctor()
   at UntamedMusicPlayer.Views.SettingsPage..ctor()
```

⇒ `new FontFamily(任意系统字体名)` 在枚举系统字体时抛异常，`SettingsPage` 永远打不开。**这是它的 bug，记进计划当反面教材。** 后续页面美术改用仓库自带的 `Docs/Images/Preview1-8.png`（2560×1440）取证。

## Conclusion

计划文档已落盘：`docs/superpowers/plans/2026-11-15-music-backdrop-and-borrowings.md`，1490 行、UTF-8 无 BOM、纯 CRLF、trailing whitespace 为 0、代码围栏成对、八个 Task 共 58 个 Step 编号连续。

八个 Task：① `MotionBehaviors.CrossFade`（450 ms，复用现有 `Scalar`/`Batch`，不新开动画路径）② `MusicBackdropGradient`（核心算术 + 7 个测试）③ `LyricIndex` 二分查找（8 个测试）④ XAML 换背景层 + 双 `Image` ⑤ 改写 `MpvPlayerPage_Music.cs` 背景与配色路径 ⑥ 歌词滚动尊重 `MotionGate` + 命中点 0.35→0.50 ⑦ 删 `CoverBackdrop` 与 Win2D ⑧ 文档 + 删临时侧车 + 插桩复验 + 部署 + 六条目视清单。

**没有动任何产品代码**（用户还没批计划）。工作区里仍是上一轮实现的 12 M + 7 ??，本轮只新增计划文档一份。

## Execution Log

<!-- Maintained by the script: appended by new / claim / set / release / log / close. Do not edit.
     Backfill with: progress log --id 20261115-0939-cc1f-借鉴无羁与-wiina-的播放器界面重构 --note "...". -->
- 2026-11-15 09:39:54 · new · @a · f7b436ff-f7a4-4376-be47-2e0f73491fe1 · created and claimed
- 2026-11-16 00:45:37 · log · @a · f7b436ff-f7a4-4376-be47-2e0f73491fe1 · 落盘 2026-11-15-music-backdrop-and-borrowings.md（1490 行 / 8 Task / 58 Step）；用户八项美术候选只批了「动态背景改大面积彩色渐变」一项，其余六项明确不做；计划里四处代码按实测源码修正（Scalar 6 参数、Tone(UInt32)、两个 private const 需升 internal、ScrollLyricsInstantly 补齐回退与钳制）；未动产品代码，等用户过目
