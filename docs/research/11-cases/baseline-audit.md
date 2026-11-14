# mpvw 播放页排版基线测量（只读）

- 测量对象：音乐播放页 `MusicHost`（`MpvPlayerPage.xaml:3150-3450`）与视频播放页 `StageHost`（`MpvPlayerPage.xaml:1186-1308`）
- 仓库根：`C:\Users\z2637\Documents\mpv-project\mpvw`，下表路径均相对此根；`generic.xaml` 另注绝对路径
- 单位：DIP（XAML 设备无关像素）。颜色写作 `#AARRGGBB`；XAML 里 6 位十六进制表示 A=FF 不透明
- 本次为只读测量：未改动任何源文件，未构建，未提交

## A. 音乐播放页骨架

| 项目 | 值 | 出处 |
|---|---|---|
| 页面容器 | `Grid x:Name="MusicHost"`，单行 `Height="*"`，`Canvas.ZIndex="2"`，`Background={ThemeResource MpvMusicPageBrush}`，默认 `Visibility=Collapsed` | `MpvPlayerPage.xaml:3150-3157` |
| 背景铺底（第 1 层） | `Rectangle x:Name="MusicPageWash"`，`Fill={ThemeResource MpvMusicPageBrush}`，未设 Opacity/Margin → 满铺、不透明 | `MpvPlayerPage.xaml:3171-3173` |
| 背景铺底（第 2 层） | `MusicHost.Background` 与 Wash 用同一笔刷，即页面底色被不透明地画两次 | `3153` 与 `3173` |
| 光晕 `MusicArtworkGlow` | `Ellipse` 520×520，`Margin="-80,0,0,0"`，`HorizontalAlignment=Left`，`VerticalAlignment=Center`，默认 `Opacity="0"`，`Fill={ThemeResource MpvMusicArtworkFallbackBrush}` | `MpvPlayerPage.xaml:3177-3186` |
| 内容 Grid | `Padding="48,24,48,24"`，`ColumnSpacing="48"`，列 `Auto` / `*`，无 RowSpacing，单行 | `MpvPlayerPage.xaml:3188-3195` |
| 封面块 | `Grid` 360×360，`VerticalAlignment=Center`，位于列 0 | `MpvPlayerPage.xaml:3201-3205` |
| 封面圆角 | 12（回退框与图片框各写一次） | `3208`、`3215` |
| 封面阴影 | 图片 `Border` 挂 `ThemeShadow`；该 Border 无 `Translation` → 阴影深度 0。全页唯一 `Translation` 在 `1735`（`LibrarySelectionBar`，值 32） | `3216-3218`；对照 `1735` |
| 回退图标 | `FontIcon` `FontSize="96"`，`Foreground={ThemeResource TextFillColorTertiaryBrush}`，`Glyph="&#xE93C;"` | `MpvPlayerPage.xaml:3209-3213` |
| 封面图 `Stretch` | `UniformToFill` | `MpvPlayerPage.xaml:3221` |
| 右栏 Grid | 列 1，`RowSpacing={StaticResource MpvSpaceM}`（=12），行 `Auto` / `*` | `MpvPlayerPage.xaml:3236-3247` |
| 头部 StackPanel | `Margin="0,0,0,8"`，`Spacing={StaticResource MpvSpaceXs}`（=4） | `MpvPlayerPage.xaml:3249-3252` |
| 标题 `MusicTitle` | `FontSize="34"`，`FontWeight="SemiBold"`，未设 Foreground → `TextFillColorPrimaryBrush`（Light `#E4000000` / Dark `#FFFFFF`），`TextTrimming="CharacterEllipsis"`，`TextWrapping="NoWrap"`，无 `LineHeight` | `MpvPlayerPage.xaml:3253-3258` |
| 艺术家 `MusicArtist` | `FontSize="18"`，`Foreground={ThemeResource TextFillColorSecondaryBrush}`，`TextTrimming="CharacterEllipsis"`，未设 `TextWrapping` → 平台默认 `NoWrap` | `MpvPlayerPage.xaml:3259-3263` |
| 专辑 `MusicAlbum` | `FontSize="13"`，`Foreground={ThemeResource TextFillColorTertiaryBrush}`，`TextTrimming="CharacterEllipsis"`，未设 `TextWrapping` → `NoWrap` | `MpvPlayerPage.xaml:3264-3268` |
| 三行间距 | StackPanel `Spacing`=4，无 `LineHeight`、无 `CharacterSpacing`（整页 XAML 两者命中 0） | `3252`；grep 全文件 = 0 |
| 歌词框 | `Grid` 行 1，`MinHeight="200"`，`VerticalAlignment="Stretch"` | `MpvPlayerPage.xaml:3280-3283` |
| 歌词 `ListView` | 未设 `Padding`、未设 `Margin`（框架 ListView 无 Padding setter，模板把 `{TemplateBinding Padding}` 交给 `ItemsPresenter` → 实际 0），`BorderThickness="0"`，`Background="Transparent"`，`HorizontalAlignment="Stretch"`，`VerticalAlignment="Center"`，`SelectionMode="None"`，`IsItemClickEnabled="True"` | `MpvPlayerPage.xaml:3284-3293`；框架 `generic.xaml:8967-9029`、`9022` |
| 歌词项容器 | `BasedOn=DefaultListViewItemStyle`，`Margin="0"`，`Padding="0,5"`，`HorizontalContentAlignment="Left"`，`MinHeight="0"`（覆盖框架 `ListViewItemMinHeight`=40），`IsTabStop="False"` | `MpvPlayerPage.xaml:3294-3304`；框架 `generic.xaml:27524-27551`、`1763` |
| 歌词字号 | `FontSize={StaticResource MpvShellTitleFontSize}` = 14 | `MpvPlayerPage.xaml:3314`；`Styles.xaml:2293` |
| 歌词 `Opacity` 两取值 | 非当前行 0.55，当前行 1.0（`LyricLine` 默认 0.55，见 `LyricsLoader.cs:23`） | `MpvPlayerPage_Music.cs:548`、`556` |
| 歌词 `Scale` 两取值 | 非当前行 1.0，当前行 1.18（默认 1.0，见 `LyricsLoader.cs:25`）；`ScaleTransform` 的 `CenterX="0"`，`CenterY` 未设=0.5 | `MpvPlayerPage_Music.cs:549`、`557`；XAML `3320-3322` |
| 切行补间 | `MotionBehaviors.SpringPop(current, peak: 1.02f)` | `MpvPlayerPage_Music.cs:563` |
| 歌词换行与行距 | `TextWrapping="Wrap"`；行距 = 字体默认行盒 + 项 `Padding` 上下各 5（合计 10），无 `LineHeight` | `MpvPlayerPage.xaml:3317`、`3299` |
| 歌词空态 | `MusicLyricsEmpty`：`TextFillColorTertiaryBrush` + `CaptionTextBlockStyle`（12/Normal）+ 居中 + `Wrap` | `MpvPlayerPage.xaml:3329-3337`；`generic.xaml:11136-11139` |
| 推荐面板 | `StackPanel Spacing={StaticResource MpvSpaceS}`（=8）；两个 `ListView` `MaxHeight="220"`；行 `Grid Height="40"`；第二个标题 `Margin="0,8,0,0"` | `MpvPlayerPage.xaml:3348`、`3356`/`3407`、`3373`/`3425`、`3401` |
| `ApplyPalette` 三个魔数 | `WashTintWeight = 0.30`；`GlowTintWeight = 0.55`；光晕不透明度 = `0.22` | `MpvPlayerPage_Music.cs:229`、`238`、`219` |
| `ApplyPalette` 无调色板分支 | wash = `MpvMusicPageBrush`，glow = `MpvMusicArtworkFallbackBrush`，`MusicArtworkGlow.Opacity = 0.0` | `MpvPlayerPage_Music.cs:196-200` |
| `ApplyPalette` 有调色板分支 | wash = `Tinted(Surface, ThemeColor("MpvMusicPageBrush"), 0.30)`；glow = `Tinted(Accent, ThemeColor("MpvMusicArtworkFallbackBrush"), 0.55)`；Opacity 0.22 | `MpvPlayerPage_Music.cs:208-219` |

