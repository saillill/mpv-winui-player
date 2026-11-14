# Dopamine「正在播放」页 — 美术与排版拆解

**技术栈纠正**：`digimezzo/dopamine` 不是 C#/WPF。`package.json:22-27` 的 `keywords` 是 `["angular","electron","typescript","sass"]`，`main` 指向 `main.js`（`package.json:28`）；仓库根（`git ls-tree`）有 `angular.json`、`angular.webpack.js`、`electron-builder.config.js`、`postcss.config.js`。全仓 1272 文件，`.xaml` 计数 **0**。下文读的是 Angular 模板 + SCSS。

> 别名：`NP/` = `src/app/ui/components/now-playing/`　`CSS/` = `src/css/`　`APP/` = `src/app/`

## A. 页面结构

三层，**全 flex，没有一处 CSS Grid 参与骨架**。

```
.window-frame            CSS/window-frame.scss:1   flex column, padding-top:46px
├─ __titlebar            46px, position:fixed, z-index:1000              (:7-15)
└─ __content             max-height:calc(100vh - 46px), overflow-y:auto (:43-51)
   └─ .app-now-playing   position:absolute 四边:0, flex column, z-index:2
      ├─ __content       flex:1  ← 唯一吃弹性空间                         (:32)
      │  └─ 4 个子页互斥（*ngIf）
      └─ ...controls__container   position:relative
         ├─ __background          absolute bottom:0, height:80px
         ├─ canvas#...Visualizer  absolute, 300×30px
         └─ playback-pane         absolute bottom/left/right:0, z-index:4
```

```scss
/* NP/now-playing.component.scss:3-13, :30-36, :42-48, :50-59 */
.app-now-playing          { position:absolute; top:0;left:0;right:0;bottom:0; z-index:2;
                            display:flex; flex-direction:column; flex-grow:1; }
.app-now-playing__content { flex:1; width:100vw; height:100vh; padding-bottom:37px; }
__background              { position:absolute; bottom:0; width:100%; height:80px; z-index:0; }
canvas                    { left:50%; bottom:0; height:30px; width:300px; z-index:3;
                            transform:translateX(-50%); }
playback-pane             { position:absolute; bottom:0; left:0; right:0; z-index:4; }
```

- **4 个互斥子页**（`APP/services/now-playing-navigation/now-playing-page.ts:1-6`：`nothingPlaying=0, showcase=1, lyrics=2, artistInformation=3`）；`NP/now-playing.component.html:33-43` 每页写两遍 `*ngIf` + `[@enterLeftToRight]` / `[@enterRightToLeft]`（±50px 位移 + 350ms，`APP/ui/animations/animations.ts:4-16`、`constants.ts:42`）。
- **控制条是浮层不占流**：`bottom:0` 绝对定位，内容区靠 `padding-bottom:37px` 让位。控制条 `height:80px`（`NP/now-playing-playback-pane/now-playing-playback-pane.component.scss:3`），内三列**各 `width:33.33vw`**（`:21,30,39`，`flex-start/center/flex-end`）；左列 `la-tv / la-microphone / la-user` 切子页（`.html:14,20,26`，当前页挂 `accent-color-important`）。
- **唯一 Grid 是图层叠放**：`APP/ui/components/playback-cover-art/playback-cover-art.component.scss:1-11` = `grid-template-columns:1fr` + 子元素全 `grid-row-start:1; grid-column-start:1`，新旧封面交叉淡入。

## B. 视觉层级

```ts
// NP/now-playing-showcase/now-playing-showcase.component.ts:111-126
const availableWidth  = winW - 100;                                 // :117 horizontalMargin
const availableHeight = winH - (70 + 46);                           // :118 controls+titlebar
const meanSize    = Math.sqrt(availableWidth * availableHeight);    // :120
this.coverArtSize = meanSize / 3;                                   // :121 "Tweak divisor to taste"
this.largeFontSize = this.coverArtSize / 8;                         // :124
this.smallFontSize = this.largeFontSize / 1.5;                      // :125
```

