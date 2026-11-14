# KDE/elisa「正在播放」页 · 视觉与排版拆解

对象：KDE/elisa `HEAD 2c192e7`；依赖 Kirigami 6.21+（`CMakeLists.txt:17`），实测对照 kirigami `6.33.0`。
方法：`git clone --depth 1 --filter=blob:none --no-checkout` + `git show HEAD:<path>`，未 checkout。

**单位基准（全篇换算依据）**：`gridUnit = 18px`、`smallSpacing = 4`、`mediumSpacing = 6`、`largeSpacing = 8`、`cornerRadius = 5`（kirigami `src/platform/units.cpp:36-46`）。`setGridUnit` 存在于 `units.cpp:90`，但仓库内**无任何调用点**，故 18px 是有效常量，不是运行时可变量。图标档 `iconSizes`：16/22/32/48/64/128（`units.cpp:328-356`）。
**字号基准**：`Kirigami.Theme.defaultFont` = `QGuiApplication` 字体（桌面样式 `src/styles/org.kde.desktop/Theme.qml:69` 用 `TextMetrics.font`），Breeze 惯例 10pt ≈ **13.3px @96dpi**。elisa 从不 `setFont`。

---

## A. 页面结构

正在播放有**两套完全独立的实现**，仓库里没有 `MobileNowPlaying.qml`，也没有 `NowPlayingBar.qml`：

| 场景 | 文件 | 容器 | 定位 |
|---|---|---|---|
| 移动端全屏 | `src/qml/mobile/MobileTrackPlayer.qml` (349L) | 单 `ColumnLayout` + `anchors.fill` | 底部 sheet 的内容 |
| 移动端外壳 | `src/qml/mobile/MobileFooterBar.qml` (255L) | `Flickable` (`StopAtBounds`) | 可拖拽两态抽屉 |
| 桌面页 | `src/qml/ContextView.qml` (440L) | `Kirigami.Page` + `RowLayout` | 侧栏页面 |
| 桌面顶栏 | `src/qml/HeaderBar.qml` (635L) | `ColumnLayout` + `GridLayout` | 底部播放栏的展开态 |

**移动端四段切分**（`MobileTrackPlayer.qml:39-394`）：

```qml
ColumnLayout {                       // :39   anchors.fill, spacing: largeSpacing (8)
    FlatButtonWithToolTip {}         // :44   36×36 固定，AlignTop
    Kirigami.Icon {}                 // :60   封面，边长由公式推导
    Item { Layout.fillHeight: true } // :77   唯一弹性槽，纯占位
    ColumnLayout { id: bottomPlayerControls }  // :80  固定底块
}
```

弹性分配：整页**只有一个** `Layout.fillHeight`，在 `:77` 的空 `Item` 上——它把「封面 + 顶部按钮」与「底部控制块」之间撑开。封面自身**不吃弹性**，它是 `preferredHeight = specWidth` 的定值（`:67-70`）。底部块另有 `Layout.maximumWidth: mainWindow.width - largeSpacing*4`（`:86`，即左右各留 16px 边距），保证控制行永不贴边。

控制块内部还有两条水平弹簧实现「两端对齐」：`Item { Layout.fillWidth: true }` 在 `:339` 和 `:380`，把音量按钮顶左、播放列表按钮顶右，中间三个传输键居中。

**桌面端**（`ContextView.qml:235-343`）：`RowLayout` 两栏各半宽，靠 `wideMode`（`:238-239`）判定是否分栏；窄时退化为「信息 / 歌词」二选一满宽切换（`:250-256`、`:329-343`）。

---

## B. 视觉层级

### 最大元素：封面，边长由公式推导，不是固定值

```qml
readonly property real specWidth: Math.min(
    mainWindow.width  - Kirigami.Units.largeSpacing * 4,                 // w - 32
    mainWindow.height - Kirigami.Units.largeSpacing * 8
                      - (minimizePlayer.height + bottomPlayerControls.height))
```