## B. 视频播放页

| 项目 | 值 | 出处 |
|---|---|---|
| `StageHost` 定位 | `Grid x:Name="StageHost"`，无定位属性，是 `ContentHost`（列 `*` / `Auto`）的列 0，即满铺内容区左格 | `MpvPlayerPage.xaml:1173-1180`、`1186-1188` |
| `StageHost` 边距 | 无 `Margin`、无 `Padding`、无 `Background`、无 `CornerRadius` | `MpvPlayerPage.xaml:1186-1188` |
| 内容区竖向位置 | `PageRoot` 行 `Auto`（菜单行 `MenuRow`）/ `*`；画面区高度 = 窗口高 − 菜单行高度，不为覆盖式 | `MpvPlayerPage.xaml:840-852` |
| `VideoContainer` | `Grid`，`Background="Transparent"`，铺满 stage，无 padding/圆角 | `MpvPlayerPage.xaml:1216-1218` |
| `VideoSurfaceBase` 背景 | `Background={ThemeResource SmokeFillColorDefaultBrush}` = `#4D000000`（Light 与 Dark 同值，30% 黑）；仅在有画面时可见 | `MpvPlayerPage.xaml:1219-1221`；`generic.xaml:7629`（Light）、`2020`（Dark） |
| `PlayerView` | `SwapChainPanel`，内部只有一个 `Background="Transparent"` 的 `Border`；无 padding、无圆角、无描边 | `MpvPlayerPage.xaml:1222-1226` |
| 留白 / letterbox | XAML 侧无 `Padding`/`Margin`/边框，黑边只由 libmpv 在 swap chain 内自行保留；`VideoSurfaceBase` 的 30% 黑只在画面未铺满处露出 | `1216-1226`；`MpvPlayerPage_Stage.cs:21-36` |
| 常驻覆盖 UI | 画面之上无常驻 UI。默认可见覆盖元素仅 3 个且都关着：`OsdCapsule`（`Collapsed` + `Opacity=0`）、`PlaybackInfoBar`（`IsOpen=False`）、`DropOverlay`（`Collapsed`） | `1263-1307`、`1196-1205`、`3459-3503` |
| OSD 胶囊 | 顶部居中，`Margin="0,24,0,0"`，`Padding="18,9"`，`CornerRadius="18"`，`Background={StaticResource MpvOsdCapsuleBrush}`=`#E6202020`，`Canvas.ZIndex="20"`，`IsHitTestVisible="False"`，`Opacity="0"` | `MpvPlayerPage.xaml:1263-1274`；`Styles.xaml:2144` |
| OSD 胶囊内部 | `StackPanel Spacing={StaticResource MpvSpaceS}`（=8）；图标 `Viewbox` 18×18 包 `PathIcon` 24×24（前景 `MpvCardRingBrush`=`#E6FFFFFF`）；文字 `MpvOsdCapsuleFontSize`=14 + `SemiBold` | `MpvPlayerPage.xaml:1275-1305`；`Styles.xaml:2155`、`2134`、`2149` |
| 播放消息条 | `InfoBar`，右下，`MaxWidth="560"`，`Margin="16"`，`Canvas.ZIndex="30"`，`IsOpen="False"` | `MpvPlayerPage.xaml:1196-1205` |
| 内置预览 `MpvPreview` | 左上，192×108，`Canvas.ZIndex="2"`，`Collapsed`，`IsHitTestVisible="False"`，`x:Load` 绑 `EnableVideoBuiltInPreview`；只在悬停预览时可见 | `MpvPlayerPage.xaml:1227-1240`；`MpvPlayerPage_Preview.cs:302`、`191` |
| 播放列表面板 | 不是覆盖层：`PlaylistPanelSurface` 是 `ContentHost` 列 1 的在流元素，宽 `MpvPlaylistPanelWidth`=320，左描边 `1,0,0,0`，展开时压缩画面宽度 | `MpvPlayerPage.xaml:3531-3537`；`Styles.xaml:2278` |
| 无 SwipeControl / 无自绘 chrome | 全段无手势层、无标题栏、无悬浮工具条；播放页工具键在菜单行右侧（页内 `MenuRow`），不在画面上 | `853-860`、`1186-1308` |

