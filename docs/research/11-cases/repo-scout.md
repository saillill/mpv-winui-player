# 候选播放器仓库事实核查

采集时间：2026-11-15（本机时钟）。方法：`api.github.com/repos/<owner>/<repo>` 取元数据（license.spdx_id / default_branch / language / pushed_at / stargazers_count / archived）；默认分支用 `git ls-remote --symref` 二次确认；文件路径来自 `git clone --depth 1 --filter=blob:none --no-checkout` 后的 `git ls-tree -r --name-only HEAD` 全量清单（非猜测路径）；关键文件用 `git show HEAD:<path>` 读原文。

## 汇总表

| 仓库 | 存在 | 默认分支 | 许可证 | 技术栈 | 活跃度 | 播放页文件 | 样式文件 |
|---|---|---|---|---|---|---|---|
| zoinve/Fusion | 是 | main | MIT | C# / WinUI 3 + Windows App SDK（.NET 9） | 2026-08-23 最后提交；0 star / 0 fork | `src/YPM.UI/Pages/NowPlayingPage.xaml` (.xaml) | `src/YPM.UI/Themes/Styles.xaml`、`Colors.xaml`、`Fonts.xaml`、`Spacing.xaml`、`Generic.xaml` |
| FallenDeity/Rhythm | 是 | main | MIT | C# / WinUI 3（net8.0-windows10.0.22621） | **2024-04-25 停更**；3 star | 无独立播放页；仅 `Rhythm/Controls/TrackInfoControl.xaml` (.xaml) | `Rhythm/Styles/CustomStyles.xaml`、`FontSizes.xaml`、`TextBlock.xaml`、`Thickness.xaml`、`RhythmFlyout.xaml` |
| d-513/Dopamine | **否（404）** | — | — | — | — | — | — |
| digimezzo/dopamine（真实仓库） | 是 | master | GPL-3.0 | TypeScript / Angular + Electron（**不是 WPF/C#**） | 2026-11-12；2436 star | `src/app/ui/components/now-playing/now-playing.component.html` (.html) + `.scss` | `src/css/variables.scss`、`src/styles.scss`、`.../theme-switcher/theme-switcher.component.scss` |
| Taiko2k/Tauon | 是 | master | GPL-3.0 | Python / SDL + cairo 自绘（无独立 UI 文件） | 2026-11-14；2967 star | `src/tauon/t_modules/t_main.py`（`enter_showcase_view` L17895、`draw_showcase_art_box` L52434）；`t_custom.py:1620 _draw_now_playing` (.py) | `src/tauon/t_modules/t_themeload.py` (.py)、`src/tauon/templates/theme.css` (.css) |
| strawberrymusicplayer/strawberry | 是 | master | GPL-3.0 | C++ / Qt Widgets | 2026-11-14；4080 star | `src/widgets/playingwidget.cpp/.h`、`src/context/contextview.cpp/.h` (.cpp/.h) | `data/style/strawberry.css` (.css) |
| KDE/elisa | 是 | master | LGPL-3.0（REUSE，COPYING 为 LGPLv3） | C++ / Qt Quick（QML） | 2026-11-14；370 star | `src/qml/mobile/MobileTrackPlayer.qml`、`src/qml/MediaPlayerControl.qml` (.qml) | `src/qml/Theme.qml` (.qml，`pragma Singleton`) |
| lhc70000/iina | 重定向到 **iina/iina** | develop | GPL-3.0 | Swift / AppKit（xib） | 2026-11-14；47128 star | `iina/NowPlayingInfoManager.swift`（仅 macOS 控制中心 Now Playing），`iina/Base.lproj/MainWindowController.xib` (.xib) | 无 CSS/主题文件（AppKit 系统样式） |
| mpvnet-player/mpv.net | 是 | main | GPL-2.0 | C# / WPF（mpv 前端） | 2026-02-09；5561 star | **无播放页**（视频播放器）；`src/MpvNet.Windows/WPF/Resources.xaml` | `src/MpvNet.Windows/Resources/theme.txt`（INI 明暗配色）、`UI/Theme.cs` |
| jeffvli/feishin | 是 | **development** | GPL-3.0 | TypeScript / React 19 + Mantine 9 + Electron 43（Vite） | 2026-11-11；10417 star | `src/renderer/features/now-playing/routes/now-playing-route.tsx` (.tsx)、`.../components/play-queue.tsx` | `.../now-playing/components/play-queue.module.css`、`playerbar.module.css`、`src/shared/themes/app-theme.ts` |
| navidrome/navidrome | 是 | master | GPL-3.0 | Go 后端 + React 17 / react-admin 3 / MUI v4 | 2026-11-14；24730 star | `ui/src/audioplayer/Player.jsx`、`ui/src/audioplayer/PlayerToolbar.jsx`、`ui/src/layout/NowPlayingPanel.jsx` (.jsx) | `ui/src/themes/*.css.js`（30+ 主题）、`ui/src/audioplayer/styles.js` |
| jellyfin/jellyfin-web | 是 | master | GPL-2.0 | JavaScript / React 18 + MUI 6 + webpack（含 legacy 页面） | 2026-11-14；3989 star | `src/components/nowPlayingBar/nowPlayingBar.js` (.js) + `.scss` | `src/themes/*/theme.scss`（10 套）、`src/themes/_base/_palette.scss`、`src/styles/site.scss` |
| microsoft/WinUI-Gallery | 是 | main | MIT | C# / WinUI 3（Windows App SDK 2.6.6 exp） | 2026-11-08；3733 star | **无**（不是播放器） | `WinUIGallery/Styles/TextBlock.xaml`、`Grid.xaml`、`ItemTemplates.xaml`、`SelectorBar.xaml`、`Controls/DesignGuidance/ColorSections/*.xaml` |
| DevToys-app/DevToys | 是 | main | MIT | C# / **Blazor Hybrid + WPF WebView**（非纯 WinUI） | 2026-09-28；32274 star | **无**（不是播放器） | `DevToys.Blazor/Assets/sass/theme/windows/{dark,light}.scss`、`devtoys.scss`；`DevToys.Windows/Themes/{Dark,Light}.xaml` |

