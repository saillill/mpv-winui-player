# feishin「正在播放」视觉/排版拆解（供 WinUI 3 播放器参考）

源：`jeffvli/feishin` @ `9182c91`（branch `development`），本地浅克隆 + `git show HEAD:<path>` 读取，未 checkout。

**范围校正**：`src/renderer/features/now-playing/routes/now-playing-route.tsx`（全文 25 行）里**没有**封面或英雄区，它只是 `<AnimatedPage>` 包着 `<PlayQueueListControls>` + `<PlayQueue listKey={ItemListKey.QUEUE_SONG}>`（:14-23），即一个纯队列列表页。真正的沉浸式「正在播放」屏是 `features/player/components/full-screen-player.tsx` + `full-screen-player.module.css`，由 `layouts/default-layout/full-screen-overlay.tsx:9-12` 的 `<AnimatePresence>` 挂在布局之上。下文如无特别说明，均指这一套文件。

## A. 页面结构

**机制是 flex + 绝对定位，不是 Grid**——类名叫 `grid-container`，实现里一行 grid 都没有。

```css
/* full-screen-player.module.css:1-7 */
.container { position:absolute; inset:0; z-index:200; display:flex; justify-content:center; isolation:isolate; }
/* :24-29 */
.responsive-container { position:relative; z-index:1; width:100%; max-width:2560px; margin:2rem 0; }
/* :36-40 在流内的左列 */
.image-column { position:relative; width:50%; height:100%; transition:width .5s ease-out; }
/* full-screen-player-queue.module.css:47-58 绝对覆盖的右列 */
.grid-container { position:absolute; top:0; right:0; width:50%; height:100%; padding:1rem;
  overflow:hidden; transform:translateX(0%); transition:transform .5s ease-out; }
```

- 分区：①背景层（`.background-image`, z-index:-2；`.background-image-overlay`, z-index:-1）②左侧封面+元数据列（在流内，50%）③右侧面板列（绝对定位覆盖右半，50%，`translateX(100%)` 收起，:81-82）④两张悬浮控件条（`pos="absolute"`，z-index:2）。`isolation:isolate`（:7）把整套 z-index 关在自己的堆叠上下文里，压在应用壳之上。
- **吃弹性空间的是 `.image-column`**：它是 `.responsive-container` 里唯一在流的子元素，右侧面板是 `position:absolute` 不占位；内部又靠 `Flex direction="column" justify="center"`（`full-screen-player-image.tsx:257-265`）把余量摊到上下。窗口变宽时光靠 `.image-column-full{width:100%}`（:49-52）切到全宽。
- 应用壳才是 Grid：`default-layout.module.css:3-8` → `grid-template-areas:'window-bar' 'main-content' 'player'` / `grid-template-rows:0 calc(100dvh - 90px) 90px`（先写 `100vh` 再写 `100dvh` 做降级）；Windows/macOS 标题栏为 `30px calc(100dvh - 120px) 90px`（:16-22）。**播放条高度硬编码 90px**，是全局唯一的高度常量。
- 侧栏列：`main-content.module.css:15-29` → 收起 `80px 1fr`，展开 `var(--sidebar-width) 1fr`，右栏 `var(--sidebar-width) 1fr var(--right-sidebar-width)`。
- 播放条本身是三等分 Grid：`playerbar.module.css:7-15` → `grid-template-columns:minmax(0,1fr) minmax(0,1fr) minmax(0,1fr); gap:1rem`，窄屏 `minmax(0,0.5fr) minmax(0,1fr) minmax(0,0.5fr)`。

## B. 视觉层级

**最大元素是封面**，尺寸由弹性盒推导（见 F），10 个百分点一个档。按 `coverArtSize=75`（默认，`store/full-screen-player.store.ts:44`）推演 1920×1080：列高 1080−64（`margin:2rem 0`）= 1016，减 flex `p="1rem"` 共 32 → 984，×0.75 ≈ **738px 边长的正方形**，约占视口高 68%；圆角 5px，投影 `drop-shadow(rgb(0 0 0/35%) 0 5px 15px)`（`full-screen-player-image.module.css:1-7`）。