## C. 令牌与配色

### C.1 间距与几何令牌（`Styles.xaml`，主题无关）

| 令牌 | 值（DIP） | 出处 |
|---|---|---|
| `MpvSpaceXxs` | 2 | `Styles.xaml:1782` |
| `MpvSpaceXs` | 4 | `Styles.xaml:1783` |
| `MpvSpaceCompact` | 6 | `Styles.xaml:1784` |
| `MpvSpaceS` | 8 | `Styles.xaml:1785` |
| `MpvSpaceM` | 12 | `Styles.xaml:1786` |
| `MpvSpaceL` | 16 | `Styles.xaml:1787` |
| `MpvSpaceXsThickness` | 4 | `Styles.xaml:1826` |
| `MpvSpaceCompactThickness` | 6 | `Styles.xaml:1828` |
| `MpvSpaceSThickness` | 8 | `Styles.xaml:1827` |
| `MpvCardPadding` | 16,16,16,16 | `Styles.xaml:1802` |
| `MpvCompactButtonPadding` | 8,4 | `Styles.xaml:1810` |
| `MpvLibraryHostPadding` | 38,0,38,0 | `Styles.xaml:2383` |
| `MpvLibraryGroupHeaderMargin` | 6,16,0,8 | `Styles.xaml:2396` |
| `MpvSearchPillCornerRadius` | 18 | `Styles.xaml:1929` |
| `MpvPlayerPopupCornerRadius` | 8 | `Styles.xaml:2448` |