---

## 逐个仓库

### 1. zoinve/Fusion — 存在，MIT，WinUI 3
- 存在且公开可读（HTTP 200），默认分支 `main`，149 个文件，0 star / 0 fork，最近提交 `2026-08-23T17:52:17+08:00 | backup`（提交信息就是"backup"）。
- README（中文）声明：WinUI 3 + Windows App SDK、.NET 9、后端 Node.js + NeteaseCloudMusicApi、Inno Setup 6 打包；工程分为 `src/YPM.Api`、`src/YPM.Core`、`src/YPM.UI`。
- `src/YPM.UI/YPM.UI.csproj` 实测：`<TargetFramework>net9.0-windows10.0.19041.0</TargetFramework>`、`<UseWinUI>true</UseWinUI>`、`<DefaultResourceLanguage>zh-CN</DefaultResourceLanguage>`、WindowsAppSDK 自包含。
- 播放页：确实存在 `src/YPM.UI/Pages/NowPlayingPage.xaml`（真 `<Page>`，内含 `Storyboard x:Key="ShowStoryboard"`、歌词透明度转换器、引用 `PlaybackFlatButtonStyle`）及 `NowPlayingPage.xaml.cs`；配套 `src/YPM.UI/ViewModels/NowPlayingViewModel.cs`、`src/YPM.UI/Controls/PlayerBarControl.xaml`、`src/YPM.Core/Models/TrackInfo.cs`、`src/YPM.Core/Models/LyricLine.cs`。
- 样式：`src/YPM.UI/Themes/Colors.xaml`、`Fonts.xaml`、`Generic.xaml`、`Spacing.xaml`、`Styles.xaml`（Styles.xaml 对整个 TextBlock 设 FontFamily / FontSize 14 / FontWeight Medium）。
- 说明：项目本身是 YesPlayMusic 的 WinUI 3 复刻；仓库热度为 0，代码 149 个文件，规模小。