`MobileTrackPlayer.qml:61-65`。三个 `width` 属性（preferred/min/max）全绑同一个 `specWidth`，`preferredHeight` 也是它（`:67-70`）→ **严格正方形，硬锁定**。

两个瓶颈项谁先输，取决于设备形态：

| 场景 | 高度项 `h−64−36−235` | 宽度项 `w−32` | 结果 |
|---|---|---|---|
| 桌面默认 900×648（`ElisaMainWindow.qml:240-241`） | 313 | 868 | **313px**，占窗高 48%、占窗宽 35% |
| 手机竖屏 360×780 | 445 | 328 | **328px**，占窗宽 91% |
| 临界 | — | — | `w−32 = h−335` 时两项相等 |

底部块实测 ≈ **235px**（3 × 54 控件行 + 3 行 ≈17px 文本 + 5 × 4px 间距 = 162+51+20）。

注意公式**用 `mainWindow` 而非自身尺寸**，而组件实际被 sheet 的 16px 边距 + 安全区向内缩；多减的 `largeSpacing*4`（32px，`:63` 用 `*8` 而 `:62` 用 `*4`）正是给这层内缩留的余量——所以封面永远不会撑破容器，代价是**永远比理论可用空间小 32px**。

桌面 `HeaderBar.qml:359`：`min(0.9×(min(w,h)−32), portrait ? gridLayoutContent.height/3 : gridLayoutContent.width/2)`，900×648 下高度项 = `0.9×616 = 554px`，通常由栏目内容宽（扣除 `0.15×w` 左右边距后的一半）约束；另有下限 `mainLabel.height − smallSpacing`（`:362-365`），即封面永远不小于标题行高减 4px。

### 层级数量：移动端正文只有 **1 级字号**、靠字重分 2 档

| 移动端层级 | 元素 | 数值 |
|---|---|---|
| 1 | 封面 | 313px 边长（默认 900×648） |
| 2 | 标题 | level 4 = 14.7px + **Bold** + `"white"`（`:99`） |
| 3 | 作者、专辑 | 同为 level 4 = 14.7px，**仅 Normal**（`:130`、`:159`） |
| 4 | 全部控件 | 54px 边长，图标本身 16–32px |

三个文本标签字号**完全相同**，标题只靠字重区分。这是全篇最值得注意的排版决策：在动效/模糊背景会吞掉细微字号差的环境里，用 700 权重做唯一区分器。

桌面端有真阶梯（`HeaderBar.qml:449`、`:490`、`:530`）：封面 → L1 Bold 18px 标题 → L3 15.3px 作者/专辑，共 3 级字阶 + 封面。

### 次要信息怎么降级

- **字号**：桌面 `L1 1.35 → L3 1.15`（比值 1.17，18→15.3px），移动端 `L4 1.10 → L4 1.10`（比值 1.00）。
- **透明度**：`Theme.subtitleOpacity = 0.75` 存在（`Theme.qml:54`）且被 6 处列表委托使用（`GridBrowserDelegate.qml:176`、`ListBrowserDelegate.qml:98`、`TrackBrowserDelegate.qml:257` 等），但**正在播放页一次都没用**——模糊背景上再降 alpha 会掉对比度。
- **颜色**：唯一的降级色是滑块右侧的 `"grey"`（`MobileTrackPlayer.qml:36`），比正文 `"white"` 低一档；不存在 `Theme.textColor` 的 alpha 变体。
- **粗体当高亮**：歌词当前行只加粗、不变色不放大（`LyricsView.qml:96`）。

---

## C. 间距

### 用到的 Kirigami 常量与实测值