间距族最大 16；没有 20/24/32/48 这一档。圆角只有上面两个令牌，没有卡片或封面圆角令牌。

### C.2 字号令牌（`Styles.xaml`，全部 19 个；标注播放页是否使用）

| 令牌 | 值 | 播放页是否引用 | 出处 |
|---|---|---|---|
| `MpvShellTitleFontSize` | 14 | 是（歌词行） | `Styles.xaml:2293`；`MpvPlayerPage.xaml:3314` |
| `MpvOsdCapsuleFontSize` | 14 | 是（OSD 文字） | `Styles.xaml:2149`；`1303` |
| `MpvPanelTitleFontSize` | 20 | 是（播放列表面板标题） | `Styles.xaml:2283`；`3552` |
| `MpvCardTitleFontSize` | 14 | 否（卡片模板用） | `Styles.xaml:2100` |
| `MpvCardSubtitleFontSize` | 13 | 否 | `Styles.xaml:2101` |
| `MpvCardTickFontSize` | 12 | 否 | `Styles.xaml:2073` |
| `MpvPlayGlyphFontSize` | 15 | 否 | `Styles.xaml:2072` |
| `MpvTransportTimeFontSize` | 12 | 否（传输条在 shell） | `Styles.xaml:2022` |
| `MpvTransportPeekTitleFontSize` | 18 | 否 | `Styles.xaml:2031` |
| `MpvTransportPeekCaptionFontSize` | 13 | 否 | `Styles.xaml:2032` |
| `MpvPageHeadingFontSize` | 40 | 否 | `Styles.xaml:1909` |
| `MpvHeroTitleFontSizeWide` / `Narrow` | 40 / 28 | 否 | `Styles.xaml:2341` / `2342` |
| `MpvHeroSubtitleFontSizeWide` / `Narrow` | 20 / 14 | 否 | `Styles.xaml:2343` / `2344` |
| `MpvHeroThirdLineFontSize` | 16 | 否 | `Styles.xaml:2349` |
| `MpvPopupTitleFontSize` | 12 | 否 | `Styles.xaml:2458` |
| `MpvPopupLabelFontSize` | 14 | 否 | `Styles.xaml:2459` |
| `MpvPopupCaptionFontSize` | 11 | 否 | `Styles.xaml:2460` |

音乐页整段只引用 1 个字号令牌（`MpvShellTitleFontSize`）；34 / 18 / 13 / 96 四个字号都是字面值。

### C.3 播放页实际用到的笔刷 ARGB

| 笔刷 | Light | Dark | HighContrast | 出处 |
|---|---|---|---|---|
| `MpvMusicPageBrush` | `#FFF7F5F2` | `#FF17171A` | `SystemColorWindowColor` | `Styles.xaml:282-284` / `623-625` / `825-827` |
| `MpvMusicArtworkFallbackBrush` | `#1A000000` | `#1AFFFFFF` | `SystemColorWindowColor` | `Styles.xaml:285-287` / `626-628` / `828-830` |
| `TextFillColorPrimaryBrush` | `#E4000000` | `#FFFFFFFF` | `SystemColorWindowTextColor` | `generic.xaml:7575` / `1966` / `4882` |
| `TextFillColorSecondaryBrush` | `#9E000000` | `#C5FFFFFF` | `SystemColorWindowTextColor` | `generic.xaml:7576` / `1967` / `4782` |
| `TextFillColorTertiaryBrush` | `#72000000` | `#87FFFFFF` | `SystemColorWindowTextColor` | `generic.xaml:7577` / `1968` / `4783` |
| `SmokeFillColorDefaultBrush` | `#4D000000` | `#4D000000` | `SystemColorWindowColor` | `generic.xaml:7629` / `2020` / `4842` |
| `MpvOsdCapsuleBrush` | `#E6202020` | `#E6202020` | 同左 | `Styles.xaml:2144`（主题无关） |
| `MpvCardRingBrush` | `#E6FFFFFF` | `#E6FFFFFF` | 同左 | `Styles.xaml:2134`（主题无关） |
| `MpvShellPaneBrush` | `#FFF0F3F9` | `#FF1E2024` | `SystemColorWindowColor` | `Styles.xaml:39-41` / `381-383` / `701` |
| `CardStrokeColorDefaultBrush` | `#0F000000` | `#19000000` | `SystemColorWindowTextColor` | `generic.xaml:7616` / `2007` / `4829` |

`SmokeFillColorDefaultBrush` 在 Light 与 Dark 同为 `#4D000000`，即视频页衬底两套主题完全一样。

### C.4 音乐页背景底色