默认窗口 **1000×650**（`main.ts:212-214`）实算 `√(900×534)=693.3` → **封面 231.1px / 曲名 28.9 / 艺人 19.3 / 专辑·年份 14.4**；1920×1080 → 封面 441.5 / 曲名 55.2。**字号是窗口尺寸的函数，不是字号阶梯的成员。**

强调只有 3 层：曲名 `coverArtSize/8`(28.9) → 艺人 `large/1.5`(19.3) → 专辑·年份 `small*0.75`(14.4)。

```html
<!-- APP/ui/components/playback-information/playback-information.component.html:3-21 -->
<div [ngClass]="largeFontClasses" [style.font-size.px]="largeFontSize" [style.line-height]="1.5">
<div [ngClass]="smallFontClasses" [style.font-size.px]="smallFontSize" [style.line-height]="1.5">
<div [ngClass]="smallFontClasses" [style.font-size.px]="smallFontSize * 0.75">
```

降级靠三件事，分工明确：

1. **换色不换 alpha**：`smallFontClasses` 挂 `secondary-text`（`.ts:133`）→ `color:var(--theme-secondary-text)`（`CSS/custom-classes.scss:113-115`），暗 `#7f7f7f` / 亮 `#838383`（`APP/services/appearance/themes/default-neutral-colors.ts:15,49`）；曲名保持 `--theme-primary-text`（`#fff`/`#000`，`:14,48`）。
2. **字重按字号阈值自动切**——最值得抄的一条：`if (this.largeFontSize >= 20) return 'thinner';`（`.ts:150-164`）= `font-weight:lighter !important`（`custom-classes.scss:165-167`），`@font-face` 里 `lighter` 落 `OpenSans-Light.ttf`（`font-weight:100`，`CSS/font-faces.scss:17-21`）。**≥20px 自动减重**做光学补偿；默认窗口下曲名 28.9 命中、艺人 19.3 不命中，正好卡在阈值两侧。
3. **opacity 只用于禁用态**：`.inactive{opacity:.4}` / `.more-inactive{opacity:.2}`（`custom-classes.scss:27-35`），不参与层级。

### showcase vs collection 内嵌控制条：演出态 vs 工作态

| | showcase | collection 内嵌 |
|---|---|---|
| 封面 | `coverArtSize` ≈231px（`..now-playing-showcase.component.html:4`） | 硬编码 `[size]="59"`（`APP/ui/components/collection/collection-playback-pane.component.html:7`） |
| 字号 | `coverArtSize/8` = 28.9px | `selectedFontSize` = 13px（同 `.html:15-16`） |
| 对齐 | `height=coverArtSize` + `justify-content:flex-end`（`.html:7`、`.scss:37-41`）→ **文字块底边与封面底边齐平** | 单行居中 |
| 装饰 | `-webkit-box-reflect` 倒影 + `drop-shadow(0 5px 8px rgba(0,0,0,.3))`（`.scss:30-35`） | 无 |
| 交互 | 点封面开 overlay，`scale(.15)→scale(1)` 400ms `cubic-bezier(.2,0,.2,1)`（`.ts:33-39`） | 点击回播放页 |

showcase 只有封面 + 信息两块，**无歌词无简介**；歌词、简介是平级独立子页，靠左下三个图标切换而非纵向堆叠——密度靠**切页**控，每屏只讲一件事。

**页面底色也是封面**：两层同位置 `background-image` 交替淡入（`.html:1-11`），`filter: blur(8px)` + `background-size:cover`（`.scss:15-28`），暗 `opacity .05` / 亮 `.15`（`NP/now-playing.component.ts:54,60`），1s 过渡（`:63-64`）。封面色只做氛围，不参与配色决策。

## C. 间距

令牌只有**一个尺寸值**，没有 spacing scale：

```scss
/* CSS/variables.scss:2, :5-9 */
$titlebar-height: 46px;
:root { --fontsize: 14px; --mat-tab-header-margin-right: 0px; --notification-bar-correction: 0px; }
```

间距来自 utility 类，**严格 4px 倍数序列 4 / 8 / 16 / 24 / 32**（`CSS/spacing.scss:3,7,11,15,19` 起，覆盖 `m/mx/my/mt/mb/ml/mr` + `p/px/py/pt/pb/pl/pr`，全带 `!important`）。**跳过 12**，非线性。