| 常量 | 值 | 出现位置 |
|---|---|---|
| `gridUnit` | **18px** | 控件尺寸的主要乘数：×2=36、×3=54、×3.5=63、×5=90、×10=180、×16=288、×17=306、×44=792、×50=900 |
| `smallSpacing` | **4px** | 控制块内间距 `MobileTrackPlayer.qml:82`；桌面工具栏按钮间距 `MediaPlayerControl.qml:169` |
| `mediumSpacing` | **6px** | 正在播放页**未使用** |
| `largeSpacing` | **8px** | 页主间距 `:41`；`×2=16` sheet 内边距 `:209`；`×4=32` 内容最大宽扣减 `:86`；`×6=48` 桌面文本列间距 `HeaderBar.qml:416`；`×8=64` 高度扣除 `:63` |
| `cornerRadius` | **5px** | 音量弹窗背景 `MobileVolumeButton.qml:55` |
| `gridUnit/6` | **3px** | 手机进度条高 `MobileMinimizedPlayerControl.qml:84` |
| `iconSizes.small/2` | **8px** | 桌面底栏按钮角标 `MediaPlayerControl.qml:222` |

只在 4 / 8 / 16 / 32 四档上，没有 12 / 24 中间档。**54px（`gridUnit*3`）是唯一的触控行高**，所有移动端可点元素（音量、上一首、播放、下一首、播放列表、信息/随机/循环）都是 54×54。

### 硬编码数字（要挑的）

- `MobileTrackPlayer.qml:35-37`：`"white"` / `"grey"` / `"white"` 直接写死在滑块上，注释 `:34` 自认「在模糊背景上做主题化没有意义」。
- `MobileTrackPlayer.qml:99,130,159`、`MobileMinimizedPlayerControl.qml:144,162`：正文色 `"white"`。
- `MobileFooterBar.qml:130`：`"#424242"` 兜底底色；`MobileVolumeButton.qml:55`：`"#616161"`。
- `Theme.qml:52`：`"#eff0f1"`（注释说是 Breeze Dark 的文本色），经 `HeaderBar.qml:319` 向下继承整棵子树。
- `ContextView.qml:160`：背景 `opacity: 0.2`（软件渲染 0.1）。
- 模糊参数全为字面量：`blurMax: 64`（移动）/`40`（桌面）、`brightness: -0.2`/`-0.3`、`saturation: -0.3`、`blurMultiplier: 2`。
- `MobileMinimizedPlayerControl.qml:251`：`Item { implicitWidth: floor(smallSpacing / 2) }` = **2px**，纯魔法数。
- `GridBrowserDelegate.qml:151`：`level: 6`——Kirigami 只定义 1..5，越界后静默回落到 ×1.0。

**判定**：正在播放页的布局间距是干净的（全部走常量），脏的是**颜色**与**模糊参数**。这不是疏忽，是有意的：模糊背景使调色板失去意义，作者选择用「背景恒暗」这一个不变式换掉整套主题适配。

---

## D. 配色

### 角色来源：全部是 QPalette 的转写，应用层零调色

`src/styles/org.kde.desktop/Theme.qml:11-67` 把 Kirigami 的每个角色映射到 `SystemPalette`：

| Kirigami 角色 | 来源 |
|---|---|
| `textColor` / `disabledTextColor` | `palette.windowText` |
| `backgroundColor` | `palette.window` |
| `highlightColor` / `activeBackgroundColor` | `palette.highlight` |
| `activeTextColor` | `palette.highlightedText` |
| `headerTextColor` / `headerBackgroundColor` | `palette.text` / `palette.base` |
| `complementaryTextColor` / `complementaryBackgroundColor` | `palette.text` / `palette.base` |

elisa 只用 4 个：`Kirigami.Theme.textColor`、`highlightColor`（手机进度条 `MobileMinimizedPlayerControl.qml:85`）、`backgroundColor`（桌面背景兜底 `HeaderBar.qml:190`）、以及 `colorSet: Complementary / Header` 的继承开关（`MobileTrackPlayer.qml:54,181`；`MediaPlayerControl.qml:50`）。

### 从封面取色：**不做取色，做模糊**

