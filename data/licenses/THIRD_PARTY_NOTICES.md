# Third-Party Notices

This config layer (`data/`) bundles third-party components. Their
licenses are stated in their file headers / upstream repositories and
summarized below. Paths are relative to the layer root. Full license texts for
fonts and MediaInfo ship in
`fonts/OFL-1.1.txt` and `licenses/MediaInfo-BSD-2-Clause.txt`.

## Scripts

| Component | Source | License |
|---|---|---|
| `scripts/dyn_menu.lua` | [tsl0922/mpv-menu-plugin](https://github.com/tsl0922/mpv-menu-plugin) | GPL-2.0-only (`dyn_menu.lua` contains project-local modifications; the previously bundled `menu.dll` binary was removed because the shipped mpv uses its native `menu-data` path; the upstream `dialog.lua` was dropped — no menu references it) |
| `scripts/select.lua`, `scripts/console.lua`, `scripts/stats.lua` | [mpv-player/mpv](https://github.com/mpv-player/mpv) | See file headers (select = LGPL-2.1+, console = ISC-style, stats = project header) |
| `scripts/coverart.lua` | [CogentRedTester/mpv-coverart](https://github.com/CogentRedTester/mpv-coverart) | MIT |
| `scripts/recentmenu.lua` | [natural-harmonia-gropius/recent-menu](https://github.com/natural-harmonia-gropius/recent-menu) | MIT |
| `scripts/metadata_osd.lua` | [vc-01/metadata-osd](https://github.com/vc-01/metadata-osd) | MIT |
| `scripts/hdr_auto.lua`, `scripts/vsr_auto.lua`, `scripts/seek_hold.lua`, `scripts/dynamic_menu.lua`, `scripts/mpvw_hdr_override.lua`, `scripts/stats_mediainfo.lua`, `scripts/auto_sub_fonts_dir.lua`, `scripts/save_global_props.lua` | Project-written or mpv-lazy derived (see file headers) | LGPL-2.1-or-later for project-written parts; provenance preserved for derived parts |

## Binaries

| Component | Source | License |
|---|---|---|
| `tools/MediaInfo.exe` | [MediaArea/MediaInfo](https://mediaarea.net/en/MediaInfo) v26.05 | BSD-2-Clause (full text in `licenses/MediaInfo-BSD-2-Clause.txt`; SHA-256 `30F2828A45A1895B033C3CD7784581033327E7B393033C55F4A03BB15CAB0D89`) |

## Fonts

| Component | Source | License |
|---|---|---|
| `fonts/SourceHanSansSC-Regular-2.otf` | [Adobe/Source Han Sans](https://github.com/adobe-fonts/source-han-sans) | SIL OFL-1.1 (full text in `fonts/OFL-1.1.txt`) |
| `fonts/LXGWWenKaiMonoLite-Regular.ttf` | [lxgw/LxgwWenKai](https://github.com/lxgw/LxgwWenKai) | SIL OFL-1.1 (full text in `fonts/OFL-1.1.txt`) |

## App project fonts (`mpv-winui/mpv-winui/Assets/`)

| Component | Source | License |
|---|---|---|
| `FluentSystemIcons-Regular.ttf` | [microsoft/fluentui-system-icons](https://github.com/microsoft/fluentui-system-icons) | MIT (c) 2020 Microsoft Corporation |

The top-bar/toolbar glyphs use Fluent pin (U+F602 / U+F604), PiP enter/exit
(U+E97E / U+E981), camera (U+F255), panel-right-contract (U+E8C3),
arrow-clockwise (U+F13E) and arrow-shuffle (U+EF37 / U+EF3D) glyphs, with the
pin codepoints matching zydezu/ModernX's usage. ModernX publishes no LICENSE
file, so the app bundles the official MIT-licensed Microsoft font that
contains the same outlines instead of ModernX's repackaged copy.

## VapourSynth scripts (`vs/`)

`vs/*.vpy` are VapourSynth templates maintained by the mpv-lazy project
([hooke007/mpv_PlayKit](https://github.com/hooke007/mpv_PlayKit)); their
authorship and licensing follow the respective upstream discussions.

## Configuration files

`mpv.conf`, `profiles.conf`, `input.conf`, `script-opts.conf`,
`script-opts/*.conf` and the deploy script are based on
[hooke007/mpv_PlayKit](https://github.com/hooke007/mpv_PlayKit) (mpv-lazy).
mpv-lazy's `LICENSE.MD` states that files it does not explicitly list are
treated as UNLICENSED, so files copied from mpv-lazy keep their upstream
provenance and are distributed with that notice. Project-written additions
and modifications are released under LGPL-2.1-or-later.

## Notes

- The app project itself (`mpv-winui/`) is licensed under LGPL-2.1 (see the
  repository root `LICENSE.txt`).
- `scripts/dyn_menu.lua` is GPL-2.0-only. It is distributed as source code in
  this repository; the GPL does not extend to the WinUI app code, which
  communicates with it only through mpv's public `menu-data` /
  `script-message` interfaces.

## App project NuGet dependencies

These are compiled into the app rather than bundled here, so they are listed
for licence accounting only.

| Package | Version | License | Used for |
|---|---|---|---|
| `CommunityToolkit.WinUI.Controls.SettingsControls` | 8.3.260402-preview2 | MIT | `SettingsCard`, the settings page's row container |


## WinUI Gallery landscape preview photographs

`Assets/SettingsPreview/cliff.jpg` and `Assets/SettingsPreview/rainier.jpg` are from Microsoft WinUI Gallery, copyright Microsoft Corporation, under the MIT license. Source: https://github.com/microsoft/WinUI-Gallery/tree/main/WinUIGallery/Assets/SampleMedia. The license is distributed as `Assets/SettingsPreview/LICENSE-WinUI-Gallery.txt`.

## Optional shader components (downloaded separately)

The component catalog contains metadata and official download links only. These
assets are not bundled with mpvw or redistributed by the component repository.
Installation keeps the original upstream files and their license headers.

- Anime4K GLSL v4.0.1, bloc97 and contributors: MIT. Official release:
  https://github.com/bloc97/Anime4K/releases/tag/v4.0.1
- FSRCNNX GLSL 1.1, igv: the actual release shaders declare LGPL-3.0-or-later
  (2017-2021 igv), despite the repository root's separate MIT license. Official
  release: https://github.com/igv/FSRCNN-TensorFlow/releases/tag/1.1

## Optional local lyric transcription components

The component catalog links to the original upstream assets. The app downloads
these assets on request and keeps them in the local component store.

- whisper.cpp v1.8.3 Windows x64 CPU runtime, Georgi Gerganov and contributors,
  MIT. Release: https://github.com/ggml-org/whisper.cpp/releases/tag/v1.8.3
- FFmpeg 8.1.2 Essentials Windows x64 build from Gyan, GPL-3.0-or-later as
  declared by the executable. The app invokes it as a separate process.
  Release: https://github.com/GyanD/codexffmpeg/releases/tag/8.1.2
- Whisper Base and Small Q5_1 model files, original Whisper model weights by
  OpenAI under MIT, distributed in GGML format by the whisper.cpp project.
  Model repository: https://huggingface.co/ggerganov/whisper.cpp

## Optional webpage resolver

- yt-dlp 2026.11.23 Windows x64 executable, yt-dlp contributors. Upstream
  source is released under the Unlicense. The PyInstaller release executable
  contains GPL-3.0-or-later code and is licensed under GPL-3.0-or-later.
  mpvw runs the original upstream executable as an optional separate process
  after downloading and verifying it on request.
  [Official release](https://github.com/yt-dlp/yt-dlp/releases/tag/2026.11.23) ·
  [Upstream licensing](https://github.com/yt-dlp/yt-dlp#licensing)
