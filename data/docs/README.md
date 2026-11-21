# 配置层（data）

mpv-winui-player 的配置层，基于 [hooke007/mpv_PlayKit](https://github.com/hooke007/mpv_PlayKit)（mpv-lazy）裁剪而成：

 `input.conf` 使用 mpv 数据菜单（136 条 `#menu:`，mpv-lazy/tsl0922 排版）；
动态「滤镜与增强」子菜单（Nvidia VSR / RTX Video HDR）由 `dynamic_menu.lua` 生成。
本项目**不随包分发着色器**：VSR 与 RTX Video HDR 走 mpv 的 `d3d11vpp` 视频滤镜
（`vsr_auto.lua`、`hdr_auto.lua`），用户在「设置 > 着色器与缓存」里可指定自己的 `.glsl`。

菜单动作只经 App 菜单栏与输入配置，不经 `menu.dll`：`menu` 脚本二进制不随包分发，
「文件 > 加载字幕」等等价入口都在 App 菜单栏。

- `dyn_menu.lua` / `dynamic_menu.lua` 内置 8 语言菜单翻译表（en-US / zh-CN / ja-JP / ko-KR /
  de-DE / fr-FR / es-ES / ru-RU），App 通过 `user-data/mpvw/language` 写入界面语言后自动重解析；
- `select.lua`（轨道/章节/版本/音频设备/按键绑定/历史/稍后观看/属性选择菜单）同样内置 8 语言表；
  `hdr_auto.lua` / `save_global_props.lua` 的 OSD 提示也已按界面语言本地化；
- 针对 WinUI composition 模式（`d3d11-output-mode=composition`）修正 HDR/WCG 输出：
  `profiles.conf` 的 `[mpvw-sdr|mpvw-wcg|mpvw-hdr]` 按 App 写入的
  `user-data/mpvw/color-kind` 自动切换；
- `hdr_auto.lua`、`dynamic_menu.lua` 为本项目裁剪（RTX Video HDR 自动开关、移除 RIFE/K7s 预设）；
  `mpvw_hdr_override.lua` 为本项目新增（手动覆盖 App 报告的显示器 HDR 状态）；
  `vsr_auto.lua`、`seek_hold.lua` 等其余脚本保持 mpv-lazy 原样。

## 目录

分层原则：**mpv 强制要求放在配置根的文件留在根**（`mpv.conf`、`input.conf` 由 mpv 硬编码读取，
`profiles.conf`、`script-opts.conf` 由 `mpv.conf` 的 `include` 引用，`deploy-config.ps1` 必须与
部署目标同级才能用 `$PSScriptRoot` 定位源目录）；其余按用途归入子目录。

| 路径 | 说明 |
|---|---|
| `mpv.conf` | mpv 主配置（根，mpv 固定读取） |
| `input.conf` | 按键绑定（根，mpv 固定读取） |
| `profiles.conf` | 条件配置组（根，被 `mpv.conf` include） |
| `script-opts.conf` | 脚本选项追加（根，被 `mpv.conf` include） |
| `deploy-config.ps1` | 手动部署脚本（根，`$PSScriptRoot` 即本层根目录） |
| `scripts/` | Lua 脚本（mpv-menu-plugin 的 `dyn_menu.lua` 为 GPL-2.0-only；当前 mpv 走自带 `menu-data` 渲染路径，不需要 `menu.dll`） |
| `script-opts/` | 脚本选项（`dyn_menu.conf` 控制菜单数据通道与标题长度上限） |
| `vs/` | 可选 VapourSynth 脚本（需自行安装 VapourSynth 运行库） |
| `fonts/` | 随包可选字体（Source Han Sans / LXGW WenKai）；OSD 与字幕默认使用系统 `sans-serif`，可在设置中切换 |
| `tools/` | 随包命令行工具：`MediaInfo.exe`（MediaInfo CLI v26.05，`工具 > MediaInfo` 用；脚本里引用为 `~~/tools/MediaInfo.exe`） |
| `licenses/` | 本层许可证：`LICENSE.md`（自创内容 LGPL-2.1-or-later）、`THIRD_PARTY_NOTICES.md`（第三方汇总）、`MediaInfo-BSD-2-Clause.txt`（MediaInfo 全文） |
| `docs/` | 本文件 |

本层与 App 的分工、部署规则与所有权见 [`../../docs/deploy-layout.md`](../../docs/deploy-layout.md)；`mpv.conf` 的优先级模型见 [`../../docs/mpv-conf.md`](../../docs/mpv-conf.md)。

## 部署

```powershell
powershell -File data\deploy-config.ps1
```

目标目录：`%LOCALAPPDATA%\mpv-winui\mpv`。脚本使用 robocopy `/MIR`，会删除目标目录中
源里不存在的旧文件；`_cache/`、`cache/`、`watch_later/`、`gpu_cache/`、`icc_cache/`、
`*.log`、`recent.json`、`saved-props.json`、`custom_menu.json`、`*.bak*` 为运行数据或
用户文件，不部署、不删除；
`menus.json` 同样被排除——目标目录中的 `menus.json` 是用户的菜单覆盖配置（App 优先读取），部署不得清除。

> 安装版与便携版首次运行时会由 App 自动执行一次等效部署（`ConfigDeployer`，
> 源为本程序目录 `data\`），手动运行本脚本仅在需要强制重置配置时使用。

## 许可证

自创内容以 LGPL-2.1-or-later 发布（与主程序一致）；第三方组件版权归原作者，
见 [`licenses/THIRD_PARTY_NOTICES.md`](../licenses/THIRD_PARTY_NOTICES.md)。