没有 dominant-color 提取。做法是「封面原图 → 模糊 → 压暗 → 降饱和」，全部由 **`QtQuick.Effects` 的 `FX.MultiEffect`** 实现。仓库里**没有 `FastBlur`，没有 `Kirigami.ShadowedImage`**（全仓 grep 无命中）。

```qml
layer.enabled: GraphicsInfo.api !== GraphicsInfo.Software   // :147
layer.effect: FX.MultiEffect {
    autoPaddingEnabled: false; blurEnabled: true; blur: 1
    blurMax: 64; blurMultiplier: 2
    brightness: -0.2; saturation: -0.3
}
```
`MobileFooterBar.qml:134-165`（内联 `component BlurredImage : Image`，`fillMode: PreserveAspectCrop`）。软件渲染分支直接给一层黑色 `Rectangle`、`opacity: 0.8`（`:159-164`），避免糊成一片。参数差异：移动 sheet 64/−0.2/−0.3（`:157`）、迷你条 64/−0.3（`MobileMinimizedPlayerControl.qml:53-61`）、桌面顶栏 64/−0.2/−0.3（`HeaderBar.qml:160-170`）、桌面页 **40**（`ContextView.qml:161-166`，且不压暗降饱和）——四处各写一遍，没有共享常量。

切歌时**双图层交叉淡出**：两个 `BlurredImage` 实例，`opacity` 1↔0，`duration: longDuration`（200ms）、`Easing.Linear`（`MobileFooterBar.qml:167-175, 220-254`）；桌面版用 `StackView` 的 `replaceEnter: OpacityAnimator(200ms)` + `replaceExit: PauseAnimation`（`ContextView.qml:168-183`），后者是为了避免换图瞬间透出下层。

叠色：迷你条在模糊层上再压一层 `palette.dark`，`opacity: Theme.mediaPlayerControlOpacity = 0.6`（`MobileMinimizedPlayerControl.qml:72-77`；`Theme.qml:29`）；桌面底栏用 `palette.midlight` 同 0.6（`MediaPlayerControl.qml:39-44`）。

### 明暗主题怎么切换

不切换——**跟随系统 QPalette**。应用内可覆盖：`ElisaApplication.colorSchemesModel` 列出配色方案，`icon.source: "image://colorScheme/" + name`，选中项写 `activeColorSchemeName`，**空串表示跟随系统**（`ApplicationMenu.qml:64-81`、`SettingsForm.qml:188-207`）。改的是 QPalette，Kirigami 角色自动跟着变。

推论：elisa 的正在播放页**没有 Light 模式的独立设计**。它靠「模糊后的封面 + 压暗」保证背景恒暗，再无条件写 `"white"`。因此 `HeaderBar.qml:319` 敢把整个子树的 `textColor` 覆写成 `#eff0f1`。

背景开关：`ShowNowPlayingBackground` 默认 `true`（`src/elisa_core.kcfg:13-18`）；关闭时 `ContextView.qml:155` 的 `active` 为假，直接露 `Theme.backgroundColor`。

---

## E. 字体

### 阶梯来源：`Kirigami.Heading` 的 `level` × `defaultFont.pointSize`

`src/controls/Heading.qml:14-33` 的乘数表，`pointSize` 基准 10pt（13.3px @96dpi）：

| level | 乘数 | pt | px | elisa 用在哪 |
|---|---|---|---|---|
| 1 | ×1.35 | 13.5 | **18.0** | 桌面标题 `HeaderBar.qml:449`（另加 `font.bold`） |
| 2 | ×1.20 | 12.0 | 16.0 | 未用 |
| 3 | ×1.15 | 11.5 | **15.3** | 桌面作者 `:490`、专辑 `:530` |
| 4 | ×1.10 | 11.0 | **14.7** | 移动标题 / 作者 / 专辑 `MobileTrackPlayer.qml:88-174` |
| 5 | ×1.00 | 10.0 | **13.3** | `LabelWithToolTip.qml:16` 默认值 |
| （6，越界） | ×1.00 | 10.0 | 13.3 | `GridBrowserDelegate.qml:151` 误用 |

