# MPV WinUI

一个 mpv 的 WinUI 3 前端。窗口由外壳切成三块：导航面板、内容区、控制栏；内容区里同一个播放页有三种状态。术语按部件分组。

## Language

### 外壳与导航

**外壳（Shell）**:
承载导航与内容的窗口骨架，`Shell/MainWindow.xaml` 的根。它只负责布局、主题与表面，不播放任何东西。
_Avoid_: 主窗口、框架、App

**导航面板（ShellNav）**:
左侧那列五个 destinations（主页 / 音乐库 / 视频库 / 播放队列 / 播放列表）。底部的设置不是 destination，是它自己的 `ShellSettingsButton`。宽度由 `ShellNav.DisplayMode` 决定：Expanded 展开、Compact 收成图标栏、Minimal 变浮层。
_Avoid_: 侧栏（也指播放列表面板）、导航栏、pane

**导航列（ShellNavColumn）**:
导航面板背后那块圆角底色，没有子元素，只有 Background；右缘由 1 px 的 `ShellNavSeam` 收边。它是表面，不是容器。
_Avoid_: 侧栏容器、导航背景、`ShellNavPaneSurface`（不存在）

**导航缝（ShellNavSeam）**:
导航列右缘那 1 px 的分隔线。它是一条实色矩形，不是描边，因此不受 BorderThickness 影响。
_Avoid_: 分割线、边框、divider

**库区（library section）**:
五个导航目标中的每一个（主页、音乐库、视频库、播放队列、播放列表）。它们都渲染在库宿主里，彼此切换不换页。
_Avoid_: 页面、Tab、视图

**页面状态（ShellPage）**:
播放页的三种状态：Library（只看库）、Playing（只看画面）、LibraryWhilePlaying（播放中回库，控制栏出现播放中卡片）。一个宿主页、三种状态，因为换链面板不能离开视觉树。全窗口是叠在它上面的另一个维度，不属于这三种。
_Avoid_: 模式、界面、view

### 控制栏与控制面板

**控制栏（transport bar）**:
横贯窗口底部的播放控制条，代码里是 `PlayerControl`，页面里的实例叫 `ShellPlayerBar`。高度是固定 token `MpvShellBarRowLength`，**不随窗口宽度缩放**。
_Avoid_: 状态栏（代码注释里的历史叫法，已废弃）、播放条、底部栏、`ControlPanelGrid`（只是栏内一层 Grid）。代码标识符保持 `transport`。

**控制面板（quick-control panel）**:
从控制栏弹出的小窗，560×460，带 声音 / 画面 / 字幕 分页。它是弹层，不是控制栏的一部分。
_Avoid_: 快捷面板、设置面板（那是 `SettingsWindow`）、状态栏

**播放中卡片（PlayingPeek）**:
库视图播放中时出现在控制栏右端的那张卡：缩略图 + 标题 + 副标题，悬停才浮出高亮框。它只在 LibraryWhilePlaying 存在，Playing 状态下让位给按钮组。
_Avoid_: 悬浮框（"悬浮"在本项目指浮层）、悬停高亮框（那只是它的一个状态）、缩略图、peek（仅作代码标识符，不当名字用）

**播放浮层（popup layer）**:
Popup / Flyout / ContentDialog / InfoBar 的统称 —— 一切浮在页面之上、各自有自己关闭规则的东西。
_Avoid_: 弹窗（只指 ContentDialog）

### 页面里的部件

**播放列表面板（playlist panel）**:
播放页右侧那条 320 宽的队列栏。它是布局里的一列，不是 Popup。
_Avoid_: 侧栏、播放队列、抽屉

**库宿主（LibraryHost）**:
内容区里承载库区的那个 Grid，与舞台宿主、音乐宿主同级，Z 序在它们之下。
_Avoid_: 库页面、列表页

**舞台宿主（StageHost）**:
内容区里承载视频画面的那一层：换链面板、预览层、OSD 都在里面。
_Avoid_: 视频页、播放器

**音乐页（music page）**:
音乐播放时的整页：封面 + 标题/歌手/专辑 + 歌词。它在音乐宿主的 Z 序最高层，盖住库区。
_Avoid_: 音乐模式（那是 `IsAudioOnly` 这个标志）、音乐库

**音乐库（music library）**:
库区里音乐那一段：歌曲 / 专辑 / 艺术家三个 tab 和它们的网格。它和音乐页是两个东西。
_Avoid_: 音乐页、`MusicHost`

**卡片（card）**:
库网格里的一个条目：`LibraryCard` 是外观，`LibraryEntry` 是数据，选中状态记在 entry 上而不是卡片上。
_Avoid_: 图块、网格、tile

**队列（queue）**:
mpv 自己 `playlist` 属性的镜像，唯一真相是 `PlaylistItems`。所有"接下来播什么"都问它；导航里那一节叫"播放队列"。
_Avoid_: 列表、播放列表

**命名播放列表（named playlist）**:
用户自己命名、存成 `.m3u` 的曲目集合；导航里那一节就叫"播放列表"。
_Avoid_: 歌单、曲目单

### 画面模式

**全窗口（fullwindow）**:
画面铺满内容区的 UI 状态，窗口本身不变。
_Avoid_: 全屏、最大化、fullscreen

**全屏（fullscreen）**:
mpv 的 `fullscreen` 属性 + presenter 真的切到全屏，控件全部隐藏。
_Avoid_: 全窗口、最大化

**画中画（PiP）**:
独立小窗口 `PiPWindow` 承载画面，主窗口继续放着。
_Avoid_: 小窗、悬浮窗、全窗口

### 表面

**表面（surface）**:
外壳三层（导航列、内容、控制栏）各自的底色。两种形态：base（不透明，没有材质）与 veil（薄涂在有材质之上），运行时由 `HasBackdrop` 决定用哪种。
_Avoid_: 背景、底色、Mica、backdrop

**薄涂（veil）**:
覆盖在背景材质之上的半透明颜色。它压暗材质、保证文字可读，**永远不能变成全透明**。
_Avoid_: 遮罩（scrim 是卡片悬停那层）、蒙层、透明度

**背景材质（backdrop）**:
窗口背后的系统材质，Mica / Acrylic / 无。`HasBackdrop` 的唯一含义是"此刻真的有材质可透"，不是一种模式名。
_Avoid_: 云母、亚克力、毛玻璃、主题