| 主题 | `MpvMusicPageBrush` | 说明 |
|---|---|---|
| Light | `#FFF7F5F2` | 暖白；XAML 直接用作满铺填充 |
| Dark | `#FF17171A` | 近黑偏蓝；同上 |
| HighContrast | `{ThemeResource SystemColorWindowColor}` | 跟随系统窗口色 |

有封面调色板时，这个底色只作为混合基准：`Tinted(封面主色, 底色, 0.30)`。

### C.5 `MpvCard*Brush` / `MpvShell*Brush` 三主题实际值（逐键抄录）

卡片区（`Styles.xaml`，Light / Dark / HighContrast 依次）：

| 令牌 | Light | Dark | HighContrast | 行号（L / D / HC） |
|---|---|---|---|---|
| `MpvCardCoverStrokeBrush` | `#2E000000` | `#14FFFFFF` | `SystemColorWindowTextColor` | 288 / 629 / 831 |
| `MpvCardFrameBrush` | `#4D000000` | `#8C000000` | `SystemColorWindowTextColor` | 291 / 632 / 834 |
| `MpvCardButtonRingBrush` | `#73000000` | `#73FFFFFF` | `SystemColorWindowTextColor` | 294 / 635 / 837 |
| `MpvCardControlBrush` | `#99FFFFFF` | `#99000000` | `SystemColorButtonFaceColor` | 324 / 641 / 845 |
| `MpvCardGlyphBrush` | `#E6000000` | `#E6FFFFFF` | `SystemColorButtonTextColor` | 329 / 644 / 848 |
| `MpvCardButtonHoverBrush` | `#40000000` | `#1FFFFFFF` | `SystemColorHighlightColor` | 335 / 650 / 853 |
| `MpvCardTickBoxFillBrush` | `#99FFFFFF` | `#99000000` | `SystemColorButtonFaceColor` | 338 / 653 / 856 |
| `MpvCardTickBoxRingBrush` | `#59000000` | `#73FFFFFF` | `SystemColorWindowTextColor` | 341 / 656 / 859 |
| `MpvCardTickGlyphBrush` | `#E6000000` | `#E6FFFFFF` | `SystemColorWindowTextColor` | 344 / 659 / 862 |
| `MpvCardHoverScrimBrush` | `#0A000000` | `#0DFFFFFF` | `Transparent` | 10 / 349 / 664 |
| `MpvCardRingBrush` | `#E6FFFFFF` | `#E6FFFFFF` | `#E6FFFFFF` | 2134（三处共用，主题无关） |

壳层与列表行区：

| 令牌 | Light | Dark | HighContrast | 行号（L / D / HC） |
|---|---|---|---|---|
| `MpvShellPaneBrush` | `#FFF0F3F9` | `#FF1E2024` | `SystemColorWindowColor` | 39 / 381 / 701 |
| `MpvShellBarBrush` | `#FFF8F9FC` | `#FF2F2E2C` | `SystemColorWindowColor` | 57 / 396 / 811 |
| `MpvShellContentBrush` | `#FFF8F9FC` | `#FF2D2E2C` | `SystemColorWindowColor` | 63 / 411 / 704 |
| `MpvShellContentVeilBrush` | `#33F8F9FC` | `#332D2E2C` | `SystemColorWindowColor` | 95 / 443 / 712 |
| `MpvShellBarVeilBrush` | `#1FF8F9FC` | `#1F2F2E2C` | `SystemColorWindowColor` | 98 / 446 / 718 |
| `MpvShellSeamBrush` | `#FFE3E5EA` | `#FF121417` | `SystemColorWindowTextColor` | 112 / 496 / 729 |
| `MpvRowFrameBrush` | `#29000000` | `#1C000000` | `SystemColorWindowTextColor` | 221 / 592 / 801 |
| `MpvPortraitDiscBrush` | `#FFE8E8E8` | `#FF1C1C1C` | `SystemColorWindowColor` | 227 / 598 / 805 |
| `MpvPortraitRingBrush` | `#FFB4B4B4` | `#FF535353` | `SystemColorGrayTextColor` | 230 / 601 / 808 |
| `MpvControlBackground` | `#D0FFFFFF` | `#B0000000` | `SystemColorWindowColor` | 14 / 353 / 693 |
| `MpvPlayControlBackground` | `#60FFFFFF` | `#80000000` | `SystemColorWindowColor` | 11 / 350 / 690 |
| `MpvDropOverlayBrush` | `#D9F3F3F3` | `#D9202020` | `SystemColorWindowColor` | 255 / 608 / 814 |

`MpvCardRingBrush` 与 `MpvOsdCapsuleBrush` 定义在三个主题字典之外（`Styles.xaml:2134`、`2144`），两套主题同值。

## D. 字面数值清单（事实）