**字重**：`Heading.qml:35` 只在 `type: Kirigami.Heading.Primary` 时才给 `DemiBold`，否则 `Normal`；`Heading.qml:37` 的 `type: Secondary` 会额外给 `opacity: 0.75`（elisa 未使用）。默认 `type` 是 `Normal`（`templates/Heading.qml:89`），所以 elisa 全部**手写 `font.bold: true`** 来强调。

### 不走 Heading 的两处

`MobileMinimizedPlayerControl.qml:144,162`：裸 `QQC2.Label`，`font.pointSize: Kirigami.Theme.defaultFont.pointSize * 1`——乘 1 是空操作，等于 13.3px，靠 `font.bold` 分主次。迷你条比全屏页**整体小一级**（13.3 vs 14.7），这是它作为「收起态」的唯一字号信号。

`LyricsView.qml:23`：`pointSize` 是外部注入属性，默认 `defaultFont.pointSize` = 13.3px；桌面侧由 `HeaderBar.qml:597-603` 在 `width < 300 || height < 220` 时给 1.0×、否则 1.5×（**20px**）。这是全仓唯一一处响应式字号。

### 数字排版

时间码用等宽数字特性：`font.features: {"tnum": 1}`（`Theme.qml:66,72`；`DurationSlider.qml:79,130`），并用 `TextMetrics` 以 `"00:00:00"` 量出列宽，防止秒数跳动时滑块宽度抖动（`DurationSlider.qml:69-72,85,136`）。

**结论**：全局实际只落地 4 个字号——18 / 15.3 / 14.7 / 13.3（+ 歌词 20）。最大比 13.3→18 仅 **1.35 倍**，字阶极窄；层级几乎全靠字重与留白承担。

---

## F. 布局方式与响应式

### 断点只有三个，且都是「像素常量 / 派生布尔」

| 断点 | 值 | 定义 | 触发什么 |
|---|---|---|---|
| `viewSelectorSmallSizeThreshold` | **792px** = `gridUnit*44` | `Theme.qml:41` | 迷你条显示/隐藏滑块与音量键（`MobileMinimizedPlayerControl.qml:37,87,195,207`）；桌面判定 `isWidescreen`（`ContextView.qml:44`、`ElisaMainWindow.qml:251`） |
| 最小窗宽 | **306 / 612px** = `gridUnit*17 / *34` | `ElisaMainWindow.qml:203` | 移动 17 格、桌面 34 格 |
| 歌词字号阈值 | 300×220 | `HeaderBar.qml:598` | 1.0× → 1.5× |

另有**方向判定不用宽高比较，用比值**：`portrait: (contentZone.height / contentZone.width) > 0.7`（`MobileFooterBar.qml:39`、`HeaderBar.qml:34`）。0.7 而非 1.0，意味着「略高于宽」就算竖排——为留出安全区与键盘弹出做的前置判断。

### 变窄变矮时先塌什么

1. **封面先缩**（它是唯一的可变量，`specWidth` 直接吃 `mainWindow.width/height`）。
2. 桌面：`wideMode` 失效 → 左右两栏变二选一满宽（`ContextView.qml:250-256,329-343`）；工具按钮 `display: TextBesideIcon ↔ IconOnly`（`:113,124,135`）。
3. 移动迷你条：`isWidescreen` 为假 → 隐藏中间滑块（`:182-195`）和音量键（`:199-207`），只剩封面 + 两行文本 + 三键。
4. 移动全屏 sheet：**什么都不塌**，只缩封面。文本永远单行 `elide`（`MobileTrackPlayer.qml:104`），标签 `visible: text.length > 0`（`:123`）——空字段直接消失而不是留空。
5. 桌面顶栏：`contentZone.height > mainLabel.height` 才显示主体网格（`HeaderBar.qml:324`），更矮时 `trackInfoGrid` 从 `TopToBottom(4行1列)` 切成 `LeftToRight(1行4列)`（`:427-442`），列宽 `width / visibleChildren × 0.8`。

