数据来源：commit 67314b1e01119ba5707c626170ea9f4f046f2674
路径缩写（全部位于 `src/tauon/t_modules/`）：`t_main.py`、`t_custom.py`、`t_draw.py`、`t_extra.py`、`t_themeload.py`；主题在 `src/tauon/theme/`。`scale` = `gui.scale`。

# A. 结构与层级

**入口**：`class Showcase`（t_main.py:52495），`render()`（t_main.py:52515），实例化（t_main.py:62477）。每帧在 `if gui.combo_mode` 分支里调用两次之一：`gui.pl_update` 时（t_main.py:66519）、缓存帧时（t_main.py:66532）。进入路径 `enter_showcase_view`（t_main.py:17895）→ `enter_combo`（t_main.py:17868）→ `showcase_mode = True`（t_main.py:17900）。

**四块构件**

1. 底色：唯一整块填充 `ddt.rect((0, panelY, w, h−panelY), lyrics_panel_background)`（t_main.py:52563–52564）。注意高度只减 `panelY` 不减 `panelBY`，底部 51/66×scale 由底栏覆盖（t_main.py:67060 在 66532 之后绘制）。
2. 封面框：`draw_showcase_art_box`（t_main.py:52432）。外层阴影 rect（t_main.py:52448–52456）、本体（52457）、挖洞记录（52458）、封面位图（52460）、milky 可视器（52464–52475）。
3. 歌词列：起点 `gcx`（t_main.py:52668–52669）、矩形（52676）。三种互斥形态——同步歌词（52698–52703）、纯文本歌词（52736–52759）、无歌词居中（52704–52735）。
4. wide_art 宽幅版：整块替换 2+3，只画封面 + 三行元数据（t_main.py:52611–52649），末尾 `return`（52646–52649）——**宽幅模式不显示歌词**。
5. 可视器 spec4：`render_vis_at`（t_main.py:52764），延迟到顶层 `draw_vis4_top`（52772）→ 实际绘制（t_main.py:68906–68907）。
6. 歌词变体 chips：`LyricSwitcher`（t_main.py:25480），`begin`（25507）/`end`（25578）。

**z 序（单帧）**：清屏到 `main_texture`（t_main.py:66096–66103）→ 模糊封面底，最先画（66108–66110）→ showcase（66519/66532）→ 顶栏（66990）→ 底栏（67060）→ view_box（68400）→ 整帧 blit（68787）→ 可视器顶层（68906）。播放页夹在"模糊底"与"顶/底栏"之间，可视器浮在一切之上。

**视觉主体判定（按面积算，scale=1）**
- wide 模式 1600×900：`panelY=30`、`panelBY=66`（Feux 面板，t_main.py:764–767）→ `available_h=804`；`box_w=min(round(1600×0.756)=1210, 954)=954`、`box_h=round(954×0.45)=429`（t_main.py:52612–52616）。面积 409,266 px²，占窗口 28.4%，占可绘区 31.8%。此时元数据只有 78×scale 高的三行（52625），封面是绝对主体。
- 普通模式 1400×900：`box=min(700, int(900×0.4+120)=480)=480`（52522–52523）；`gcx=210+480+210+10−100=810`（52668）；`lyrics_rect` 宽 `1400−810=590`、高 `900−30−66=804`（52676）→ 474,360 px²，是封面 480²=230,400 px² 的 **2.06 倍**。此时歌词列才是面积主体，封面是次体。

**结论**：Tauon 没有"播放页主体"这一设计概念，它的主体是`window_h/window_w` 与两个开关（`showcase_wide_art`、900×scale 阈值）在运行时算出来的，宽屏封面上位、常规屏歌词上位。

# B. 间距