计数口径：

- 收录 `MpvPlayerPage.xaml` 两段（音乐 3150-3450、视频 1186-1308）与音乐库网格声明（2022-2054）里所有**直接写死数字**的视觉属性，含 `Canvas.ZIndex`、`BorderThickness`、`Setter Value`。
- 排除纯定位索引 `Grid.Row` / `Grid.Column` / `Grid.RowSpan` / `Grid.ColumnSpan`（它们不是美术参数）。
- 另收 C# 侧：音乐页视觉魔数 7 处、库网格宽度基数 2 处。

总计 **59** 条 = 33（音乐页 XAML）+ 13（视频页 XAML）+ 4（库网格 XAML）+ 2（库网格 C# 宽度基数）+ 7（音乐页 C# 视觉魔数）。

### D.1 音乐播放页 XAML（33 条，`MpvPlayerPage.xaml`）

| # | 行 | 属性 | 字面值 | 作用 |
|---|---|---|---|---|
| 1 | 3152 | `Canvas.ZIndex` | `2` | MusicHost 层级 |
| 2 | 3180 | `Width` | `520` | 光晕宽 |
| 3 | 3181 | `Height` | `520` | 光晕高 |
| 4 | 3182 | `Margin` | `-80,0,0,0` | 光晕左溢 |
| 5 | 3185 | `Opacity` | `0` | 光晕默认透明度 |
| 6 | 3190 | `Padding` | `48,24,48,24` | 内容区四边距 |
| 7 | 3191 | `ColumnSpacing` | `48` | 封面与右栏列距 |
| 8 | 3203 | `Width` | `360` | 封面块宽 |
| 9 | 3204 | `Height` | `360` | 封面块高 |
| 10 | 3208 | `CornerRadius` | `12` | 回退封面圆角 |
| 11 | 3211 | `FontSize` | `96` | 回退唱片图标字号 |
| 12 | 3215 | `CornerRadius` | `12` | 封面图圆角 |
| 13 | 3251 | `Margin` | `0,0,0,8` | 头部区底部间距 |
| 14 | 3255 | `FontSize` | `34` | 标题字号 |
| 15 | 3261 | `FontSize` | `18` | 艺术家字号 |
| 16 | 3266 | `FontSize` | `13` | 专辑字号 |
| 17 | 3282 | `MinHeight` | `200` | 歌词框最小高 |
| 18 | 3289 | `BorderThickness` | `0` | 歌词列表边框 |
| 19 | 3298 | `Setter Margin` | `0` | 歌词项外边距 |
| 20 | 3299 | `Setter Padding` | `0,5` | 歌词项行内上下留白 |
| 21 | 3301 | `Setter MinHeight` | `0` | 歌词项最小高 |
| 22 | 3320 | `ScaleTransform.CenterX` | `0` | 歌词缩放锚点 |
| 23 | 3356 | `MaxHeight` | `220` | 待播列表最大高 |
| 24 | 3358 | `BorderThickness` | `0` | 待播列表边框 |
| 25 | 3366 | `Setter Margin` | `0` | 待播项外边距 |
| 26 | 3367 | `Setter Padding` | `0` | 待播项内边距 |
| 27 | 3373 | `Height` | `40` | 待播行高 |
| 28 | 3401 | `Margin` | `0,8,0,0` | 专辑更多标题上距 |
| 29 | 3407 | `MaxHeight` | `220` | 专辑更多列表最大高 |
| 30 | 3409 | `BorderThickness` | `0` | 专辑更多列表边框 |
| 31 | 3418 | `Setter Margin` | `0` | 专辑更多项外边距 |
| 32 | 3419 | `Setter Padding` | `0` | 专辑更多项内边距 |
| 33 | 3425 | `Height` | `40` | 专辑更多行高 |

音乐页整段只引用了 3 个间距令牌（`MpvSpaceXs` 1 次、`MpvSpaceS` 1 次、`MpvSpaceM` 3 次）和 1 个字号令牌，其余全部是上表字面值。

### D.2 视频播放页 XAML（13 条，`MpvPlayerPage.xaml`）