### 封面尺寸公式

```qml
// 移动全屏：MobileTrackPlayer.qml:61-65，正方形硬锁
Math.min(w - largeSpacing*4,                       // w - 32
         h - largeSpacing*8 - 36 - controls.height) // h - 64 - 36 - ctrl

// 桌面顶栏：HeaderBar.qml:359
Math.min(smallerDimension * 0.9,                   // 0.9*(min(w,h)-32)
         portrait ? gridLayoutContent.height / 3
                  : gridLayoutContent.width  / 2)
// 下限：mainLabel.height - smallSpacing（:362-365）
```

注意两者**都在用减法而不是比例**：先扣掉所有固定开销（边距 + 顶栏 + 控制块），剩下的才给封面。这保证了「无论窗口多矮，控件区永不压缩」，代价是极矮窗口下封面会被算成 0 甚至负数——elisa 用 306px 的 `minimumHeight` 兜住（`ElisaMainWindow.qml:204`），公式本身不做 clamp。

### 抽屉状态机（移动端独有）

`MobileFooterBar.qml`：`contentZone` 高度 = `mainWindow.height + playControlItem.height`（`:178-188`），故意比视口**高出整整一个迷你条**；`contentY` 在 `0` 与 `contentHeight/2` 之间两态（`:45`），松手阈值 `contentY > contentHeight/4`（`:89`），动画 `longDuration*2 = 400ms`、`Easing.OutCubic`（`:53-68`）。窗口尺寸变化时 `resetToBoundsOnResize` 重算（`:98-112`）。即：**用「内容比容器高」实现拖拽，不写自定义手势识别**。

---

## G. 可借鉴 / 不可借鉴

### 可借鉴（附 WinUI 3 落地方式）

1. **单一弹性槽**：整页只有一个 `Layout.fillHeight`（`MobileTrackPlayer.qml:77`），其余全是定值或推导值。后果——布局只有一个自由度，任何窗口尺寸下都不会出现两个元素互相挤。→ WinUI：`Grid` 里 `RowDefinition Height="*"` 只给一行，其余 `Auto` / 固定像素。
2. **三段式骨架 36 / 弹性 / 162**：顶 36（`gridUnit*2`）+ 中弹性 + 底 3×54。底部控制块的三个 54 行是**等高等距**的，形成稳定的视觉基座。→ WinUI 用 `Grid` + `RowSpacing="4"`，行高 `54` 资源化。
3. **54px 触控基准**：`gridUnit*3`。比 WinUI 的 44px 最小触控目标大 10px，实测更适合运动中操作。→ `x:Double x:Key="ControlRowSize">54</x:Double>`。
4. **层级靠字重不靠字号**：字号跨距只有 1.35 倍，标题/作者/专辑三者字号完全相同（14.7px），只有 `Bold` 不同。这是对「背景是活动图像、字号差会被吞掉」的正面回应。→ WinUI `FontWeight="SemiBold"` 而非拉大 `FontSize`。
5. **背景不变式换对比度确定性**：模糊层保证恒暗 → 正文无条件 `"white"` → 不需要第二套配色。**这是整套设计成立的前提，也是它最大的局限**（见下）。
6. **双图层交叉淡出切歌**：两个 `Image` + `opacity` 1↔0，200ms `Linear`（`MobileFooterBar.qml:167-175`）。比「直接换 source」无闪，比「淡入淡出同一层」不会中途透底。→ WinUI：两个 `Image` + `Storyboard` 双 `DoubleAnimation`。
7. **兜底底色先于模糊就绪**：`"#424242"` 矩形（`MobileFooterBar.qml:130`）、`palette.dark` 0.6（`:72-77`）保证模糊未渲染的第一帧不闪白。→ WinUI：`AcrylicBrush` 的 `FallbackColor` / `TintColor`。
8. **抽屉用溢出高度实现**，不写手势识别（`:178-188`）。→ WinUI 可用 `ScrollView` + `SnapPointsType`，或用 `Grid` 两行 + `TranslateTransform`。