一共 **4 个强调层级**，降级是「先砍字号，再换色令牌，最后压透明度」三连：

| 级 | 元素 | 字号/字重 | 颜色 | 引用 |
|---|---|---|---|---|
| T1 | 曲名 | 28px / 900 / lh 1.2 | `foreground` | `metadata.tsx:139-142`、`mantine-theme.tsx:67` |
| T2 | 艺人、专辑 | 18px / 400 | `foreground` | `metadata.tsx:157`、`:194-203` |
| T3 | 规格徽章、队列分组名 | 13px / 500 与 13px / 600 + 大写 + 0.06em | `foreground`（徽章底 `surface`） | `badge.module.css:13-18`、`play-queue.tsx:178-184`、`play-queue.module.css:15,22` |
| T4 | 播放条副行、最小信息 | 13px / 11px | `foreground-muted` | `left-controls.tsx:225`、`text.module.css:7-9` |

- 字号落差 28→18 是 **−36%**，18→13 再 **−28%**；4 步走完，没有第 5 步。
- 颜色降级不靠 alpha，靠两套实色：暗色 `foreground rgb(225,225,225)` → `foreground-muted rgb(150,150,150)`（`themes/default.ts:25-26`，Δ 值 −33%），亮色 `rgb(25,25,25)` → `rgb(80,80,80)`（`default-light.ts:17-18`），两套都是**向背景方向移动**而非变透明。
- **最强的一次降级在歌词**：非活动行 `opacity: var(--lyric-opacity)` = **0.2**、`transform: scale(var(--lyric-scale))` = **0.95**，活动行强制 `1 / 1`，过渡 `.6s cubic-bezier(0.16,1,0.3,1)`（`lyric-line.module.css:1-22`；默认值 `settings.store.ts:2072,2075`）。5 倍透明度差 + 5% 缩放，是整页唯一的「焦点开关」。
- 控件条整体 **0.2 → 1**（`full-screen-player.module.css:13-21`，`transition: opacity .2s ease`），空闲时近乎隐形，鼠标进入才显形。
- 两处坏死代码：`--theme-fullscreen-player-text-shadow: black 0px 0px 10px`（`global.css:265`）定义了却全仓无人引用；`h1{font-size:3.5vh}`（`shared-full-screen-player-metadata.module.css:15-17`、`full-screen-player-image.module.css:37-39`）也是死规则——`Text` 渲染成 `div`（`text.tsx:55`），选择器打不中。

## C. 间距

**有令牌，而且真在用；但同一屏里两套写法并存**（Mantine 语义名 + 字面 rem），视觉步长仍全部落在 4px 网格上。

```tsx
// mantine-theme.tsx:127-137 —— 8 档，基准 4px
spacing: { '0':0, xs:4, sm:8, md:12, lg:16, xl:24, '2xl':32, '3xl':36, '4xl':40 }
```
别名在 `global.css:282-289` 暴露为 `--theme-spacing-*`。注意 36 / 40 打断 8px 倍增，所以是「4px 网格」而不是标准 8px 阶梯。

正在播放屏上实际用到的值：