### 2. FallenDeity/Rhythm — 存在，MIT，WinUI 3，**已停更**
- 存在，`main` 分支，204 个文件，3 star / 3 fork。最近提交 `2024-04-25T22:02:22+05:30 | Merge pull request #16 from FallenDeity/imgbot` —— 距今约 19 个月无提交，`pushed_at` 同为 2024-04-25。
- `Rhythm/Rhythm.csproj`：`net8.0-windows10.0.22621.0`、`<UseWinUI>true</UseWinUI>`。README："A simple music player app for Windows 10 and above using WinUI3"。
- 播放页：**没有独立的 NowPlaying 页面**。最接近的是 `Rhythm/Controls/TrackInfoControl.xaml`（一个 2 行 TextBlock 的 UserControl：曲名 bold 14 / 艺术家 12），以及常驻底部的 `Rhythm/Controls/RhythmMediaPlayer.xaml`。其余界面都在 `Rhythm/Views/`：`TrackDetailPage.xaml`、`AlbumDetailPage.xaml`、`ArtistDetailPage.xaml`、`PlaylistDetailPage.xaml`、`LibraryPage.xaml`、`SearchPage.xaml`、`SettingsPage.xaml`、`ShellPage.xaml`、`MainPage.xaml`、`LoginPage.xaml`、`RegisterPage.xaml`。
- 样式：`Rhythm/Styles/CustomStyles.xaml`、`FontSizes.xaml`、`TextBlock.xaml`、`Thickness.xaml`、`RhythmFlyout.xaml`；应用级 `Rhythm/App.xaml`、`Rhythm/MainWindow.xaml`。

### 3. d-513/Dopamine — **不存在**；真实仓库是 digimezzo/dopamine（且不是 WPF）
- `https://github.com/d-513/Dopamine` 返回 404（大小写两种都试过）；`git ls-remote` 报 `remote: Repository not found`。
- 真实 Dopamine 仓库为 `digimezzo/dopamine`：存在，`master`，GPL-3.0，**TypeScript（Angular + Electron）**，1272 个文件，2436 star / 163 fork，最近提交 `2026-11-12T21:59:27+01:00 | Update PKGBUILD`。`package.json`：name Dopamine、version 3.0.12、`"license": "GPL-3.0"`、keywords 含 angular 与 electron；仓库根有 `angular.json`、`electron-builder.config.js`。
- 因此"Windows WPF 音乐播放器"这一描述与仓库事实不符：Dopamine 早已迁移到 Electron/Angular，**没有 .xaml 文件**。
- 播放页：`src/app/ui/components/now-playing/now-playing.component.html` + `now-playing.component.scss`，同一目录下的子组件均有成对的 `.component.html` / `.component.scss`：`now-playing-playback-pane`、`now-playing-lyrics`（含 `plain-lyrics`、`rich-lyrics`）、`now-playing-artist-info`（含 `similar-artist`）、`now-playing-showcase`、`now-playing-nothing-playing`。
- 样式：`src/css/variables.scss`、`src/styles.scss`、`src/app/ui/components/theme-switcher/theme-switcher.component.scss`。

### 4. Taiko2k/Tauon — 存在，GPL-3.0，Python + 自绘
- 存在，`master`，372 个文件，2967 star / 157 fork，最近提交 `2026-11-14T22:25:30+13:00 | menu rework`，活跃。
- 技术栈：Python + SDL/cairo 立即模式绘制，**没有 per-screen 的 UI 描述文件**（不适用 .xaml/.qml/.tsx）。核心绘制在 `src/tauon/t_modules/t_draw.py`（798 行，TDraw 类：rect/line/text/get_text_wh/new_frame/prime_font）。
- "正在播放"相关代码（按符号定位，非文件）：
  - `src/tauon/t_modules/t_main.py`：`def enter_showcase_view(self, track_id, timed_lyrics_edit=False)` L17895；`def draw_showcase_art_box(` L52434；`def refresh_now_playing(self, mpris=True, force=False)` L3470。
  - `src/tauon/t_modules/t_custom.py:1620`：`def _draw_now_playing(self, top, h, mid, pod_w, art, ...)`。
  - 歌词：`src/tauon/t_modules/t_lyrics.py`、`t_lyric_variants.py`。
  - macOS 系统 Now Playing 桥：`src/tauon/t_modules/t_nowplaying_macos.py`、`src/nowplaying/TauonNowPlaying.swift`、`src/nowplaying/Info.plist`。