| # | 行 | 属性 | 字面值 | 作用 |
|---|---|---|---|---|
| 1 | 1199 | `MaxWidth` | `560` | 消息条最大宽 |
| 2 | 1200 | `Margin` | `16` | 消息条四边距 |
| 3 | 1203 | `Canvas.ZIndex` | `30` | 消息条层级 |
| 4 | 1229 | `Width` | `192` | 内置预览宽 |
| 5 | 1230 | `Height` | `108` | 内置预览高 |
| 6 | 1234 | `Canvas.ZIndex` | `2` | 内置预览层级 |
| 7 | 1265 | `Margin` | `0,24,0,0` | OSD 胶囊上距 |
| 8 | 1266 | `Padding` | `18,9` | OSD 胶囊内边距 |
| 9 | 1270 | `Canvas.ZIndex` | `20` | OSD 胶囊层级 |
| 10 | 1271 | `CornerRadius` | `18` | OSD 胶囊圆角 |
| 11 | 1273 | `Opacity` | `0` | OSD 胶囊默认透明度 |
| 12 | 1295 | `Width` | `24` | OSD 图标宽 |
| 13 | 1296 | `Height` | `24` | OSD 图标高 |

视频段没有 `Padding`/`Margin`/`CornerRadius` 落在画面本体上；13 条全部属于浮动件（消息条、预览窗、OSD 胶囊）。

### D.3 音乐库网格（6 条）

| # | 位置 | 属性/常量 | 字面值 | 作用 |
|---|---|---|---|---|
| 1 | `MpvPlayerPage.xaml:2049` | `MinColumnSpacing` | `1` | 列距 |
| 2 | `MpvPlayerPage.xaml:2050` | `MinItemHeight` | `195` | 行高（XAML 初值） |
| 3 | `MpvPlayerPage.xaml:2051` | `MinItemWidth` | `234` | 列宽（XAML 初值） |
| 4 | `MpvPlayerPage.xaml:2052` | `MinRowSpacing` | `4` | 行距 |
| 5 | `MpvPlayerPage.Library.Music.cs:3268` | `const double width` | `150` | 专辑格内容宽基数 |
| 6 | `MpvPlayerPage.Library.Video.cs:756` | `const double width` | `222` | 视频格内容宽基数 |

运行时这四个 XAML 值会被 C# 覆盖：`ApplyLibraryGridLayout` 用 `AlbumCardLayout()`（150）或 `CardLayout()`（222）重建 `LibraryGrid.Layout`（`MpvPlayerPage.Library.Music.cs:3244-3257`）。由基数推出的最终值：

| 网格 | `MinItemWidth` | `MinItemHeight` | 列距 | 行距 |
|---|---|---|---|---|
| 视频格（基数 222，16:9） | 234 | 194.875 | 1 | 4 |
| 专辑格（基数 150，1:1） | 162 | 220 | 1 | 4 |

推导：`CellWidthFor(w) = w + 2x6`，`CellHeightFor(w) = 封面高 + 2x6 + 58`（`Cards/CardMetrics.cs:287-288`、`303-304`；`HoverFrameInset=6` 在该文件 135 行，`CaptionBandHeight=58` 在 270-271 行）。

注意：XAML 注释（`MpvPlayerPage.xaml:2026-2037`）仍写 `MinItemWidth 214 / MinItemHeight 184 / 内容宽 202`，与 234/195 和基数 222 不一致；`CardMetrics.cs` 内多处注释也仍写旧值（如 `PlayButtonSize` 注为 36 而常量是 33，`MpvPlayerPage.Library.Music.cs:3261-3267` 注为 136/148 而常量是 150）。

### D.4 音乐页 C# 视觉魔数（7 条，`MpvPlayerPage_Music.cs`）

| # | 行 | 表达式 | 值 | 作用 |
|---|---|---|---|---|
| 1 | 200 | `MusicArtworkGlow.Opacity` | `0.0` | 无调色板时光晕透明 |
| 2 | 219 | `MusicArtworkGlow.Opacity` | `0.22` | 有调色板时光晕透明度 |
| 3 | 548 | 非当前行 `.Opacity` | `0.55` | 歌词暗态 |
| 4 | 549 | 非当前行 `.Scale` | `1.0` | 歌词常态 |
| 5 | 556 | 当前行 `.Opacity` | `1.0` | 歌词亮态 |
| 6 | 557 | 当前行 `.Scale` | `1.18` | 歌词放大 |
| 7 | 563 | `SpringPop(peak:)` | `1.02` | 切行回弹峰值 |

另有两个**命名常量**但仍是硬编码量：`WashTintWeight = 0.30`（229 行）、`GlowTintWeight = 0.55`（238 行）；`LyricsLoader.cs:23` 的 `_opacity = 0.55` 与 `25` 的 `_scale = 1.0` 是同一组值的第二次书写。

### D.5 复核：音乐播放页没有任何 Button