### 不可借鉴（依赖 QtQuick 特性或本身就是缺陷）

1. **`Layout.fillHeight` 的隐式尺寸协商**：QML 用 `implicitHeight` / `preferredHeight` / `minimumHeight` / `maximumHeight` 四值协商，父容器自动分配；WinUI 的 `Grid` 只有 `*` / `Auto` / 固定三态，**没有隐式尺寸参与协商**。→ 必须显式写 `MinHeight` 或改用 `Grid` 的 `*` 行 + `MinHeight` 双保险。
2. **`Kirigami.Units` 的全局缩放**：`gridUnit` 是可被 `setGridUnit()` 改写的全局单例（`units.cpp:90`；当前无调用但 API 存在），改一个数全 UI 等比缩放。WinUI 的 `x:Double` 资源**没有这种传递性**——`{StaticResource}` 是一次性取值，改资源不会重算已绑定尺寸，必须在 `ThemeDictionaries` 里准备多套并在 `VisualState` 里切换。
3. **无断点的纯推导布局**：elisa 除 792 外没有 `AdaptiveTrigger` 式的状态切换，全靠 `Math.min` 连续插值。WinUI 里更适合 `VisualStateManager` + `AdaptiveTrigger MinWindowWidth`，因为 XAML 的 `Math.min` 绑定要写 `x:Bind` 转换器，比 QML 麻烦得多。
4. **硬编码 `"white"` 不可移植**：elisa 安全是因为背景恒暗。WinUI 若做 Light 主题 + 浅色封面，白字会消失。→ 必须 `ThemeDictionaries` 双套，或对背景采样亮度后切前景（elisa 明确没做）。
5. **魔法数与越界**：2px 的 `floor(smallSpacing/2)`（`MobileMinimizedPlayerControl.qml:251`）、`level: 6` 越界（`GridBrowserDelegate.qml:151`）、声明后从未使用的 `imageSourceSize: 512`（`MobileTrackPlayer.qml:32`）与 `portrait`（`:30`）。这些是活代码里的债务，不该照抄。
6. **模糊参数是四组不一致的字面量**（§D 表）：桌面页 `blurMax: 40` 与其余三处 `64` 不同，`brightness` 也有 −0.2 / −0.3 两种。→ WinUI 应抽成一组资源（`BlurRadius` / `Brightness` / `Saturation`），不要在四个地方各写一遍。
7. **`FX.MultiEffect` 是 Qt 6.5+ 的 `QtQuick.Effects`**，且有 `GraphicsInfo.api === Software` 的运行时分支（`MobileFooterBar.qml:147`）。WinUI 对应 `Microsoft.UI.Composition` 的 `GaussianBlurEffect` + `CompositionEffectBrush`；`AcrylicBrush` 的 `HostBackdrop` 取的是窗口后方而非封面图，**不能直接替换**，必须对封面 `Image` 单独做 `CompositionEffectBrush`。

---

## H. 引用清单