- 样式/主题：`src/tauon/t_modules/t_themeload.py`（文件头注释 "Tauon Music Box - Theme reading module"）、`src/tauon/templates/theme.css`，另有 `t_art_theme.py`、`t_art_theme_duotone.py`（从封面取色生成主题）。

### 5. strawberrymusicplayer/strawberry — 存在，GPL-3.0，Qt/C++
- 存在，`master`，2160 个文件，4080 star / 380 fork，最近提交 `2026-11-14T17:29:09+01:00`，活跃。仓库根有 `COPYING`、`CMakeLists.txt`、`Changelog`、`CLAUDE.md`。
- 播放页（Qt Widgets，C++ 自绘控件，无 .ui 描述播放页）：
  - `src/widgets/playingwidget.cpp` / `playingwidget.h`（文件头 GPL-3.0，注明源自 Clementine）。
  - `src/context/contextview.cpp` / `contextview.h`：封面 `widget_album_`、歌词面板 `textedit_play_lyrics_`、同步歌词定时器 `UpdateSyncedLyricsPosition`。
  - `src/context/contextalbum.cpp` / `contextalbum.h`；主窗口 `src/core/mainwindow.cpp` / `mainwindow.h` / `mainwindow.ui`。
  - 歌词子系统：`src/lyrics/lyricsfetcher.cpp`、`lyricsproviders.cpp` 及 `lrcliblyricsprovider.cpp` / `geniuslyricsprovider.cpp` / `musixmatchlyricsprovider.cpp`；另有 `src/songeditor/lyricseditor.cpp` + `.ui`。
- 样式：`data/style/strawberry.css`、`data/style/dynamicplaylistcontrols.css`、`data/style/smartplaylistsearchterm.css`。

### 6. KDE/elisa — 存在，LGPL-3.0，Qt Quick / QML
- 存在，`master`，412 个文件，370 star / 39 fork，最近提交 `2026-11-14T02:12:11Z | GIT_SILENT Sync po/docbooks with svn`，活跃。
- 许可：GitHub 标记 LGPL-3.0；仓库用 REUSE（`REUSE.toml`、`LICENSES/GPL-3.0-or-later.txt` 等），`COPYING` 为 LGPL v3 正文；`src/qml/MediaPlayerControl.qml` 文件头为 `LGPL-3.0-or-later`。
- 播放页：`src/qml/mobile/MobileTrackPlayer.qml`（完整移动端正在播放：封面 / 曲名 / 艺术家 / albumArtist / album 属性）、`src/qml/mobile/MobileMinimizedPlayerControl.qml`、`src/qml/MediaPlayerControl.qml`（`BasePlayerControl`：volume / isMaximized / isTranslucent）、`src/qml/shared/BasePlayerControl.qml`、`src/qml/LyricsView.qml`。窗口与列表：`ElisaMainWindow.qml`、`ContentView.qml`、`MediaPlayListView.qml`、`FooterBar.qml`、`HeaderBar.qml`、`SettingsForm.qml`。
- 样式：`src/qml/Theme.qml`（`pragma Singleton`，暴露 defaultAlbumImage / defaultBackgroundImage / folderIcon 等）。

### 7. lhc70000/iina — 存在但**重定向**到 iina/iina，GPL-3.0，Swift/AppKit
- `https://github.com/lhc70000/iina` 301 → `https://github.com/iina/iina`（规范仓库）。默认分支 **`develop`**（不是 master/main），1184 个文件，47128 star / 2992 fork，最近提交 `2026-11-13T22:16:50-05:00 | Remove dangling references to old library versions`，活跃。
- 播放页：**没有"正在播放页"**（它是视频播放器）。命中 `NowPlaying` 的只有 `iina/NowPlayingInfoManager.swift`，文件头注释写明 "Manager that supports using the macOS Control Center Now Playing module"，import `MediaPlayer` 并使用 `MPNowPlayingInfoCenter` —— 这是系统媒体控制中心的信息桥，不是应用内页面。
- 主界面：`iina/MainWindow.swift`、`iina/MainWindowController.swift`、`iina/MiniPlayerWindow.swift`、`iina/MiniPlayerWindowController.swift`、`iina/PlayerWindowController.swift`；OSC 层 `iina/OSCBottomView.swift`、`OSCFloatingView.swift`、`OSCToolbarButton.swift`；`iina/SideBar.swift`、`PlaySlider.swift`、`VolumeSlider.swift`。
- 布局文件：`iina/Base.lproj/MainWindowController.xib`、`iina/Base.lproj/MainMenu.xib`、`iina/Base.lproj/MiniPlayerWindowController.xib`（Interface Builder XML）。
- 样式：**无独立样式/主题文件**，全靠 AppKit 系统外观。

