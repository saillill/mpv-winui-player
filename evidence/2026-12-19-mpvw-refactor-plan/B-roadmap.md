# B　长期功能路线

B01–B04 补齐既有功能的可配置性及音乐体验，B05–B11 包含新增能力。B10 单独延期，不阻塞基础浏览播放。媒体来源分离和卡片整改先见 [A14、A13](A-fixes.md)。

优先级标记沿用 Q106。编号用于追踪，[实施顺序](14-roadmap.md)由依赖决定。G02-A、G02-B 分别指第一批和第二批样板获确认。每项都继承[配置保护](13-data.md)与[验收、回滚和问题记录](15-acceptance.md)。源码链接指向调查入口，并非限定改动范围。当前全部待用户选定，未授权开发。

### B01 · 主页和导航偏好

**R8 · P1 · 未开始**　前置 A12　[设计条款](10-home.md)　[源码入口](../../mpvw/src/mpvw-app/Domains/Playback/MpvPlayerPage.Library.Music.cs)

主页固定两条内容带。配置分区、导航、按钮、行数、来源和顺序。

**验收**　确认排序恢复与重启回读，窄窗收纳；限制来源不泄露。

[决策表](02-decisions.md) Q35、Q36、Q37、Q68。

### B02 · 控制栏个性化

**R5 · P1 · [待验收](../2026-12-21-mpvw-r5-b02/ACCEPTANCE.md)**　前置 A07　[设计条款](07-player.md)　[源码入口](../../mpvw/src/mpvw-app/Domains/Playback/ControlBarLayoutEngine.cs)

视频、音乐、全屏继承及实时预览已接入隔离版。[场景对照](../2026-12-21-mpvw-r5-b02/index.html)

**验收**　旧布局顺序、隐藏项无损，预览与实际一致，取消不落盘。

[决策表](02-decisions.md) Q38、Q39。

### B03 · 歌词、识别和封面

**R10 · P1 · 未开始**　前置 A04 G04　[设计条款](11-music.md)　[源码入口](../../mpvw/src/mpvw-app/Domains/Playback/MpvPlayerPage.MusicLookup.cs)

歌词与封面复用总开关。拆源策略、优先级和单曲固定。

**验收**　模拟离线、歧义与换歌迟到响应，自动查询不改原件。

[决策表](02-decisions.md) Q40、Q41、Q45、Q66。

### B04 · 音乐布局与歌词外观

**R10 · P2 · 未开始**　前置 B03　[设计条款](11-music.md)　[源码入口](../../mpvw/src/mpvw-app/Domains/Playback/MpvPlayerPage_Music.cs)

保留经典样式，增加沉浸、专辑、双语与逐字预览。

**验收**　双语长行、有无时间戳、拖动与迷你窗验证，主窗保留。

[决策表](02-decisions.md) Q42、Q43。

### B05 · 真实音乐律动

**R10 · P2 · 未开始**　前置 B04　[设计条款](11-music.md)　[源码入口](../../mpvw/src/mpvw-app/Domains/Playback/QuickControlPanel.Music.cs)

建立音频分析可行性验证，实施五类可选效果。

**验收**　静音、脉冲、扫频、暂停与降动效实测，记录性能。

[决策表](02-decisions.md) Q44。

### B06 · 索引与扫描

**R11 · P2 · 未开始**　前置 G04 A14　[设计条款](12-library.md)　[源码入口](../../mpvw/src/mpvw-app/Domains/Library/Remote/RemoteLibraryCache.cs)

跨来源数据缺统一检索基础。建立派生索引、扫描、排除与恢复。

**验收**　全扫与增量一致，损坏重建不丢用户资料，千级和万级实测。

[决策表](02-decisions.md) Q55、Q115。

### B07 · 逻辑库与跨源管理

**R11 · P2 · 未开始**　前置 B06　[设计条款](12-library.md)　[源码入口](../../mpvw/src/mpvw-app/Domains/Playlist/NamedPlaylistStore.cs)

按来源和按内容两种组织并存。补逻辑库、收藏、搜索、跨源名单。

**验收**　一项多视图，断线条目保留，标准导出不暴露令牌。

[决策表](02-decisions.md) Q48、Q52、Q61、Q63、Q64、Q116、Q118。

### B08 · 已有影视资料

**R11 · P2 · 未开始**　前置 B06　[设计条款](12-library.md)　[源码入口](../../mpvw/src/mpvw-app/Domains/Library/Remote/JellyfinTypes.cs)

扩充本地和服务器资料读取、海报及剧集详情。

**验收**　缺图、损坏 NFO、同名文件和季集缺失验证，禁第三方匹配与多版本合并。

[决策表](02-decisions.md) Q49、Q50、Q57、Q59、Q60、Q119。

### B09 · 隐私播放与来源权限

**R9 · P1 · 未开始**　前置 A14 G04　[设计条款](13-data.md)　[源码入口](../../mpvw/src/mpvw-app/Domains/Library/Remote/RemoteMediaSource.cs)

统一主页、搜索、历史、扫描等可见性。

**验收**　限制来源与普通来源混排验证，重启后检查残留，旧历史不被误删。

[决策表](02-decisions.md) Q67。

### B10 · 服务器进度与收藏（后续可选）

**R11 · P2 · 未开始**　前置 B07 B09　[设计条款](12-library.md)　[源码入口](../../mpvw/src/mpvw-app/Domains/Library/Remote/JellyfinClient.cs)

浏览不依赖写回。先验证读取，再按来源开放写回。

**验收**　默认无主动状态写入，隔离账号验证授权、断线与撤销，未选定延期。

[决策表](02-decisions.md) Q53、Q58。

### B11 · 原画对比与预设

**R6 · P2 · 未开始**　前置 A10　[设计条款](08-panel.md)　[源码入口](../../mpvw/src/mpvw-app/Domains/Playback/QuickControlPanel.Dlss5.cs)

扩展可安全旁路的效果，支持独立用户预设。

**验收**　松开、失焦、切片均复原，缺组件不强开，预设可安全导出。

[决策表](02-decisions.md) Q78、Q79。