| 常量 | 原值 | 单位 | 派生方式 | 出处 |
|---|---|---|---|---|
| panelY | 30 | px×scale | 固定 | t_main.py:784 |
| panelY（大顶栏） | 100 | px×scale | w<600×scale 触发 | t_main.py:17116–17118 |
| panelBY | 51 或 66 | px×scale | FeuxBar 开关二选一 | t_main.py:764–767 |
| 封面边长 | h×0.4+120 | px×scale | 视口高线性 + 常数 | t_main.py:52522 |
| 封面边长上限 | w/2 | px | 半窗宽夹取 | t_main.py:52523 |
| 封面 x | 0.15w（竖窗 0.07w） | 比例 | 宽高比>0.7 切换 | t_main.py:52530、52536 |
| 封面 y | h/2−box/2−10 | px×scale | 垂直居中减 10 | t_main.py:52531 |
| 封面阴影外扩 | 2（总增 4） | px×scale | 固定 | t_main.py:52450–52453 |
| hide_art 余量 | 45 | px×scale | 固定 | t_main.py:52534 |
| wide box_w | 0.756w，≤954，≥280 | px×scale | 比例 + 双夹取 | t_main.py:52613–52614 |
| wide box_h | box_w×0.45 | 比例 | 固定 16:7.2 | t_main.py:52615 |
| wide 高度上限 | max(160, available_h−150) | px×scale | 视口高减常数 | t_main.py:52616 |
| wide y | panelY+max(22,(available_h−box_h−108)/2) | px×scale | 居中带下限 | t_main.py:52621 |
| meta_gap | 34 | px×scale | 封面→文本 | t_main.py:52624 |
| meta_block_h | 78 | px×scale | 三行文本块高 | t_main.py:52625 |
| meta 底留白 | 14 | px×scale | 固定 | t_main.py:52627 |
| meta_w | min(box_w, w−60) | px×scale | 左右各 30 | t_main.py:52631 |
| 标题→艺术家 | 32 | px×scale | 固定行距 | t_main.py:52635 |
| 艺术家→专辑 | 23 | px×scale | 固定行距 | t_main.py:52638 |
| 歌词列起点 | x+box+0.15w+10−100 | px | 四则混合，含 −100 硬扣 | t_main.py:52668–52669 |
| lyrics_margin | 24 | px×scale | 右边距 | t_main.py:52675 |
| 歌词右内缩 | 12 | px | 硬编码，不乘 scale | t_main.py:25327 |
| 同步歌词行距 | 10 | px×scale | get_text_wh+spacing | t_main.py:25241 |
| 侧栏歌词行距 | 6 | px×scale | 同上 | t_main.py:25223 |
| 滚轮一档 | 35 / 30 | px×scale | showcase / timed 各一套 | t_main.py:52661、25288 |
| 键盘歌词步进 | 35 | px×scale | ↑↓ | t_main.py:52743、52745 |
| 纯文本歌词滚动界 | 下 −text_h+100，上 70 | px×scale | 实测文本高 | t_main.py:52750–52751 |
| 无歌词列宽 | w−(x+box)−30 | px×scale | 右侧留 30 | t_main.py:52705 |
| 无歌词基线 y | h/2−60 | px×scale | 固定 | t_main.py:52712 |
| 艺术家→标题 | 48 | px×scale | 固定 | t_main.py:52718 |
| 可视器基线 | 50 | px×scale | 固定 | t_main.py:52783 |
| 可视器柱宽/步进 | 2 / 8 | px×scale | 空隙 6 | t_main.py:52822、52828 |
| 可视器纹理 | 322×100，y=200 | px×scale | 固定 | t_main.py:775–778 |
| 底栏 seek 起点 | 300（窄窗 250） | px×scale | w<600×scale | t_main.py:37511、37975 |
| seek 条尺寸 | w−300 × 15 | px×scale | | t_main.py:37512 |
| 音量条 | 135×14，右下 −210/−27 | px×scale | | t_main.py:37513、37521 |
| 底栏标题 y | seek_y+24 | px×scale | | t_main.py:38029 |

**派生规律**：只有三类来源——窗口比例（0.15/0.07/0.756/0.45/0.5）、"视口尺寸×系数+常数"混合（h×0.4+120、available_h−150）、纯常数×scale。**没有 spacing scale**：22/23/24/32/34/48/60/78/108 互不成倍数，也不落在 4 的网格上（23、34、78 都是奇数或 2 的倍数）。

# C. 配色