### 8. mpvnet-player/mpv.net — 存在，GPL-2.0，WPF
- 存在，`main`，178 个文件，5561 star / 226 fork，最近提交 `2026-02-09T14:11:50+01:00 | Japanese translation was updated`（约 9 个月前，节奏变慢但未归档，`archived=false`）。`License.txt` 为 GPL v2 正文。
- 播放页：**无**。它是 mpv 的视频前端，UI 只有设置/对话框：`src/MpvNet.Windows/WPF/Resources.xaml`、`ConfWindow.xaml`、`InputWindow.xaml`、`LearnWindow.xaml`、`Controls/{OptionSettingControl,StringSettingControl,ComboBoxSettingControl,SearchControl}.xaml`、`Views/AboutWindow.xaml`、`MsgBox/MessageBoxEx.xaml`。
- 样式/主题：`src/MpvNet.Windows/Resources/theme.txt` —— INI 格式，`[dark]` / `[light]` 两节，键为 `heading / foreground / foreground2 / background / highlight / menu-foreground / menu-background / menu-highlight`，值为十六进制色（如 dark 的 `background = #323232`）；配套 `src/MpvNet.Windows/UI/Theme.cs`。
- OSC 不随仓库提供（mpv 内置），仓库内无 .lua。

### 9. jeffvli/feishin — 存在，GPL-3.0，React 19 + Electron
- 存在，默认分支 **`development`**（不是 main/master），1415 个文件，10417 star / 606 fork，最近提交 `2026-11-11T10:02:32+01:00 | Translated using Weblate`，活跃。
- `package.json`：version 1.17.0、license GPL-3.0；依赖 react ^19.3.1、@mantine/core ^9.7.5、react-router ^7.18.5、zustand ^5.1.0；devDeps electron ^43.8.7、vite ^7.3.7、typescript ^5.9.3、electron-builder ^26.18.0。
- 播放页：`src/renderer/features/now-playing/routes/now-playing-route.tsx`（组件 `NowPlayingRoute`，用 `PlayQueue` + `PlayQueueListControls`）；`src/renderer/features/now-playing/components/play-queue.tsx` 与 `play-queue.module.css`、`play-queue-list-controls.tsx`、`sidebar-play-queue.tsx` + `.module.css`、`drawer-play-queue.tsx`、`popover-play-queue.tsx`。
- 播放条：`src/renderer/features/player/components/playerbar.tsx` + `playerbar.module.css`、`mobile-playerbar.tsx` + `.module.css`、`playerbar-waveform.tsx` + `.module.css`、`playerbar-slider.tsx` + `playerbar-slider.module.css`。
- 歌词：`src/renderer/features/lyrics/lyrics.tsx` + `lyrics.module.css`、`synchronized-lyrics.tsx`、`synchronized-karaoke-lyrics.tsx`、`karaoke-lyric-line.tsx` + `.module.css`、`lyric-line.tsx` + `.module.css`、`styles/karaoke-animation.css`、`styles/synchronized-lyrics-animation.css`。
- 样式/主题：`src/shared/styles/global.css`；`src/shared/themes/app-theme.ts` 与 `src/shared/themes/<name>/<name>.ts`（ayu、catppuccin-latte/mocha、dracula、everforest、github、glassy-dark、gruvbox、high-contrast、material、monokai、night-owl、nord、one-dark、rose-pine 系列、shades-of-purple、solarized、tokyo-night、vscode 系列、zenburn），另有 `glassy-dark/glassy_overrides.css`。