| 位置 | 值 | 来源 | 落 4px 栅格 |
|---|---|---|---|
| 标题栏 | 46 | `CSS/window-frame.scss:9` | ✗ |
| 底部控制条 | 80 | `NP/now-playing.component.scss:46`、`..playback-pane.component.scss:3` | ✓ |
| 内容区让位 | **37** | `NP/now-playing.component.scss:35` | ✗（46−9 凑数） |
| 进度条负边距 | −4 / −6 | `..playback-pane.component.scss:9-10` | ✗ |
| showcase 外边距 | 200→100→50 | `..showcase.component.scss:15,20,26` | ✗ |
| showcase 图文间距 | 16（`ml-4`） | `..showcase.component.html:9` | ✓ |
| 歌词页 / 艺人页内边距 | 120 / 120 | `..now-playing-lyrics.component.scss:5`、`..now-playing-artist-info.component.scss:5` | ✓ |
| 歌词两栏沟槽 / 艺人封面右沟槽 | 50 / 50 | `..lyrics.component.scss:26,34`、`..artist-info.component.scss:16` | ✗ |
| 音量条宽 | 110 | `..playback-pane.component.scss:51` | ✗ |
| 控制按钮间距 | 8/16/24（`mx-1`..`mr-4`） | `..playback-pane.component.html:14,20,26,37,43` | ✓ |
| 播放按钮 36×36 圆角 18 / 进度 thumb 12×12 圆角 6 | — | `playback-controls.component.scss:4,17-19`、`playback-progress.component.scss:78-80` | ✓ |

**结论**：组件内小间距走 4px 倍数；页面级留白 **37/50/110/120/200 全是散装硬编码**，不落统一栅格，120 与 50 之间也无比例依据。移植时这批值必须重定。

## D. 配色

**双轨**：运行时写 CSS 变量 + 明暗**两套完整色板对象**（不是一套加 alpha）。

```ts
// APP/services/appearance/appearance.service.ts:320-339
setProperty('--theme-primary-color'  , primaryColorToApply);
setProperty('--theme-secondary-color', secondaryColorToApply);
setProperty('--theme-accent-color'   , accentColorToApply);
setProperty('--theme-rgb-accent'     , accentRgb.toString());        // :324
setProperty('--theme-accent-color-50', palette.color50);            // …共 14 档 :326-339
```

中性色 30 个，`applyNeutralColors()`（`:368-401`）：`--theme-{window-button-icon, hovered-item-background, selected-item-background, tab-text, selected-tab-text, main-background, header-background, footer-background, side-pane-background, primary-text, secondary-text, slider-background, slider-thumb-background, album-cover-background, header-separator, pane-separators, settings-separators, context-menu-separators, scroll-bars, search-box, search-box-text, search-box-icon, dialog-background, primary-button-text, secondary-button-background, secondary-button-text, tooltip-text, button-border, highlight-foreground, rgb-base}`。

| 变量 | 暗（`default-neutral-colors.ts:3-35`） | 亮（`:37-69`） |
|---|---|---|
| `main-background` | `#1b1b1b` (:10) | `#f7f7f7` (:44) |
| `header/footer-background` | `#121212` (:11-12) | `#fefefe` (:45-46) |
| `side-pane-background` | `#181818` (:13) | `#f0f0f0` (:47) |
| `primary-text` / `secondary-text` | `#fff` / `#7f7f7f` (:14-15) | `#000` / `#838383` (:48-49) |
| `album-cover-background` | `#212121` (:18) | `#cecece` (:52) |
| `slider-background` / `slider-thumb-background` | `#2e2e2e` / `#fff` (:16-17) | `#dedede` / `#333` (:50-51) |
| `button-border` | `#373737` (:32) | `#d7d7d7` (:66) |
| `highlight-foreground` | `#fff` (:33) | `#fff` (:67) ← 隐患 |
| 悬停 / 选中 | `rgba(255,255,255,.05/.1)` (:6-7) | `rgba(0,0,0,.05/.1)` (:40-41) |