**令牌映射（无播放页专属背景键）**
| 用途 | 主题键 | 解析位置 | 默认值 |
|---|---|---|---|
| 播放页底色 | 无 → 回落 `side panel` | t_main.py:1812、2182–2183 | grey(18) = `#121212` |
| 普通歌词 | `lyrics text` → `lyrics` | t_themeload.py:103、383 | grey(245) = `#F5F5F5`（t_main.py:1858） |
| 当前行歌词 | `active lyric` → `active_lyric` | t_themeload.py:104、385 | `#FFD232`（255,210,50，t_main.py:1859） |
| 封面框底 | `playlist background` | t_main.py:52457 | Carbon `#1C1C1C`（28,28,28） |

主题文件实证：Carbon 全文 85 行**没有歌词键**，故 `#F5F5F5`/`#FFD232` 生效（Carbon.ttheme:1–85）。Lavender Light 有 `80,80,80 lyrics text`（:114）与 `180,140,255,255 active lyric`（:115）→ `#505050` / `#B48CFF`。Sunken 的 active lyric 为 `130,235,158`（:116）→ `#82EB9E`。

**播放页运行期派生色**
- 主文字 `t1 = grey(250)` = `#FAFAFA`（t_main.py:52543）；底色够亮时（`test_lumi(bg) < 0.7`，t_extra.py:679–681 的定义是 `1 − 加权亮度`）翻成 `grey(30)` = `#1E1E1E`（t_main.py:52554–52556），同时可视器强制 `(40,40,40,255)`（52557）。
- 按钮底/高亮：`rgb_add_hls(lyrics_panel_background, 0, 0.05/0.09, 0)`（t_main.py:52538–52539），即同色相加 5%/9% 亮度。
- 封面框阴影 `(60,60,60,135)`（t_main.py:52455）。
- 可视器无主题色时按播放时长漂移：`hsl(0.7 + min(0.15, bar/150) + total_playtime/300, …)`（t_main.py:52816–52817）——色相每 300 秒走 1.0 圈。

**前景透明度档位**：播放页正文只用三档——255（标题、歌词）、210（艺术家，t_main.py:52637）、160（专辑/年份，52643）。主题侧的档位是 5/6（playing / select highlight，Carbon.ttheme:33–34）、60（seek bg，:47）、100（mode off，:51）、130（buttons off，:39），播放页未复用这些低档位。

**背景：不是纯色，也不是渐变**
- 第一层是 alpha 255 的纯色底（t_main.py:52564、28900–28903）。**全仓播放页路径没有 gradient**（唯一的分段渐变 `draw_left_accent_gradient` t_main.py:31164 属 "Tauon v13" 关于框，31207 处调用）。
- 第二层是可选的全窗封面模糊。参数：`art_bg=True`、`art_bg_stronger=1`、`art_bg_opacity=10`、`art_bg_blur=9`、`art_bg_frosted=True`（t_prefs.py:232–236）。
- 模糊半径：frosted 时 `GaussianBlur(max(art_bg_blur, 60))` = **60 px**（t_main.py:28027）；非 frosted 且原图 <500px 时用 `art_bg_blur` = 9（28034）；MINI SLATE 用 160（28022）。
- 降饱和：`ImageEnhance.Color(im).enhance(0.7)` → 饱和度 ×0.7（t_main.py:28028）。
- 加噪：`Image.effect_noise(size, 10)` 生成 σ=10 灰度噪声，`ImageChops.add(im, grain, 1.0, −128)` 以 −128 偏移保亮度（t_main.py:28029–28031）。
- **暗化系数**：强度 3/2/其他 → `art_bg_opacity` 29/19/10（t_main.py:17051–17056）；面板 alpha `= max(120, 255 − round(opacity×2.5))` → **230 / 207 / 183**（17083）。默认档下封面只透出 `25/255 = 9.8%`。
- 叠加色层：另一条 overlay 路径把整张临时纹理按 `opacity = art_bg_opacity` 叠回，即 10/255 = 3.9%（t_main.py:29089–29093）。
- 元素层 alpha 115（t_main.py:17089），frosted 时 `vis_bg.a = 115`（17104）。
- 局部取色靠 64×40 缩略采样图（t_main.py:28040、28795、28839 用 0.17/0.5/0.83 九点平均）。