| 位置 | 值 | 折合 | 写法 | 引用 |
|---|---|---|---|---|
| 右面板内边距 | `1rem` | 16px | 字面 | `full-screen-player-queue.module.css:55` |
| 外层上下留白 | `2rem` | 32px | 字面 | `full-screen-player.module.css:29` |
| 竖屏容器 | `2rem 2rem 1rem` | 32/32/16 | 字面 | `:10` |
| 封面区 flex 内边距 | `p="1rem"` | 16px | 字面 | `full-screen-player-image.tsx:263` |
| 封面→元数据 | `marginBottom:'2rem'` | 32px | 字面 | `:270` |
| 元数据栈 | `gap="md"` | 12px | 令牌 | `metadata.tsx:117` |
| 徽章组 | `mt="sm"` | 8px | 令牌 | `metadata.tsx:208` |
| 角标内边距 | `xs sm` | 4/8px | 令牌 | `badge.module.css:14` |
| 悬浮控件条 | `p="0.5rem"` + `gap="sm"`/`"xs"` | 8 + 8/4 | 混合 | `full-screen-player.tsx:347-348`、`queue.tsx:117-118` |
| 播放条左区 | `padding-left:1rem`、缩略图 60×60 | 16px | 字面 | `left-controls.module.css:6,28-31,98` |
| 移动播放条 | `0.5rem 1rem`、gap = `--theme-spacing-sm` | 8/16、8 | 混合 | `mobile-playerbar.module.css:4-8` |
| 歌词行 | `padding:0 1rem`，行距 = `settings.gap` | 0/16，**24px 可调** | 字面/用户数值 | `lyric-line.module.css:2`、`settings.store.ts:2071` |

结论：视觉节奏确实整齐（16 / 12 / 8 / 4 四档占满全屏），但**歌词行距是用户可调的裸像素（默认 24）**，唯一不在这套阶梯上的间距。令牌接入程度不齐：`play-queue`、`left-controls`、徽章、移动播放条走 `var(--theme-spacing-*)`，而全屏播放器那三个 CSS（`full-screen-player` / `-image` / `-queue`）里一次都没用，全是字面 `1rem`/`2rem`/`0.5rem`——同一个 16px 在两个文件里由两种写法表达。

## D. 配色

**两层结构：32 套静态主题配置 + 运行时注入的 CSS 变量；亮暗是两套完整令牌，不是一套加 alpha。**

- 32 套主题 `app-theme.ts:40-73`，`getAppTheme` 把每套 merge 到 `defaultTheme` 之上（:89-99）。
- 基准暗色盘 `themes/default.ts:21-35`：`background rgb(12,12,12)`、`background-alternate rgb(8,8,8)`、`surface rgb(20,20,20)`、`foreground rgb(225,225,225)`、`foreground-muted rgb(150,150,150)`、`primary rgb(53,116,252)`。亮色是另一份完整值（`default-light.ts:13-27`）。
- 注入：`use-app-theme.ts:241-282` 把 `app`/`colors` 拼成 `:root{--theme-*; --theme-colors-*}` 塞进 `<style id="theme-variables">`，同时 `document.documentElement.setAttribute('data-theme', …)`。
- 只有边线/行动态用了 alpha，且亮暗各写一遍：`global.css:330-340` → 亮 `rgb(0 0 0/5%|3%|6%)`，暗 `rgba(255 255 255/10%|3%|6%)`。
- 跟随系统：`matchMedia('(prefers-color-scheme: dark)')`（`use-app-theme.ts:63,97-99`）在 `themeDark`/`themeLight` 之间切换整套主题。
- **封面取色参与渲染，但只在背景层**：`useFastAverageColor({algorithm:'dominant', src, srcLoaded:true})`（`full-screen-player.tsx:283-287`）→ 结果直接作为 framer-motion 动画的 `backgroundColor` 写到容器上（`containerVariants`，:237-257），**不落成 CSS 变量、不参与任何文字/边框/强调色**。技术上就是 canvas 采样（`fast-average-color` 库，`:20-28` 传 `mode:'speed'` 与一组忽略色），不是 `backdrop-filter`、也不是 `color-mix`。
- 权重：整块底衬（1.0），随后被**固定黑罩**压暗，`alpha = min(1, max(0, opacity/120))`，默认 `opacity:25` → **0.208**（`full-screen-player.tsx:219-232`，注释明写「除以 120 而非 100，避免最大档彻底变黑」；默认值 `store:49`）。
- 背景四层合成：`cover 取色底` → `.background-image{background-size:cover;z-index:-2}` → `.background-image-overlay{background:var(--theme-overlay-header); backdrop-filter:blur(6rem)}`（`full-screen-player.module.css:61-82`，`--image-blur = (dynamicImageBlur ?? 0)+'rem'`，默认 6 = 96px，`store:46`）→ `overlay-header = linear-gradient(transparent 0%, rgb(0 0 0/85%) 100%), noise`（`themes/default.ts:6-7`）→ 内容。噪点是 base64 SVG `feTurbulence fractalNoise baseFrequency .75`，`opacity:.05`（`global.css:264`）。
- 面板透明化：把 ag-grid 的 `--ag-background-color` 等强改为 `rgb(0 0 0/0%)`、行悬停 10%（`full-screen-player-queue.module.css:14-29`），让背景色透上来。
- 玻璃感是主题级可选：`glassy_overrides.css:2-5` 才额外加 `backdrop-filter:blur(2rem)` + `rgb(0 0 0/40%)`。