**alpha 只用在悬停/选中**，其余全实色。核心三色 `#6260e3` / `#3fdcdd` / `#4883e0`（`APP/services/appearance/themes/dopamine-theme.ts:18`：紫/青/蓝）；accent 再由 tinycolor 派生 14 档（`APP/services/appearance/palette.ts:12-66`：lighten 52/37/26/12/6、darken 6/12/18/24 + 4 个 A 档），但**只有 Material 组件消费**（`CSS/angular-material-theming.scss:21-33`），业务 SCSS 只用单色 `--theme-accent-color`。

### 封面取色：真实存在，默认关

```ts
// APP/services/album-accent-color/album-accent-color.service.ts:17-18
const palette = await Vibrant.from(`file://${albumArtworkPath}`).getPalette();   // node-vibrant
return palette.Vibrant?.getHex() ?? '';

// appearance.service.ts:296-313
if (settings.followSystemColor || settings.followAlbumCoverColor) {   // 默认均 false
    if (!isNullOrWhiteSpace(customAccentColor)) {
        primaryColorToApply = secondaryColorToApply = accentColorToApply   // :308-310
                            = scrollBarColorToApply = customAccentColor;
```

默认 `followAlbumCoverColor:false`、`followSystemColor:false`（`APP/common/settings/default-settings.ts:11-12`）。开启后**四色塌成一个值**，紫/青对比消失——这是专辑色的代价，Dopamine 做成开关而非默认。

### 本页专用色

- 控制条底 `theme-footer-background` 类（`.html:47`）→ `var(--theme-footer-background)!important`（`CSS/theming.scss:6-8`）。
- 进度条：轨道 `var(--theme-slider-background)` 2px（`playback-progress.component.scss:56-64`），填充 `var(--theme-accent-color)` 2px（`:23-27`），波形 `stroke:var(--theme-accent-color); stroke-width:2`（`:44-49`），thick 5px/圆角 5px（`:30-34`）。
- 渐变图标 `linear-gradient(45deg, primary 30%, secondary 100%)` + `-webkit-background-clip:text`（`CSS/colors.scss:1-9`），用于歌词页 200px、艺人页 `calc(size*2/3)`、相似艺人 80px 占位图标。
- overlay `rgba(0,0,0,.85)` 硬编码（`..showcase.component.scss:53`）；相似艺人名字条 `linear-gradient(to bottom, transparent 60%, #000000cc 100%)` 硬编码（`..similar-artist.component.scss:36`）——**亮色主题下仍是黑底白字**，明确的主题不一致。

## E. 字体

```scss
/* CSS/font-faces.scss */
@font-face { font-family: opensans; src: url(...OpenSans-Regular.ttf); }                  /* :6-9   400 */
@font-face { font-family: opensans; font-weight: 700; src: url(...OpenSans-Bold.ttf); }    /* :11-15 700 */
@font-face { font-family: opensans; font-weight: 100; src: url(...OpenSans-Light.ttf); }   /* :17-21 100 */
@font-face { font-family: monoglyceride; src: url(...Monoglyceride.ttf); }                 /* :1-4  仅 logo */
```

**body 上没有 `font-family`**：全仓只出现在 font-faces 与 `CSS/angular-material-theming.scss:3-5`（`$font-family:'opensans'` 喂 Material typography），实际靠 `<body class="mat-app-background mat-typography no-select">`（`src/index.html:9`）。隐式依赖，别当范式。

```scss
/* CSS/elements.scss:4-12 —— 通配符写死基线 */
* { margin:0; padding:0; border:0; font-size: var(--fontsize); color: var(--theme-primary-text); }
/* CSS/custom-classes.scss:144-167 —— calc 倍率阶梯 */
.title   { font-size: calc(var(--fontsize) * 1.7 )!important; font-weight:lighter!important;
           color: var(--theme-accent-color); margin-bottom: 24px; }
.largest { font-size: calc(var(--fontsize) * 1.7 )!important; font-weight:lighter!important; }
.larger  { font-size: calc(var(--fontsize) * 1.15)!important; font-weight:lighter!important; }
.smaller { font-size: calc(var(--fontsize) * 0.9 )!important; }
.thinner { font-weight: lighter!important; }
```

| 令牌 | 倍率 | 13px 基准实测 | 用途 |
|---|---|---|---|
| `.largest` / `.title` | 1.7× | **22.1px** | 艺人名、区块标题 |
| `.larger` | 1.15× | 14.95px | 少量次级标题 |
| 基线 | 1× | **13px** | 正文、控制条文字 |
| `.smaller` | 0.9× | 11.7px | 极少用 |
| `.font-18px` / `.font-16px` | 绝对 | 18 / 16px | 图标专用（`CSS/sizing.scss:29-35`） |

只有 4 档且**底部过密**：13 → 14.95 只差 1.95px 分辨不出，真正拉开的是 1.7×。`--fontsize` 有**两个真值源**：`CSS/variables.scss:6` 声明 14px，随后被 `appearance.service.ts:208-211` 用 `selectedFontSize` 覆盖；可选 `[12,13,14,15]`（`APP/common/application/constants.ts:54`），默认 13（`default-settings.ts:6`）——运行时是 13，`:root` 的 14 只是首帧占位。

**行高**：播放信息每行 `1.5`（`playback-information.component.html:3,6,13,22,45,48,55,64`）；艺人名 `1.3`（`now-playing-artist-info.component.scss:37`，注释说给下行字母留空间防裁切）；纯文本歌词 `1.6`（`plain-lyrics.component.scss:2`）；rich 旁行 `2`、主行 `normal`（`rich-lyrics.component.scss:11,22`）。

**歌词字号用 vmin**：`get fontSizeInVmin() { return `${this.fontSize * 2}vmin` }`（`plain-lyrics.component.ts:13-17`，默认 `fontSize:1.5` → 3vmin）；rich 主行 `*2 vmin`、旁行 `*1.5 vmin`（`rich-lyrics.component.html:2,7,14`，默认 `richLyricsFontSize=1` → 2vmin / 1.5vmin）。1000×650 窗口 `vmin=650`：纯文本 **19.5px**、主行 13px、旁行 9.75px。长行自动降号：

```ts
// rich-lyrics.component.ts:122-132
while (mainRichLyricSize > minimumRichLyricSize && main.offsetWidth < main.scrollWidth) {
    mainRichLyricSize = Math.max(minimumRichLyricSize, mainRichLyricSize - 0.05);   // :16 = 0.5
}
```

**`tabular-nums` 不存在**：全仓 grep `tabular-nums|font-variant|font-feature` **零命中**。时长只有 `display:flex; flex-direction:row` 三段（`APP/ui/components/playback-time/playback-time.component.html:1-5`、`.scss:1-5`），无等宽数字、无固定宽、无 `min-width`。OpenSans 的 `1`/`0` 不同宽，秒数每跳一次 `/` 与总时长**横向抖动**——可直接验证的缺陷，也是移植最该改的一处。

字重实际只有三档：400 / 100（`lighter`）/ 700（Bold，本页几乎不用）。

## F. 布局方式与响应式

**断点全仓只有 3 个值 + 1 个局部值，全是 `max-width`**：

```scss
/* NP/../now-playing-showcase.component.scss:18-28 */
@media (max-width: 1200px) { .app-now-playing-showcase__song { margin: 100px; } }
@media (max-width:  800px) { .app-now-playing-showcase__song { margin:  50px; } }
/* NP/../now-playing-playback-pane.component.scss:54-58 */
@media (max-width:  900px) { ...-controls__time { display: none !important; } }
```

（另有 `1100px` 在 `sub-menu-item.component.scss:35`，与本页无关。）

- **变窄先塌**：① ≤900px 直接**丢掉时长**；② showcase 外边距三级收缩 200→100→50；③ 到此为止。`33.33vw` 三列不收缩、按钮不缩小、字号不动。
- **变矮什么都不做**：全仓 6 处 `@media` 全为 `max-width`，**没有一条高度查询**。高度靠两处吸收——封面公式里 `√(W·H)` 让高度进根号连续缩放；`window-frame__content: max-height:calc(100vh - 46px) + overflow-y:auto` 兜底裁剪。

**封面公式（核心）**：`√((W−100)·(H−116)) / 3`（`..now-playing-showcase.component.ts:117-121`）。同一份代码在歌词页**逐字复制**一遍（`..now-playing-lyrics.component.ts:105-116`，常数 `70/46/100` 完全一致，无共享）。用 `√(W·H)` 而非 `min(W,H)` 是为了**面积等比**；除数 3 是手调值（源码注释 `Tweak divisor to taste`）。

**唯一正确的响应式尺寸写法**在艺人页，用 clamp 而非 JS：

```scss
/* NP/../now-playing-artist-info.component.scss:9-17 */
--artist-image-size: clamp(160px, min(28vw, 44vh), 430px);
flex: 0 0 var(--artist-image-size); width: var(--artist-image-size); margin-right: 50px;
```

相似艺人那边声明了同款变量却**从未引用**：`--similar-artist-size: clamp(120px, min(16vw, 20vh), 280px)`（`..similar-artist.component.scss:4`），实际仍是 `width:120px; height:120px`（`:9-10,16-17`）+ HTML 写死 `[width]="120" [height]="120"`（`.html:14-15`），三重锁定 120px，是死代码。

**无容器查询**：`@container / container-type / container-name` **零命中**。组件适配全靠视口单位 + JS + 媒体查询。

## G. 可借鉴 / 不可借鉴

### 值得抄

1. **`√(W·H)/k` 封面缩放**：面积等比，大窗不失控、小窗不塌，一个公式替代一堆断点，除数作为显式可调参数把设计意图留在代码里。WinUI 3：`SizeChanged` 里 `Math.Sqrt((w-100)*(h-116))/3` 绑 `Image.Width/Height`。
2. **封面底边与文字块底边严格齐平**（`.html:7` 的 `height=coverArtSize` + `.scss:37-41` 的 `justify-content:flex-end`）。showcase 的"高级感"主要来自**共基线**，不是阴影。WinUI：`Grid` 两列，右列 `Height="{x:Bind CoverSize}"` + 内部 `VerticalAlignment="Bottom"`。
3. **字号阈值驱动的字重降级**（`≥20px → lighter`）：一行规则解决大字号显笨重的光学问题，且随窗口自适应自动生效。WinUI：`FontWeight` 不能绑 `lighter`，在 VM 里算 `IsLarge → FontWeight.Light`，或用 `VisualStateManager` + `AdaptiveTrigger`。
4. **calc 倍率阶梯 + 用户基准字号 12–15px**：整体缩放而非逐处硬编码，4 档够用（1.7/1.15/1/0.9）。WinUI：`ResourceDictionary` 存 `BaseFontSize` 不便做乘法，建议 VM 出 4 个 double 走 `x:Bind` 或转换器。
5. **`secondary-text` 单一语义类降级**：一个变量管全部次要信息，比到处 `opacity:.6` 可控，且亮暗各自调过对比度。
6. **双背景层交叉淡入**：两层同位置 `background-image`，暗 5% / 亮 15%，1s（`NP/now-playing.component.ts:44-89,175-200`）。换歌不闪白不闪黑。WinUI：两个 `Image` + `DoubleAnimation` 交替 `Opacity`。
7. **隐藏/唤出不对称时长**：5s 无操作隐藏（`:170-172`），出现 `.25s`、消失 `1s`（`:41-42`）——退出比进入慢 4 倍。这条比任何配色技巧更影响体感。
8. **每屏只讲一件事**：showcase / lyrics / artist-info 三个平级子页互斥，不纵向堆叠。密度靠切页控，不靠折叠。

### 不要抄

1. **`33.33vw` 三列**（`..playback-pane.component.scss:21,30,39`）：`3×33.33=99.99vw` 与父容器实际宽（有滚动条时为 `100vw−scrollbar`）不一致，右列顶出或留缝；同一错误在 `collection-playback-pane.component.scss:21,33,43` 也复制了一份。WinUI 用 `Grid` 三列 `*` 或 `Auto/*/Auto`。
2. **`-webkit-box-reflect` 倒影**（`..showcase.component.scss:32`）：Web-only，WinUI 无对应。近似做法是第二个 `Image` + `ScaleY=-1` + `OpacityMask`，成本高且模糊时露馅，**建议直接放弃**。
3. **37px 让位**（`NP/now-playing.component.scss:35`）：标题栏 46px，这里写 37，再叠 `height:100vh`，总量超出内容区靠 `overflow` 兜底。高度算错只是错得不明显。WinUI 用 `Grid` 行 `Auto,*`，不手写 padding 补偿浮层。
4. **散装大间距 50/110/120/200**：不落 4px 栅格也无比例关系。WinUI 建 `Spacing4/8/12/16/24/32/48/64` 资源字典，页面级留白用 48/64。
5. **`* { font-size: var(--fontsize) }` 通配符**（`CSS/elements.scss:10`）：所有元素强制同字号，组件想改必须 `[style.font-size.px]` 内联覆盖（模板里到处是）。WinUI 用样式继承，只在需要处显式设。
6. **缺 `tabular-nums`**：数字抖动。WinUI 修法：`Segoe UI Variable` 支持 `tnum`，`TextBlock` 设固定 `MinWidth` 最稳，或把 `FontFamily` 指到带 `tnum` 的变体。
7. **`highlight-foreground` 亮色也是 `#fff`**（`:67`）：rich lyrics 用它做"未唱部分"文字色（`rich-lyrics.component.html:9`），在 `#f7f7f7` 上接近不可见（代码层判断，未实机验证）。移植时"未唱"色应派生自 `primary-text`。
8. **两份复制的 `setSizes()`**（showcase `.ts:111-126` 与 lyrics `.ts:105-116`）：常数一致不共享，改一处会不一致。移植时抽成布局参数类。
9. **逐 0.05 循环改字号 + 10ms 定时器**（`rich-lyrics.component.ts:122-132` 配 `:95-102`）：每帧读 `offsetWidth/scrollWidth` 触发同步重排。WinUI 用 `Composition` 动画或一次测量后 `Viewbox` 自动缩放。

### Web 独有 → WinUI 3 替代

| Web 手段 | 用在哪 | WinUI 3 |
|---|---|---|
| `filter: blur(8px)` 背景图 | 全屏底色（`NP/now-playing.component.scss:24`） | Composition `BlurEffect` / Win2D `GaussianBlurEffect` 作 CompositionBrush |
| `background-clip:text` + 透明字 | 渐变图标（`CSS/colors.scss:6-7`）、卡拉 OK 歌词（`rich-lyrics.component.scss:25-26`） | 图标：`PathIcon.Foreground` 直接吃 `LinearGradientBrush`。歌词：两层 `TextBlock`（未唱色 / 已唱色）叠放 + `RectangleGeometry` 裁剪，或渐变 `Foreground` 动态改 `GradientStop.Offset` |
| `-webkit-box-reflect` | 封面倒影（`..showcase.component.scss:32`） | 无，放弃 |
| `-webkit-line-clamp:2` | 两行省略（`CSS/custom-classes.scss:76-82`） | `TextBlock MaxLines="2" TextTrimming="CharacterEllipsis" TextWrapping="Wrap"` |
| CSS 变量继承（`:root` 30+ 变量全后代继承） | 全部着色 | `ResourceDictionary` + `ThemeDictionaries`（Light/Dark）同名 key 自动切换，语义等价且不必手动 setProperty 30 次 |
| `-webkit-app-region: drag` | 标题栏（`CSS/window-frame.scss:21`） | `AppWindowTitleBar` / `SetTitleBar(element)` |
| `vmin` | 歌词字号（`plain-lyrics.component.ts:16`） | 无，`SizeChanged` 里 `Math.Min(W,H)*factor` |
| `33.33vw` / `100vw` | 三列、全屏背景 | 不用，`Grid` 星号列 + `ActualWidth` |

`backdrop-filter` 全仓只用一次（`APP/ui/components/highlights/highlights.component.scss:53`），**本页没用**——本页的"毛玻璃"来自「原图 + blur(8px) + 5~15% 不透明度」两层叠加，不是真 backdrop blur。移植时这个降级方案反而更省（WinUI 的 `BlurEffect` 在低端 GPU 有成本）。

## H. 引用清单

别名：`NP/` = `src/app/ui/components/now-playing/`，`CSS/` = `src/css/`，`APP/` = `src/app/`

- **技术栈** `package.json:22-28`；仓库根 `angular.json`/`angular.webpack.js`/`electron-builder.config.js`/`main.ts`；`main.ts:212-214`
- **A** `NP/now-playing.component.html:1-11,12-28,29-44,45-60`；`NP/now-playing.component.scss:3-13,15-28(:24),30-36(:35),42-48(:46),50-59(:55-56),61-67`；`CSS/window-frame.scss:1-5,7-15(:9),17-23(:22),43-51(:47)`；`NP/now-playing-playback-pane.component.html:7-44`；`.scss:1-6,8-11,13-17,19-44(:21,30,39),46-48,50-52(:51),54-58`；`APP/services/now-playing-navigation/now-playing-page.ts:1-6`；`APP/ui/animations/animations.ts:4-16`；`APP/ui/components/playback-cover-art/playback-cover-art.component.scss:1-11`
- **B** `NP/../now-playing-showcase.component.html:1-22(:4,:7,:9,:24-32)`；`.scss:3-9,11-16(:15),18-28,30-35(:32),37-41,43-55(:53),57-63`；`.ts:18-39,58-61,111-126(:121,:124-125)`；`APP/ui/components/playback-information/playback-information.component.html:3-26(:12,21)`；`.ts:114-148(:133),150-164`；`CSS/custom-classes.scss:27-35,113-115,144-167`；`default-neutral-colors.ts:14-15,48-49`；`NP/now-playing.component.ts:41-42,44-89(:54,:60),146-173(:170-172)`；`collection-playback-pane.component.html:7,15-16`
- **C** `CSS/variables.scss:2,5-9`；`CSS/spacing.scss:3,7,11,15,19,133-149`；`NP/now-playing.component.scss:35`；`..showcase.component.scss:15,20,26`；`..now-playing-lyrics.component.scss:5,26,34`；`..now-playing-artist-info.component.scss:5,16`；`playback-controls.component.scss:4,17-19`；`playback-progress.component.scss:78-80`
- **D** `APP/services/appearance/appearance.service.ts:296-313(:308-310),320-339,342-350,368-401`；`album-accent-color.service.ts:17-18`；`themes/dopamine-theme.ts:18`；`themes/default-neutral-colors.ts:3-35,37-69(:67)`；`palette.ts:12-66`；`APP/common/settings/default-settings.ts:11-12`；`CSS/theming.scss:6-8`；`CSS/colors.scss:1-9`；`playback-progress.component.scss:23-27,44-49,56-64`；`..similar-artist.component.scss:36`
- **E** `CSS/font-faces.scss:1-21`；`src/index.html:9`；`CSS/angular-material-theming.scss:3-5`；`CSS/elements.scss:4-12`；`CSS/custom-classes.scss:144-167`；`CSS/sizing.scss:29-35`；`appearance.service.ts:208-211`；`constants.ts:54`；`default-settings.ts:6,118-120`；`NP/now-playing-lyrics.component.ts:40-41,105-116`；`..plain-lyrics.component.ts:13-17`、`.scss:2`；`..rich-lyrics.component.html:2,7,14`、`.scss:11,22,24-26`、`.ts:16,72-132`；`playback-time.component.html:1-5`、`.scss:1-5`；`..now-playing-artist-info.component.scss:37`
- **F** `..now-playing-showcase.component.scss:18-28`；`..playback-pane.component.scss:54-58`；`..now-playing-showcase.component.ts:117-121`；`..now-playing-lyrics.component.ts:105-116`；`..now-playing-artist-info.component.scss:10`；`..similar-artist.component.scss:4,9-10,16-17`；全仓 `@container`/`tabular-nums` 零命中
- **G** `collection-playback-pane.component.scss:21,33,43`；`highlights.component.scss:53`；`CSS/flex.scss:1-55`