### 10. navidrome/navidrome — 存在，GPL-3.0，Go + React
- 存在，`master`，2268 个文件，24730 star / 1816 fork，最近提交 `2026-11-13T22:58:10-05:00 | test(scanner): run multi-library and selective scan specs on Windows`，活跃。
- Web UI 技术栈：`ui/package.json` → react ^17.0.2、react-admin ^3.19.12、@material-ui/core ^4.12.4（MUI v4）、typescript ^5.8.3、Vite。注意版本偏旧（React 17 / MUI 4）。
- 播放页：`ui/src/audioplayer/Player.jsx`、`ui/src/audioplayer/PlayerToolbar.jsx`（`makeStyles` 主题函数、LoveButton、保存队列）、`ui/src/audioplayer/AudioTitle.jsx`、`ui/src/layout/NowPlayingPanel.jsx`（Popover + 其他设备/正在播放列表，react-admin `useStyles(makeStyles)`）。
- 样式/主题：`ui/src/themes/*.css.js`，共 30+ 套（dark、light、extradark、dracula、gruvboxDark、monokai、nord、nuclear、nutball、rosePine 系列、solarized 系列、tokyoNight 系列、catppuccin 系列、amusic、cave、ligera、spotify、squiddiesGlass、moonbaseAlpha/Bravo、electricPurple、nautiline、green），配套 `ui/src/themes/useCurrentTheme.js`、`ui/src/actions/themes.js`、`ui/src/reducers/themeReducer.js`、`ui/src/layout/Themes.jsx`、`ui/src/audioplayer/styles.js`。
- 提醒：`core/scrobbler/nowplaying_worker.go` 属于 scrobble 上报，不是 UI。

### 11. jellyfin/jellyfin-web — 存在，GPL-2.0，JS/React
- 存在，`master`，1230 个文件，3989 star / 2374 fork，最近提交 `2026-11-14T15:28:32Z | Translated using Weblate (Croatian)`，活跃。
- `package.json`：license GPL-2.0-or-later、react 18.3.1、@mui/material 6.5.0、@tanstack/react-query 5.104.5，webpack 构建，vitest 测试。代码库为新旧混合（`src/apps/legacy/` 下仍是旧式 JS 控制器）。
- 播放页：`src/components/nowPlayingBar/nowPlayingBar.js` + `nowPlayingBar.scss`（旧式 JS + SCSS 模块，import image / itemText / playbackManager）；歌词相关 `src/styles/lyrics.scss`、`src/apps/legacy/controllers/lyrics.html` + `lyrics.js`、`src/components/lyricseditor/lyricseditor.js` + `.scss`；远程控制 `src/components/remotecontrol/remotecontrol.js` + `.scss`。
- 样式/主题：`src/themes/_base/_palette.scss`、`_theme.scss`、`theme.ts`；每主题目录 `src/themes/{appletv,blueradiance,catppuccin-frappe,catppuccin-latte,catppuccin-macchiato,catppuccin-mocha,dark,light,purplehaze,wmc}/theme.scss` + `index.ts`；另有 `src/scripts/themeManager.js`、`src/components/ThemeCss.tsx`、`src/themes/themeStorageManager.ts`、`src/styles/site.scss`。
- 与播放器观感相关的还有 `src/styles/videoosd.scss`、`src/components/playback/iconosd.scss`、`src/components/playback/skipbutton.scss`、`src/plugins/htmlVideoPlayer/style.scss`。

### 12. microsoft/WinUI-Gallery — 存在，MIT，WinUI 3（不是播放器）
- 存在，`main`，1400 个文件，3733 star / 765 fork，最近提交 `2026-11-08T19:26:06+01:00 | Upgrade to Windows App SDK 2.6.6 experimental (#2287)`，活跃。`WinUIGallery/WinUIGallery.csproj` 含 `<UseWinUI>true</UseWinUI>`。
- 播放页：**无**（控件示例库）。
- 可参照的样式/资源文件：`WinUIGallery/Styles/TextBlock.xaml`、`Grid.xaml`、`GridViewItem.xaml`、`ItemTemplates.xaml`、`SelectorBar.xaml`；应用级 `WinUIGallery/App.xaml`、`MainWindow.xaml`；设计规范色板分节 `WinUIGallery/Controls/DesignGuidance/ColorSections/{BackgroundSection,FillSection,HighContrastSection,SignalSection,StrokeSection,TextSection}.xaml`；主题切换示例 `WinUIGallery/Controls/SampleThemeListener.xaml`；示例代码文本 `WinUIGallery/Samples/SampleCode/XamlStyles/XamlStylesSample1_xaml.txt` 等。