# D. 字体与排版层级

**字体文件：仓库里一个都没有。** `ls-tree -r --name-only` 过 `.ttf|.otf|.woff` 为空。字体完全来自系统 + Pango 描述串：`linux_font="Noto Sans, Noto Sans CJK JP, Arial,"`、`semibold` 追加 `Medium`、`bold` 追加 `Bold`、`condensed` 用 `Extra-Condensed`（t_prefs.py:94–98）。`prime_font` 直接把 `"家族名 9.6"` 塞进 `Pango.FontDescription`（t_draw.py:327–330）。

**字号是 pt×scale**（t_draw.py:328 `size * self.scale`），不是固定 px。`prime_fonts` 一次性注册约 60 个 handle（t_main.py:9466 起），每个 handle 是"家族×pt"的静态映射，例如 regular 14→20、bold 19→219、bold 20→220、semibold 12→316、regular 10→14（t_main.py:9484、9521、9522、9501、9477）。

**播放页实际用到的 handle 与层级**
| 角色 | handle | pt | 出处 |
|---|---|---|---|
| wide 标题 | 219 | bold 19 | t_main.py:52634 |
| wide 艺术家 | 316 | semibold 12 | t_main.py:52637 |
| wide 专辑/年份 | 14 | regular 10 | t_main.py:52643 |
| 无歌词·艺术家 | 20 | regular 14 | t_main.py:52717 |
| 无歌词·标题（长/中/短） | 220/217/213（窄窗）、220/219/216（宽窗） | bold 20/14/10、20/19/13 | t_main.py:52720–52733 |
| 同步歌词 | `lyric_font(20)` | bold 20 | t_main.py:25240 |
| 纯文本歌词 | `lyric_font(17)` | bold 17 | t_main.py:25104、52748 |
| 侧栏歌词 | `lyric_font(15)` | bold 15 | t_main.py:25222 |
| 歌词变体 chips | 211 | bold 8 | t_main.py:25499 |

**层级倍数**：wide 模式 19 : 12 : 10 = **1.58 : 1 : 0.83**；无歌词模式 20 : 14 = **1.43**；歌词 20 : 艺术家 12 = **1.67**。字重只有四档，靠换字体族实现，没有 weight 数值。

**行高不是倍数，是实测值**：`line_heights.append(line_h + spacing)`，其中 `line_h` 来自 `get_text_wh(line, font_size, allowed_width, True)`（t_main.py:25274–25275）。播放页 `spacing = 10×scale`（25241），侧栏 6×scale（25223）。所以换行数越多，实际行距越依赖字体度量，而非 `1.4em`。

**歌词字号设置与 UI 缩放正交**：`prime_font(family, max(5.0, size / scale + step), handle)`（t_main.py:9446）——先除掉 scale 再加用户 step（1 step = 1 pt），范围 −4..+9（t_main.py:25357–25358）。

# E. 布局方式与响应式

**不是断点重排体系，是单一标量缩放 + 若干内联阈值。** 缩放因子 `scale` 由 `window_w / logical_w`（x_scale 开启时）量化到 **0.05** 步进，并把 0.95/1.05 归 1.0、1.95/2.05 归 2.0 去吃抖动，下限 0.5（t_main.py:57605–57623）。scale 变化触发字体重prime、文本缓存清空、全部面板纹理重建（t_main.py:16947–16966）。

**播放页阈值表**
| 阈值 | 触发什么 | 出处 |
|---|---|---|
| 500×scale | 允许进入 wide_art | t_main.py:52525 |
| 900×scale | 非 wide 时**直接隐藏封面** | t_main.py:52527–52528 |
| h/w > 0.7 | 左边距 15% → 7% | t_main.py:52535–52536 |
| 700×scale | 无歌词标题切换两套字号档 | t_main.py:52720、52728 |
| 369（**原始 px，不乘 scale**） | 窗口高度不足则不出可视器 | t_main.py:52768 |
| 954 / 280 / 160 ×scale | wide 封面上限与两侧下限 | t_main.py:52613–52616 |
| 600×scale | 底栏 seek 起点 300→250；顶栏 100 | t_main.py:37975、17116 |
| 750×scale | 专辑模式隐藏播放列表 | t_main.py:17128 |
| 820×scale | 底栏标题显隐 | t_main.py:38016 |
| 900×scale | 模糊底图水平居中对齐（与封面同阈值） | t_main.py:29061 |

