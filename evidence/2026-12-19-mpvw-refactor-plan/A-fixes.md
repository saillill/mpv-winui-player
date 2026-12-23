# A　现有问题整改

先看[原始问题对照](01-product.md)，再按编号选择单项。A01–A05 修设置，A06 整合截图，A07–A11 处理播放与菜单，A12–A14 处理媒体库。

优先级标记沿用 Q106。编号用于追踪，[实施顺序](14-roadmap.md)由依赖决定。G02-A、G02-B 分别指第一批和第二批样板获确认。每项都继承[配置保护](13-data.md)与[验收、回滚和问题记录](15-acceptance.md)。源码链接指向调查入口，并非限定改动范围。下列条目按阶段记录。R2、R3、R4 和 R5 的 A07、A08 已进入验收，其余任务按原顺序另行确认。

### A01 · 十一类导航

**R2 · P0 · [待验收](../2026-12-21-mpvw-r2/ACCEPTANCE.md)**　前置 G02-A　[设计条款](04-settings.md)　[源码入口](../../mpvw/src/mpvw-app/Domains/Settings/Layout/SettingsTopNavigation.cs)

常规少、音乐库单列、OSD 挤进快捷键、组件多点一次。按页表归并，保留旧入口。

**验收**　两个媒体文件夹同页、组件直达、DLSS 链路返回正确，旧键可定位。

[决策表](02-decisions.md) Q3、Q4、Q15、Q16、Q17、Q18、Q19、Q20、Q34、Q110、Q111、Q112。

### A02 · 设置行和抽屉

**R3 · P0 · [待验收](../2026-12-21-mpvw-r3/ACCEPTANCE.md)**　前置 A01　[设计条款](05-components.md)　[源码入口](../../mpvw/src/mpvw-app/Domains/Settings/Shell/SettingsShellPageHost.xaml.cs)

一行一张外卡，文件夹展开嵌套，字幕边距多余抽屉。按内容区分独立行、连续组和原生展开。

**验收**　两种文件夹展开单层，添加移除正常；字幕边距四项可见，诊断仍可访问。

[决策表](02-decisions.md) Q5、Q21、Q81、Q82。

### A03 · 页脚、输入焦点与对齐

**R3 · P0 · [待验收](../2026-12-21-mpvw-r3/ACCEPTANCE.md)**　前置 A01　[设计条款](06-settings-ui.md)　[源码入口](../../mpvw/src/mpvw-app/Domains/Settings/SettingsPage.Navigation.cs)

新版页面隐藏辅助区域，编辑器宽度、焦点和尾部间距不统一。共享页脚和对齐列。

**验收**　滚至底部链接可回，输入焦点与右缘同参考，窄窗不截断。

[决策表](02-decisions.md) Q6、Q7、Q22、Q23、Q69、Q83、Q84、Q86。

### A04 · 搜索与操作反馈

**R2 · P1 · [待验收](../2026-12-21-mpvw-r2/ACCEPTANCE.md)**　前置 A01　[设计条款](06-settings-ui.md)　[源码入口](../../mpvw/src/mpvw-app/Domains/Settings/SettingsPage.Actions.cs)

旧地址、别名和折叠行可能搜到却进不去。统一定位、重置、提示和预览。

**验收**　用旧名、中英、参数定位真实行，重置取消无写入，失败只提示一次。

[决策表](02-decisions.md) Q70、Q100、Q102。

### A05 · 组件中心及详情

**R4 · P0 · [待验收](../2026-12-21-mpvw-r4/ACCEPTANCE.md)**　前置 A02 A03　[设计条款](06-settings-ui.md)　[源码入口](../../mpvw/src/mpvw-app/Domains/Settings/Controls/ComponentCenterControl.xaml.cs)

单入口空转，长展开体挤占空间。紧凑管理列表和独立配置页。

**验收**　缺失、已装、失败、不可用状态逐项核对，详情可返回，面板同状态。

[决策表](02-decisions.md) Q9、Q24、Q85。

### A06 · 截图统一

**R7 · P1 · 未开始**　前置 A10　[设计条款](09-menus.md)　[源码入口](../../mpvw/src/mpvw-app/Domains/Playback/MpvPlayerPage_PlaylistPanel.cs)

文件菜单读模板，底栏强制 PNG。截图专用结果通道，统一实际目录和文件格式。

**验收**　四项和文件菜单用同片同设置核对，重名和写入失败无误报，原生重建核对加载。