## E. 字体

**单一来源：`src/renderer/themes/mantine-theme.tsx`**（字号、行高、标题、字族都在这一处）；字族具体值由 `use-app-theme.ts:112-158` 运行时写进 `--theme-content-font-family`；`@font-face` 在 `global.css:122-261`。

- 字号阶梯（:64-74），rem 后按 16px 根字号折回 px：**11 / 13 / 14 / 16 / 18 / 20 / 24 / 28 / 32**。相邻比 1.18、1.08、1.14、1.125、1.11、1.20、1.167、1.143——**不规则，是应用级刻度，不是模块化音阶**。
- 行高（:101-107）给的是**绝对像素**不是无单位比：14 / 16 / 18 / 20 / 24（配 xs…xl）。
- 标题（:76-99）：h1 36/900/lh44、h2 30/900/lh38、h3 24/900/lh32、h4 20/900/lh30 —— 900 是全局标题字重。
- 字族：`fontFamily:'var(--theme-content-font-family)'`（:63）→ 解析为 `Inter, "Noto Sans JP", "Noto Sans Hebrew", sans-serif`（`use-app-theme.ts:152-158`；默认 `builtIn:'Inter'`，`settings.store.ts:1329`）。Inter 是可变字重 `font-weight:100 1000`（`global.css:128-133`）；日文/希伯来文用 `unicode-range` 分片回退（:183-261）。根字号 `16px` 由令牌给出（`themes/default.ts:10`），作用于 `html,body`（`global.css:28-29`）——**改主题根字号会整体缩放全站**。
- 全局细节：`font-variant-numeric: tabular-nums`（`global.css:30`，时间码不跳动）、`-webkit-font-smoothing: antialiased`（:13-14）。
- 落到界面：标题 28/900/lh1.2；艺人专辑 18/继承字重；分组名 13/600 + `text-transform:uppercase` + `letter-spacing:0.06em`（`play-queue.module.css:15,22`）；徽章 13/500；播放条曲名 14/500、副行 13/400 muted；歌词 24/600/lh1.2（`settings.store.ts:2068`）；歌词内嵌罗马音 `0.8em/600`、翻译 `0.85em/500`（`karaoke-lyric-line.module.css:38-54`）；注音 `0.55em/500/lh1`、和声 `0.675em/400`（`karaoke-animation.css:60-63,160-165`）。

## F. 布局方式与响应式

**窄/矮时先塌的顺序：元数据 → 列方向 → 面板位置。触发条件是「高度」和「朝向」，不是宽度。**