**缩放还是重排**：两者同时发生。宽度缩小 → `scale` 降档（全体等比缩小）；越过 900×scale → 封面整块消失、文字改居中（`x = w//2`，t_main.py:52708–52709）——这是**重排**而非缩小；越过 500×scale → wide 分支整体关掉。所以同一份代码里有三套互斥版式：wide / 常规左右分栏 / 无封面居中。

# F. 动画

- **封面模糊交叉淡入**：0 → 0.4 s，`fade = round(t/0.4×255)`（t_main.py:29024）；旧纹理延后到 `t > 0.55` 才 `destroy_texture`（t_main.py:29007–29011，注释说明是为了避免"动画落地那一帧释放大纹理"的卡顿）。淡出 1.0 → 1.4 s（t_main.py:29051–29054）。
- **颜色过渡量化为 8 档**：`step = int(t/0.4×8)`（t_main.py:29029、29046），采样色交叉也用同一 8 档（t_main.py:28819、28854）——目的是把整轨重绘压到 8 次。
- **颜色脉冲**：`ani_time = 0.15` 秒，`pro = time/ani_time` 直接线性（t_main.py:52868、52894、52906），无缓动函数。
- **唱片扫光**：`GLINT_TIME = 0.20` s、`GLINT_W = 15`、`GLINT_PEAK = 115`、`GLINT_SWAP = 0.40`（t_custom.py:1311–1314）；扫光进行到 40% 时才切换图标（t_custom.py:1800–1802）。
- **歌词回中**：5 秒无操作（t_main.py:25247）。
- **滚动惯性**：阻尼 0.95、固定步长 1/240 s、最大步长 0.05 s、最大速度 2100×scale、最小 8×scale（t_main.py:53889–53895）；平滑超时 0.5 s（54052）。
- **全程无缓动曲线**：`smoothstep` 只存在于 t_menu_disc.py:91（CD 菜单），播放页一律线性插值。

# G. 可借鉴 / 不可借鉴

**可借鉴（WinUI 3 / XAML / Composition 落地方式）**

1. **封面尺寸用"视口高×0.4+120"再被 `w/2` 夹取**（t_main.py:52522–52523）。借"随高度线性增长而非随宽度"这个取舍：高度变大时封面变大，宽度变宽时封面不变、把空间让给歌词。落地：`SizeChanged` 里算 `Math.Min(ActualWidth/2, ActualHeight*0.4 + 120*RasterizationScale)`，写进一个 attached behavior，绑定到 `Image.Width/Height`；不要用 `Viewbox`（会连内容一起缩放）。
2. **宽幅封面固定 0.45 比例 + 上限 954 + 下限 280/160**（t_main.py:52615–52616）。三向夹取让"极端窗口"永远有合法值。落地：`Grid` 里 `MaxWidth/MaxHeight` + 代码夹取；`AspectRatioLayout` 在 WinUI 3 不可用。Composition 无参与。
3. **当前行/非当前行歌词的硬对比度契约**：`ensure_distinct(separation=1.5, minimum=4.5)`，只动 lightness 保色相饱和度（t_extra.py:759–781；t_art_theme.py:745 直接调用）。落地：主题服务里实现 `EnsureDistinct(fg, otherFg, bg, sep, min)`，用 `Windows.UI.Color` 转 HSL 后扫 101 档（照抄 t_extra.py:750–756），配单测断言 `Contrast(fg,other) >= 1.5 && Contrast(fg,bg) >= 4.5`。XAML 本身不做这件事，必须自己写。
4. **字号设置与 DPI 缩放正交**：`size/scale + step`（t_main.py:9446）。WinUI 的 `FontSize` 已经是有效像素、随 DPI 缩放，所以用户"放大歌词 +2"就应当直接 `FontSize += 2`，**不要**再乘 `RasterizationScale`——Tauon 那个除法做的就是这件事。
5. **64×40 采样图 + 8 档量化**（t_main.py:28040、29029）。借"用极小采样图给文字算局部底色"：Composition 里用 `CompositionBackdropBrush`/`BlurEffect` 做底，另存一张 64×40 `WriteableBitmap` 当采样源，在 `EnsureContrast` 里用它的最近邻像素算局部对比度；8 档量化可直接写成 8 个 keyframe 的 `DiscreteColorKeyFrameAnimation`。
6. **标题按字符数分档而不是一律省略号**（t_main.py:52721–52733，三档 30/40 与 35/50）。落地：`TextBlock` + 代码量 `ActualWidth`，或直接照抄三档 `FontSize` 触发器。