[决策表](02-decisions.md) Q99。

### A07 · 图标与底栏

**R5 · P0 · [待验收](../2026-12-21-mpvw-r5/ACCEPTANCE.md)**　前置 G02-B　[设计条款](07-player.md)　[源码入口](../../mpvw/src/mpvw-app/Domains/Playback/ControlBarIcons.cs)

全窗口图标偏粗，按钮视觉中心不齐。实测同类符号，统一系统字形和状态。

**验收**　同尺寸叠合图标并点击，宽窄、全屏、溢出与状态无退化。

[决策表](02-decisions.md) Q11。

### A08 · 内置播放队列

**R5 · P0 · [待验收](../2026-12-21-mpvw-r5/ACCEPTANCE.md)**　前置 G02-B　[设计条款](07-player.md)　[源码入口](../../mpvw/src/mpvw-app/Domains/Playback/MpvPlayerPage_PlaylistPanel.cs)

宽窗自动挤画面，黑色方块。默认右侧内浮，手动扩宽主窗。

**验收**　开关前后视频矩形不变，扩宽可复原，空间不足回退不改偏好。

[决策表](02-decisions.md) Q10、Q25、Q26。

### A09 · 面板与增强

**R6 · P1 · 未开始**　前置 A08　[设计条款](08-panel.md)　[源码入口](../../mpvw/src/mpvw-app/Domains/Playback/PlayerControl.ControlPanel.cs)

面板宽、DLSS 重复、底部关闭占空间。共享浮层，五个视频分页和音乐专用页。

**验收**　可拖动、固定、归位、Esc 关，增强详情可返回，无重复 DLSS 顶级页。

[决策表](02-decisions.md) Q8、Q27、Q28、Q71、Q72、Q73、Q74、Q75、Q76、Q87。

### A10 · 滤镜与作用范围

**R6 · P1 · 未开始**　前置 A09 G04　[设计条款](08-panel.md)　[源码入口](../../mpvw/src/mpvw-app/Domains/Playback/QuickControlPanel.Video.cs)

滤镜藏在高级区，部分操作直接落盘。区分临时、全局和默认，统一入口。

**验收**　切片恢复，显式保存可回读，失败恢复且不丢手写或外部滤镜。

[决策表](02-decisions.md) Q29、Q77、Q80、Q98、Q114。

### A11 · 四类右键菜单

**R7 · P0 · 未开始**　前置 G02-B　[设计条款](09-menus.md)　[源码入口](../../mpvw/src/mpvw-app/Domains/Playback/MpvPlayerPage_SceneMenu.cs)

脚本标题直接显示，强加编辑入口。四场景重组，编辑归高级入口。

**验收**　四场景简中无内置英文操作、默认无编辑；切换语言与单场景恢复有效。

[决策表](02-decisions.md) Q12、Q30、Q90、Q91、Q92、Q93、Q94、Q95、Q96、Q97、Q121。

### A12 · 主页及命名播放列表

**R8 · P1 · 未开始**　前置 G02-B　[设计条款](10-home.md)　[源码入口](../../mpvw/src/mpvw-app/Domains/Playback/MpvPlayerPage.PlaylistDialog.cs)

新建使用模态对话框，选中和管理行为未完整对齐。改用锚定表单。

**验收**　创建、重名、取消、改名、添加、删除及重开正确，移除队列不删名单。

[决策表](02-decisions.md) Q13、Q31、Q32。

### A13 · 卡片与多选

**R9 · P1 · 未开始**　前置 A12　[设计条款](10-home.md)　[源码入口](../../mpvw/src/mpvw-app/Domains/Playback/Cards/CardMetrics.cs)

顶部四按钮与网格未对齐，现有卡片偏大。统一选择和密度。

**验收**　四档和列表可切，首末图片与工具栏对齐，多选勾选、键盘及返回正确。

[决策表](02-decisions.md) Q33、Q51、Q62、Q65。

### A14 · 来源分离

**R9 · P1 · 未开始**　前置 A13　[设计条款](12-library.md)　[源码入口](../../mpvw/src/mpvw-app/Domains/Playback/MpvPlayerPage.RemoteLibrary.cs)

本地与远程默认拼接。视频分入口、音乐加网络页，按来源浏览。

**验收**　远程离线不阻塞本地，五种协议分列证据，旧来源身份和凭据不变。

[决策表](02-decisions.md) Q46、Q47、Q54、Q120。