- `@media screen and (height < 640px)`：整块元数据 `display:none`（`full-screen-player-image.module.css:43-49`）——**矮屏先砍文字，保住封面**，这是全篇最反直觉的一条。
- `@media screen and (orientation: portrait)`（`full-screen-player.module.css:9,31,42,54`；`queue:60,84`）：容器加 `padding:2rem 2rem 1rem`；外框 `margin-top:0`；`.image-column` 由 `50% 宽 / 100% 高` 切成 `100% 宽 / 50% 高`；右面板由「右侧半屏」改为「下方半屏」，收起方向 `translateX(100%)` 改 `translateY(100%)`。
- 播放条按宽度：`(width < 768px)` 列比变 `0.5fr/1fr/0.5fr`（`playerbar.module.css:13-15`）；同断点隐藏滑块数值并把 gap 归零（`center-controls.module.css:13-21`）；`(width < 640px)` 隐藏 60px 缩略图（`left-controls.module.css:100-104`）；整壳换移动版靠 `useMediaQuery('(max-width: 768px)')`（`hooks/use-is-mobile.ts:4`）。
- Mantine 断点（36/48/62/75/88/120/160em，`mantine-theme.tsx:38-46`，`postcss.config.cjs:5-13`）在播放器里**一次都没用**，用的是裸 640 / 768。
- **封面尺寸是推导的**，公式：父级 `Flex h="100%" p="1rem"`（`full-screen-player-image.tsx:257-265`）+ `.image-container{height:100%; aspect-ratio:1/1; max-width:100%}`（`module.css:13-21`）+ 内联 `maxHeight: coverArtSize + '%'`（:271，默认 75）：
  `边长 = min(列宽 − 32, (0.75 × 列高) − 32)`，`aspect-ratio:1/1` 保证永远正方。**不含 vh/vw**，所以它跟的是父盒子而不是视口。
- 元数据列宽是**反测量**出来的：`getBoundingClientRect().width` 监听 `resize` 与 `[titleDisplayType, titleLineCount, coverArtSize]`（`full-screen-player-image.tsx:191-214`），传成 `maw`（`metadata.tsx:104-110`：竖屏 `90%`，测得 <300px 退 `80%`，否则 `${width}px`）。等于手写了一个容器查询。
- 仓库里**确实有容器查询**（8 个 `container-type:inline-size`、25+ 条 `@container`，如 `expanded-album-list-item.module.css:139,143,147` 用 640/768/1200px），但这套播放器一个都没用——库里页面用 `@container`，播放屏用 `orientation` + `height`，是两种策略并存。

## G. 可借鉴 / 不可借鉴

**可借鉴（与平台无关）**

1. **50/50 → 竖屏上下 50/50 的单属性切换**：只改 `width/height` 两个值，`.5s ease-out`；放大的方向才用回弹 `cubic-bezier(0.34,1.38,0.64,1)`（`full-screen-player.module.css:40,45,52,57`）。理由：一次布局变更，子元素内容零重排。
2. **4 级文字阶梯就够**：28/900 → 18/400 → 13/600 大写+.06em → 13/400 muted。层级靠「字号 + 字重 + 大小写」三通道，所以调色板不必再加颜色。
3. **单一主色底衬 + 固定黑罩**，而不是给每个元素染色：一次采样，文字对比度永不受封面影响（0.208 固定，`full-screen-player.tsx:225`）。
4. **封面按百分比封顶 + 正方比例**（`coverArtSize=75`），分辨率无关，没有魔法像素。
5. **用 mask 渐变吃掉滚动切口**：队列 5%、歌词 15%（`queue.module.css:32-40`、`lyrics.module.css:65-71`），比加阴影便宜。
6. **非活动歌词 0.2 + 0.95 缩放 + .6s 缓动**做焦点，比变色更稳（深浅主题都不用另配一套色）。
7. 控件条 0.2 常显、hover 到 1（.2s），视觉噪音极低。
8. 4px 网格 + 全屏只用 4 个间距档（16/12/8/4）。

**不可借鉴 / 移植代价**