**不可借鉴**

1. **`hole_punches` + `SDL_BLENDMODE_NONE` 挖洞**（t_main.py:52458、29080–29086）。这是"先画整张模糊图、再按封面矩形把它抠回透明"的立即模式技巧，为了不重复解码同一张图。WinUI 合成层没有"先画后挖"的等价物（`CompositionMaskBrush`/`GeometricClip` 的语义是裁剪而非挖洞），强行模拟会引入离屏层；正确做法是背景 `Image` 与前景 `Border` 分层。
2. **`ddt.text` 对 alpha≠255 的颜色先 `alpha_blend(colour, bg)` 再画**（t_draw.py:707–708）。这是给 cairo 子像素渲染打的补丁，代价是**每一处调用都必须传对背景色**（t_main.py:52559–52562 的注释专门说明传错会毁掉 alpha）。XAML 里 `Opacity`/`Color.A` 直接合成，抄这个约束只会让每个 `TextBlock` 都背上一个"我知道我背后是什么"的负担。
3. **0.05 量化 + 0.95/1.05 去抖**（t_main.py:57607–57618）。那是"用户手动输入缩放倍率"时代的产物；WinUI 有 DPI 自动缩放，抄过来只会让 100%/150% 切换时字体跳档。
4. **播放页没有独立主题键，直接继承 `side panel`**（t_main.py:1812、2182–2183），再靠运行时 `rgb_add_hls` 派生（52538–52539）。这是历史债：换主题时播放页无法单独调色，派生色也无法在设计器里预览、无法静态断言。**这是最不该学的一条**——WinUI 里应给 NowPlaying 页独立 `ThemeResource`（`NowPlayingBackgroundBrush`、`NowPlayingTitleBrush`、`NowPlayingLyricActiveBrush` 等），否则将来想给播放页单独上 Mica/Acrylic 底色时无处挂。
5. **`369` 这种不乘 scale 的魔数**（t_main.py:52768）。在 2× 缩放屏上它等于 184.5 逻辑像素，与旁边全乘 scale 的常量不同源，属于可复现的 bug 源。

# H. 引用索引