### 13. DevToys-app/DevToys — 存在，MIT，Blazor Hybrid + WPF（不是 WinUI）
- 存在，`main`，2013 个文件，32274 star / 1795 fork，最近提交 `2026-09-28T17:45:50-07:00 | fix(linux): pin WebView response buffer to stop served-asset corruption (#1682)`（约 1.5 个月前）。`LICENSE.md` 为 MIT。
- 关键事实：桌面外壳用 **WPF + BlazorWebView**，不是 WinUI 3。`src/app/dev/platforms/desktop/DevToys.Windows/MainWindow.xaml` 根元素是 `<controls:MicaWindowWithOverlay>`，内部 `xmlns:blazor="clr-namespace:Microsoft.AspNetCore.Components.WebView.Wpf;assembly=Microsoft.AspNetCore.Components.WebView.Wpf"` 承载 `BlazorWebView`；只有个别 WPF 控件（MicaWindow）借用 WinUI 视觉语言。
- 播放页：**无**（开发者工具箱）。
- 样式：Blazor 侧的 SCSS —— `src/app/dev/DevToys.Blazor/Assets/sass/devtoys.scss`、`_layout.scss`、`_typography.scss`、`_transitions.scss`、`theme/_default.scss`、`theme/windows/{dark,light}.scss`、`theme/macos/*`、`theme/linux/*`，以及各组件 `*.razor.scss`；WPF 侧 `DevToys.Windows/Themes/Dark.xaml`、`Light.xaml`、`App.xaml`；C# 主题 API `DevToys.Api/Core/Theme/{ApplicationTheme,AvailableApplicationTheme,IThemeListener}.cs`。

---

## 结论要点（仅事实）

**不可达 / 路径失准**
- `d-513/Dopamine`：404，仓库不存在（真实为 `digimezzo/dopamine`，且已是 Angular+Electron，非 WPF）。
- `lhc70000/iina`：301 重定向到 `iina/iina`，默认分支是 `develop` 而非 master/main。

**已停更 / 低热度**
- `FallenDeity/Rhythm`：最后提交 2024-04-25，约 19 个月无更新，3 star。
- `zoinve/Fusion`：最后提交 2026-08-23（提交信息 "backup"），0 star / 0 fork。
- `mpvnet-player/mpv.net`：最后提交 2026-02-09，约 9 个月无提交（未归档）。

**确实存在可读"正在播放"界面代码的仓库**
- zoinve/Fusion：`NowPlayingPage.xaml`（真 Page + 动画 + 歌词转换器）。
- digimezzo/dopamine：`now-playing/` 目录完整组件族（html + scss）。
- KDE/elisa：`mobile/MobileTrackPlayer.qml` 完整移动端正在播放。
- jeffvli/feishin：`now-playing-route.tsx` + `play-queue.tsx` + `playerbar.tsx` + 卡拉 OK 歌词动画 CSS。
- navidrome/navidrome：`audioplayer/Player.jsx` + `PlayerToolbar.jsx` + `layout/NowPlayingPanel.jsx`（MUI makeStyles）。
- jellyfin/jellyfin-web：`nowPlayingBar.js` + `nowPlayingBar.scss`（旧式 JS/SCSS）。
- strawberrymusicplayer/strawberry：`widgets/playingwidget.cpp`、`context/contextview.cpp`（C++ 手绘控件，非声明式）。
- Taiko2k/Tauon：无页面文件，`t_main.py` 的 showcase/now-playing 绘制函数 + `t_themeload.py` 主题模块。
- KDE/elisa 的 `Theme.qml`、jellyfin-web 的 `themes/*/theme.scss`、feishin 的 `shared/themes/*`、navidrome 的 `themes/*.css.js` 是四套结构最完整的主题系统。

**无播放页的（按事实陈述）**
- `mpvnet-player/mpv.net`（视频播放器，仅 `theme.txt` 明暗配色）
- `lhc70000/iina`（视频播放器，`NowPlayingInfoManager.swift` 只对接 macOS 控制中心）
- `microsoft/WinUI-Gallery`、`DevToys-app/DevToys`（非播放器）