- `backdrop-filter: blur(6rem)` + 85% 渐变 + SVG 噪点三层合成 → WinUI 3 **没有元素级背景模糊**。只能：窗口级 `MicaBackdrop`/`DesktopAcrylicBackdrop`，或 `Microsoft.UI.Composition` 的 `BlurEffect` + `EffectBrush` 做一张模糊位图；噪点得把 SVG 栅格化成平铺 `ImageBrush`。注意 Mica/Acrylic 采的是桌面壁纸，**不是封面**——要「模糊封面」必须自己把封面预先模糊成 `WriteableBitmap` 再铺。
- `:root` 注入 CSS 变量 + 继承 → 换 `ResourceDictionary` + `{ThemeResource}`；运行时换主题靠替换 `MergedDictionaries`。坑：WinUI 的 ThemeResource 在元素加载时解析，**每首歌变化的主色不能挂在资源键上**，要走 `{x:Bind}` 绑 ViewModel 属性。
- `mask-image: linear-gradient(...)` → Composition `LinearGradientBrush` 作 `OpacityMask`（或一个渐变矩形遮盖，但盖不住 Mica）。
- `background-clip:text` 的卡拉 OK 扫色 → WinUI 无此能力。等价实现：两个字块叠在同一 `Grid` 单元格（对应 CSS 的 `inline-grid` + 双 `grid-area:1/1`，`karaoke-animation.css:41-44,85-88`），上层用 `CompositionClip`/`MaskBrush` 按进度改宽度或渐变 offset。
- `@property` 注册数值 + `transition` 动画（`karaoke-animation.css:2-12,124-138`）→ `DoubleAnimation` / Composition `ScalarKeyFrameAnimation`。暂停用 `transition-duration:100000000s` 的骚操作（:140-146）**不要照搬**，WinUI 直接 `Pause` 动画即可。
- `@media (orientation: portrait)` → 没有对应 `AdaptiveTrigger`，必须 `SizeChanged` 里比较 `ActualWidth < ActualHeight` 再 `VisualStateManager.GoToState`。
- `@media (height < 640px)` → `AdaptiveTrigger MinWindowHeight="640"`，这条能干净映射。
- `useMediaQuery('(max-width:768px)')` 换壳 → `AdaptiveTrigger MinWindowWidth="768"`；但 WinUI 的 effective pixel 受 DPI 影响，150%/200% 缩放下要实测，别直接抄 768。
- `getBoundingClientRect()` 量宽回填 → WinUI 用 `Grid` 星号列 / `MaxWidth` + `HorizontalAlignment=Stretch` 就能表达，**不要移植这个 JS 回环**；它存在只是因为 CSS 里「跟随兄弟宽度」很贵。
- 别抄的瑕疵：`playerbar.module.css:2` 的 `width:100vw`（有滚动条时溢出）；`h1{font-size:3.5vh}` 死规则；`--theme-colors-background-transparent` 在 `full-screen-player.tsx:351`、`full-screen-visualizer.module.css:23`、`mobile-fullscreen-player-header.tsx:15` 三处被引用，但主题契约（`app-theme-types.ts:58-72`）和 32 套主题里**都没有定义**（全仓 grep 只有这 3 处使用、无定义），实际取值无效；`100vh` 紧接 `100dvh` 的双写降级在 WinUI 里不需要。

## H. 引用清单