- 段落范围：`MpvPlayerPage.xaml:3150-3450`（`<Grid x:Name="MusicHost">` 的开标签在 3150-3154，闭标签 `</Grid>` 在 3450）。
- 复核方法：先清空所有 XAML 注释，再对整文件做 `<[A-Za-z:]*Button\b` 正则计数 → 全文件 48 处，其中 3150-3450 内 **0** 处；`ButtonBase` 亦为 0。
- 该段内可交互元素只有 3 个 `ListView`：`MusicLyricsView`（3284）、`MusicUpNextView`（3354）、`MusicAlbumMoreView`（3405），均设 `IsItemClickEnabled="True"`。
- 结论：确认为真。音乐页没有任何 Button，也没有 RadioButton / ToggleButton / RepeatButton / AppBarButton。
- 传输条不在此段：它属于外壳 `MainWindow.ShellPlayerBar`（`MpvPlayerPage.xaml:3645-3649` 的注释明确说明控制条已移入 shell）。

## 读数方法

所有数字都是逐行读出来的，复核方式如下。

1. **段落边界如何确定。** 对 `MpvPlayerPage.xaml`（3661 行）写了一个嵌套解析脚本：先把 `<!-- ... -->` 整段替换成等长空格（保留换行，使行号不变），再按 `<Tag`、`/>`、`</Tag>` 做栈式配对，得到每个 `x:Name` 元素的开/闭行号。音乐页 3150-3450、视频页 1186-1308、库网格 2022-2054 均由此得到，并通过缩进（1186/1216/3150 三处开标签缩进均为 12）二次核对。
2. **A 节。** 值直接取 `MpvPlayerPage.xaml:3150-3450` 的属性字面量；令牌值取 `Styles.xaml` 的 `x:Double` 定义；未显式声明的属性按框架默认解析，引用 `C:\Users\z2637\.nuget\packages\microsoft.windowsappsdk.winui\2.3.9\lib\native\Microsoft.UI\Themes\generic.xaml`（37097 行）。该版本号取自 `src\mpvw-app\obj\project.assets.json` 里 `Microsoft.WindowsAppSDK.WinUI/2.3.9`（csproj 钉的是 `Microsoft.WindowsAppSDK` 2.5.1，WinUI 是它的传递依赖）。
3. **B 节。** `StageHost` 无布局属性，结论来自 1186-1188 的完整开标签；`VideoSurfaceBase` 背景取自 1221；"无留白/无圆角"是对 1216-1226 全段做 `Padding|Margin|CornerRadius|BorderThickness` 检索的结果（0 命中）；"无常驻覆盖 UI"是对 1186-1308 全段列出所有可见性默认值后得出的：只有 `OsdCapsule`（1274 `Collapsed`）、`PlaybackInfoBar`（1205 `IsOpen="False"`）两件浮动件，`MpvPreview` 由 `x:Load` 与 `Collapsed` 双重关闭且只在悬停预览时打开（`MpvPlayerPage_Preview.cs:302` 置 Visible、`191` 隐藏）。
4. **C 节。** 令牌值用正则从 `Styles.xaml` 抽 `x:Key` + 同一元素的文本/`Color`，并按行号归入主题区：`Light` 字典 9-347、`Dark` 348-662、`HighContrast` 663-866，落在三者之外的是主题无关键。笔刷声明是多行格式（`<SolidColorBrush` 换行后才是 `x:Key` 与 `Color`），所以用跨行正则 `<(tag) ... />` 匹配整个自闭合元素再取行号，单行正则会把它们全部漏掉。`TextFillColor*` / `SmokeFillColorDefault` 不在本仓库，取自 `generic.xaml` 的同名键；三主题分组在 `generic.xaml` 里是 `Default`(=Dark) 1960 区、`Light` 7560 区、`HighContrast` 4780 区。
5. **D 节。** 字面值扫描规则：注释先清空；匹配 `属性="数字..."`；排除 `Grid.Row`/`Grid.Column`/`Grid.RowSpan`/`Grid.ColumnSpan`；排除任何 `{...}` 资源引用与绑定（它们不是字面值）。计数的原始输出为音乐 33 / 视频 13 / 库网格 4，人工核对每条的行号与属性后未增删。C# 侧用 `new Thickness(`、`MinItemWidth`、`FontSize =`、`Opacity =`、`peak:` 等模式扫，并剔除纯业务行。
6. **重复引用说明。** 同一个数字常被写两次以上（`CornerRadius="12"` 在 3208 与 3215；`MaxHeight="220"` 在 3356 与 3407；`Height="40"` 在 3373 与 3425；`Padding`/`Margin` 0 各两组）。D 表按**出现次数**计，不按唯一值计，所以 59 条对应的唯一数值少于 59 个。
7. **本次未测量的东西。** 实际渲染尺寸（DPI、窗口大小相关的实测像素）、动画时长与缓动、shell 传输条自身的排版、卡片 DataTemplate 内部排版（`LibraryCardControlTemplate`）均不在本次范围内。