| 结论 | 引用 |
|---|---|
| gridUnit=18 / small 4 / medium 6 / large 8 / radius 5；`setGridUnit` 存在（`units.cpp:90`）但全仓无调用 | kirigami `src/platform/units.cpp:36-46,90` |
| 图标档 16/22/32/48/64/128 | kirigami `src/platform/units.cpp:328-356` |
| Heading 乘数 1.35/1.20/1.15/1.10/1.00；默认 Normal，仅 Primary 才 DemiBold | kirigami `src/controls/Heading.qml:14-33,35`；`src/templates/Heading.qml:89` |
| 颜色角色 = QPalette 转写；defaultFont = 应用字体（未 pin 字号） | kirigami `src/styles/org.kde.desktop/Theme.qml:11-67,69` |
| 移动端四段 ColumnLayout + 唯一弹性槽 + 两条水平弹簧 | `src/qml/mobile/MobileTrackPlayer.qml:39,44,60,77,80,339,380` |
| 封面公式 min(w−32, h−64−36−controls)，正方形硬锁 | `MobileTrackPlayer.qml:61-65,67-70` |
| 三个标签同为 level 4，标题仅 Bold/white | `MobileTrackPlayer.qml:88-174`（`:99`） |
| 控制块 4px 间距、最大宽 w−32、54px 控件行 | `MobileTrackPlayer.qml:82,86,178,187-189,323` |
| 滑块硬编码 white/grey + 自认注释 | `MobileTrackPlayer.qml:34-37,316` |
| 抽屉几何 = 窗高 + 底栏高；两态 contentY、阈值 /4、400ms OutCubic；内边距 16 | `src/qml/mobile/MobileFooterBar.qml:45,53-68,89,178-188,209` |
| portrait = h/w > 0.7（两处同式） | `MobileFooterBar.qml:39`；`HeaderBar.qml:34` |
| 模糊参数 64/2/−0.2/−0.3 + 软件渲染黑块回退 | `MobileFooterBar.qml:147-164` |
| 双图层交叉淡出 200ms Linear | `MobileFooterBar.qml:167-175,220-254` |
| 迷你条高 max(implicit,63)；792 断点隐藏滑块/音量；字号 ×1 空操作；2px 魔法数 | `src/qml/mobile/MobileMinimizedPlayerControl.qml:26,37,144,162,182-207,251` |
| 3px 手机进度条 + highlightColor；palette.dark × 0.6 叠层 | `MobileMinimizedPlayerControl.qml:72-77,84-86`；`Theme.qml:29` |
| elisa 令牌：180 封面 / 792 断点 / 0.75 副标题 / #eff0f1 | `src/qml/Theme.qml:24,41,52,54` |
| 桌面底栏 spacing 0 + 90px 音量 + 8px 弹簧 | `src/qml/MediaPlayerControl.qml:39-44,76-86,166` |
| 桌面页两栏 / wideMode 判定；窄时二选一满宽 | `src/qml/ContextView.qml:235-244,250-256,329-343` |
| 背景 active 条件 + 0.2/0.1 opacity + 源图 clamp 900 | `ContextView.qml:155,160,228-230` |
| 工具按钮 TextBesideIcon ↔ IconOnly | `ContextView.qml:113,124,135` |
| 桌面标题 L1 Bold / 作者专辑 L3；整棵子树 textColor 覆写 | `src/qml/HeaderBar.qml:319,449,490,530` |
| 封面 0.9*(min−32)、h/3 或 w/2、下限 title−4；文本列 4→1 行重排 | `HeaderBar.qml:359,362-365,410-442` |
| 歌词字号 1.0×/1.5×（阈值 300×220）；高亮只加粗；渐隐 mask；居中 maths | `HeaderBar.qml:597-603`；`src/qml/LyricsView.qml:26-53,77-84,96,122,126-133` |
| tnum 等宽数字；时间码量宽防抖；滑块标签两行/一行切换 | `Theme.qml:66,72`；`DurationSlider.qml:69-72,79-85,81-105,130-136` |
| 命中区大于可视槽（containmentMask） | `src/qml/AccessibleSlider.qml:38,54,61-67` |
| 最小窗宽 306/612、最小高 306、默认 900×648；isMobile 决定用哪条播放条 | `src/qml/ElisaMainWindow.qml:203-204,240-241,247,427-438` |
| 背景开关默认 true | `src/elisa_core.kcfg:13-18` |
| 配色方案选单（空串=跟随系统） | `src/qml/ApplicationMenu.qml:64-81`；`SettingsForm.qml:188-207` |