| 结论 | 引用 |
|---|---|
| now-playing 路由无封面，仅队列列表 | `features/now-playing/routes/now-playing-route.tsx:14-23` |
| 沉浸屏挂载点 | `layouts/default-layout/full-screen-overlay.tsx:9-12` |
| 全屏层绝对定位 + flex 居中 + isolate | `features/player/components/full-screen-player.module.css:1-22` |
| 外框 max-width 2560、margin 2rem | 同上 `:24-34` |
| 左列 50%、右上绝对覆盖 50% | 同上 `:36-47`；`full-screen-player-queue.module.css:47-79` |
| 收起 translateX/Y(100%) | `full-screen-player-queue.module.css:81-87` |
| 应用壳 Grid 与 90px 播放条 | `layouts/default-layout.module.css:1-23` |
| 侧栏列宽三态 | `layouts/default-layout/main-content.module.css:15-29` |
| 播放条三等分 Grid | `features/player/components/playerbar.module.css:7-15` |
| 标题 28/900/lh1.2 + line-clamp | `features/player/components/shared-full-screen-player-metadata.tsx:139-154` |
| 艺人/专辑 18px | 同上 `:157`、`:194-203` |
| 元数据宽度反测量 | 同上 `:104-110`；`full-screen-player-image.tsx:191-214` |
| 元数据栈 gap="md"、徽章组 mt="sm" | 同上 `:117`、`:208` |
| 封面盒 aspect-ratio 1/1 + 5px 圆角 + 投影 | `features/player/components/full-screen-player-image.module.css:1-21` |
| 封面 maxHeight = coverArtSize% | `full-screen-player-image.tsx:266-272` |
| 矮屏隐藏元数据（height<640） | `full-screen-player-image.module.css:43-49` |
| 徽章 4/8 内边距、500 字重 | `shared/components/badge/badge.module.css:13-18` |
| 队列分组名 13/600 + 大写 + .06em | `features/now-playing/components/play-queue.tsx:178-184`；`play-queue.module.css:15,22` |
| muted 用实色不用 alpha | `shared/themes/default.ts:25-26`；`default-light.ts:17-18`；`shared/components/text/text.module.css:7-9` |
| 歌词 0.2 / 0.95 / .6s | `features/lyrics/lyric-line.module.css:1-22`；`store/settings.store.ts:2072,2075` |
| 卡拉 OK 双层文字 + 渐变裁剪 | `features/lyrics/styles/karaoke-animation.css:41-44,85-109` |
| @property 数值动画与暂停 | 同上 `:2-12,124-146` |
| 歌词字阶 24/600/lh1.2、0.8em/0.85em | `store/settings.store.ts:2068`；`karaoke-lyric-line.module.css:38-54` |
| mask 渐隐 5% / 15% | `full-screen-player-queue.module.css:32-40`；`features/lyrics/lyrics.module.css:65-71` |
| 字号阶梯与行高、标题 900 | `renderer/themes/mantine-theme.tsx:64-107` |
| 间距令牌 4/8/12/16/24/32/36/40 | 同上 `:127-137`；别名 `shared/styles/global.css:282-289` |
| 字族解析与 @font-face | `themes/use-app-theme.ts:112-158`；`shared/styles/global.css:122-261` |
| 32 套主题与合并 | `shared/themes/app-theme.ts:40-73,89-99` |
| 主题注入为 CSS 变量 | `themes/use-app-theme.ts:241-282` |
| 亮暗两套令牌 mixin | `shared/styles/global.css:330-340` |
| 主题契约（13 colors / 13 app keys） | `shared/themes/app-theme-types.ts:42-76` |
| 封面主色采样（dominant） | `renderer/hooks/use-fast-average-color.tsx:20-28,82-97` |
| 主色作背景 + 0.208 黑罩 | `features/player/components/full-screen-player.tsx:219-232,237-257,283-287` |
| blur 6rem + overlay-header 合成 | `full-screen-player.module.css:61-82`；`themes/default.ts:6-7`；`global.css:264` |
| 播放器默认参数 75/6/25/1 | `store/full-screen-player.store.ts:44-52` |
| 响应式断点 640/768 与移动壳 | `full-screen-player.module.css:9,42`；`playerbar.module.css:13`；`center-controls.module.css:13-21`；`left-controls.module.css:100-104`；`hooks/use-is-mobile.ts:4` |
| Mantine 断点未被播放器采用 | `renderer/themes/mantine-theme.tsx:38-46`；`postcss.config.cjs:5-13` |
| 库页用容器查询（播放屏不用） | `features/albums/components/expanded-album-list-item.module.css:139-147`；`features/shared/components/animated-page.module.css:7` |
| 玻璃主题才叠 backdrop-filter | `shared/themes/glassy-dark/glassy_overrides.css:2-5` |