| 引用 | 是什么 |
|---|---|
| src/tauon/t_modules/t_main.py:764–767 | `bottom_panel_height()`：底栏高 51 或 FeuxBar.PANEL_H=66，乘 scale |
| src/tauon/t_modules/t_main.py:775–778 | `spec4` 可视器纹理 322×100×scale，y=200×scale |
| src/tauon/t_modules/t_main.py:783–784 | `panelBY`、`panelY = round(30*scale)` |
| src/tauon/t_modules/t_main.py:1533–1538 | `class Fonts`，`tabs=211`、`panel_title=213` |
| src/tauon/t_modules/t_main.py:1759–1760 | `grey(v)` → `ColourRGBA(v,v,v,255)` |
| src/tauon/t_modules/t_main.py:1812、2182–2183 | 播放页底色无独立键，回落到 `side_panel_background` |
| src/tauon/t_modules/t_main.py:1858–1859 | 默认 `lyrics=#F5F5F5`、`active_lyric=#FFD232` |
| src/tauon/t_modules/t_main.py:1930–1947 | `art_bg_panel_colours`(8) / `art_bg_element_colours`(6) |
| src/tauon/t_modules/t_main.py:52611–52649 | wide_art 分支：0.756/954/280/0.45/160 夹取、元数据三行、`return` |
| src/tauon/t_modules/t_main.py:52515–52564 | `Showcase.render` 入口、`box`、阈值 500/900/0.7、派生色、整块底色 |
| src/tauon/t_modules/t_main.py:52432–52460 | `draw_showcase_art_box`：2px 阴影、本体、hole_punches、封面 |
| src/tauon/t_modules/t_main.py:52464–52475 | milky 可视器与点击 cycle_offset |
| src/tauon/t_modules/t_main.py:52659–52676 | 滚轮 35×scale、`gcx` 公式、`lyrics_margin=24`、`lyrics_rect` |
| src/tauon/t_modules/t_main.py:52698–52703 | 同步歌词分支：`w`/`h`/`switcher.begin`/`timed_lyrics_ren.render` |
| src/tauon/t_modules/t_main.py:52704–52735 | 无歌词居中：列宽、`w//2`、`h/2−60`、字号三档、`render_vis_at` |
| src/tauon/t_modules/t_main.py:52736–52759 | 纯文本歌词：起点、35×scale 键盘、夹取、`lyric_font(17)` |
| src/tauon/t_modules/t_main.py:52764–52772 | `render_vis_at`：369 高度阈值、延迟顶层 |
| src/tauon/t_modules/t_main.py:52783–52828 | 可视器：基线 50、衰减 0.1、`pow(...,1.5)`、hsl 漂移、柱宽 2/步进 8 |
| src/tauon/t_modules/t_main.py:52868–52906 | `ColourPulse2`：0.15 s 线性颜色过渡 |
| src/tauon/t_modules/t_main.py:68906–68907 | 可视器顶层绘制 |
| src/tauon/t_modules/t_main.py:66096–66110 | 清屏 → 模糊底最先绘制 |
| src/tauon/t_modules/t_main.py:66990、67060、68400、68787 | 顶栏 / 底栏 / view_box / 整帧 blit 的 z 序 |
| src/tauon/t_modules/t_main.py:17051–17104 | `art_bg_opacity` 29/19/10；`panel_alpha=max(120,255−round(op×2.5))`；元素 115 |
| src/tauon/t_modules/t_main.py:17116–17139 | 顶栏 100/30、750×scale 隐藏列表、艺术家面板 320/200/150 |
| src/tauon/t_modules/t_main.py:28022–28040 | 模糊：160 / `max(blur,60)` / ×0.7 饱和 / σ=10 噪声 / 64×40 采样 |
| src/tauon/t_modules/t_main.py:28795–28823 | `sample_background`：采样图局部取色，0.4 s 内交叉 |
| src/tauon/t_modules/t_main.py:28839、28854 | 九点平均；强度 8 档量化 |
| src/tauon/t_modules/t_main.py:28895–29094 | `StyleOverlay.display`：0.4 s 淡入、0.55 s 释放、1.0–1.4 s 淡出、900×scale、opacity 叠回 |
| src/tauon/t_modules/t_main.py:9436–9448 | `lyric_font`：handle 编码、`size/scale + step` |
| src/tauon/t_modules/t_main.py:9466–9531 | `prime_fonts`：regular/semibold/bold/condensed 全量 pt→handle |
| src/tauon/t_modules/t_main.py:25357–25358 | 歌词字号范围 −4..+9 |
| src/tauon/t_modules/t_main.py:25094–25104 | `LyricsRen.render`：align 4/5、`lyric_font(17)`、`w−12` |
| src/tauon/t_modules/t_main.py:25219–25244 | 侧栏 vs 播放页：`lyric_font(15)/6` 与 `lyric_font(20)/10`、`y_center` |
| src/tauon/t_modules/t_main.py:25247–25253 | 5 秒回中、teleport_line |
| src/tauon/t_modules/t_main.py:25270–25334 | 行高实测累加、跳行对齐、30×scale 滚轮、边界夹取、`possible_y`、`allowed_width−12` |
| src/tauon/t_modules/t_main.py:25499–25606 | `LyricSwitcher`：font 211、pad 7/seg_h 18/gap 3/margin 8、alpha 档 70/55/18/110/75/160 |
| src/tauon/t_modules/t_main.py:37511–37521、37975、38016–38017 | 底栏 seek 300/250、音量条、820×scale 标题、+24 |
| src/tauon/t_modules/t_main.py:53870–53896、54052 | 滚动物理常量：阻尼 0.95、1/240、2100/8、超时 0.5 |
| src/tauon/t_modules/t_main.py:57605–57623 | `auto_scale`：0.05 量化、0.95/1.05/1.95/2.05 归并、下限 0.5 |
| src/tauon/t_modules/t_main.py:17868–17905 | `enter_combo` / `enter_showcase_view` |
| src/tauon/t_modules/t_main.py:62477、66519、66532 | `Showcase` 实例化与两处调用 |
| src/tauon/t_modules/t_custom.py:1288–1316 | `PANEL_H=66`、`POD1_W=264`、`POD1_MAX_W=520`、`ART=56`、`PAD=5`、`GLINT_TIME=0.20`、`GLINT_W=15`、`GLINT_PEAK=115` |
| src/tauon/t_modules/t_custom.py:1376–1398 | `_s()` 乘 scale、`_art_size`、`_text_x` |
| src/tauon/t_modules/t_custom.py:1400–1458 | `_backdrop`/`_tint`/`_fg`/`_step`：局部底色 + 对比度校正 |
| src/tauon/t_modules/t_custom.py:1501–1540 | Feux 底栏分栏：`show_right = w > pod3_w+430`、`room`、hairline |
| src/tauon/t_modules/t_custom.py:1629–1709 | `_draw_now_playing`：PAD 边距、圆角贴图、心形阈值 150、`text_w<24` 早退、4.5/2.6 对比度、font 213/12 |
| src/tauon/t_modules/t_custom.py:1776–1806 | 播放圆盘：`_mix(backdrop, ink, 0.75/0.88)`、扫光 40% 处换图标 |
| src/tauon/t_modules/t_custom.py:2037–2067 | `_draw_glint`：逐行分片、`GLINT_W×scale/2`、白色光带 |
| src/tauon/t_modules/t_draw.py:327–330 | `prime_font`：`"家族 字号"` 描述串 + 清空 text_wh_cache |
| src/tauon/t_modules/t_draw.py:684–708 | `text()`：`location[2]` 4/5 走 wrap，alpha≠255 先 `alpha_blend(colour,bg)` |
| src/tauon/t_modules/t_extra.py:679–681 | `test_lumi` = `1 − 加权亮度` |
| src/tauon/t_modules/t_extra.py:750–781 | `_lightness_variants` 101 档 + `ensure_distinct(1.5, 4.5, 3.0)` |
| src/tauon/t_modules/t_themeload.py:103–104、383–385 | `lyrics text`→`lyrics`、`active lyric`→`active_lyric` |
| src/tauon/t_modules/t_prefs.py:94–98 | 五个 Pango 字体族串 |
| src/tauon/t_modules/t_prefs.py:232–236 | `art_bg / stronger=1 / opacity=10 / blur=9 / frosted=True` |
| src/tauon/t_modules/t_art_theme.py:125–148 | `_readable_tint`：0.88/0.14 起、0.012 步进、10/64 次迭代 |
| src/tauon/t_modules/t_art_theme.py:674–745、780、823–824 | 封面取色生成主题：`lyrics_surface` 派生、`ensure_distinct`、角色映射 |
| src/tauon/theme/Carbon.ttheme:8–9、20–24、33–34、39、47、51 | 侧栏 15,15,15 / 底栏 92,75,185 / playing 245 / highlight 5,6 / 130 / 60 / 100 |
| src/tauon/theme/Lavender Light.ttheme:114–115 | `80,80,80 lyrics text`、`180,140,255,255 active lyric` |
| src/tauon/theme/Sunken.ttheme:116 | `130,235,158,255 active lyric` |
