# 分区 2 · 设置 / Settings

> **改这个区之前必须读 `docs/settings-contract.md`。**
> 它是本区唯一权威：三层分工、命名与分组规则、强制验证流程、已知例外登记。
> 本 README 只是索引，不能替代它。

## 职责

设置窗口与设置页：category / section 两级导航、选项行的渲染、布局定制
（重排/重命名/隐藏/建文件夹）、`mpv.conf` 的双向同步。

**不负责**：`mpv.conf` 的文本编辑界面（`Domains/MpvConf`）、菜单编辑器（`Domains/Menu`）。

## 数字

**本文件不写数字。** category 数、section 数、选项行数、`AppSettings` 属性数、
mpv 映射数全部由检查器给出，权威读数与命令在
[`docs/settings-contract.md`](../../../../docs/settings-contract.md) §2 与 §7：

```powershell
python tools\check-sections.py          # category / section / 图标 / 排序键 / 语言文件
python tools\check-settings-drift.py    # AppSettings 属性 / mpv 映射 / 选项键
```

在这里抄一份的结果，是同一事实的第二个副本：它会在下一次改设置时变旧，而读者
无法判断该信哪一处。

## 入口文件

| 文件 | 作用 |
|---|---|
| `SettingsWindow.xaml(.cs)` | 窗口壳（`WindowsManager` 单例） |
| `SettingsPage.xaml(.cs)` | 页面根 |
| `SettingsPage.Options.cs` | **树构建器 `BuildSettings`** + 四张表：`sectionMap`（唯一来源）、`sectionOrder`、`optionOrder`、`categoryOrder` |
| `SettingsPage.Options.Gen.cs` | **生成文件，禁止手改**（`tools/gen-schema-options.py`） |
| `Domains/Settings/Layout/SettingsSections.cs` | category / section 的 Id、图标、标题、描述 |
| `Domains/Settings/Layout/SettingsLayout.cs` | 用户定制的数据模型 + `SettingsLayoutStore` |
| `Domains/Settings/Controls/Option*.xaml(.cs)` | 每种 `OptionType` 一个渲染器 |

## 对外接口

| 类型 | 成员 | 谁在用 |
|---|---|---|
| `AppSettings` | 全部设置属性（注册表持久化） | 全应用 |
| `MpvSettings` | `ToCommand(key)` | `AppContext.SendMpvCommand` |
| `MpvConfOverrides` | `Refresh()` / 查询"该选项是否被 mpv.conf 接管" | `Player` |
| `AppContext` | `WriteManagedMpvConfig()` | 任何改设置的地方 |

## 依赖

- 依赖：`Domains/MpvConf/Conf`（读写 mpv.conf）、`Lexicon/Language`、
  `Infrastructure/Common/Utils`（`AtomicFile`、`ConfigWriteQueue`）。
- **不依赖**：`Player`、`Menu`、`MediaInfo`。

## 硬规则（违反会静默出错）

1. **两半树都要读**：手写 partial + `.Gen.cs`。有六个检查器只读一半，于是报出几万个
   幻影发现——错的是检查器，但结论看起来像是代码坏了。
2. **`sectionMap` 是 section 的唯一来源**：少一条 → `BuildSettings` 抛异常（故意的）。
3. **`OptionType` → `OptionTemplateSelector` → `OptionListControl` 的 `DataTemplate`
   是 1:1:1**：加一种类型要改三处。类型清单见 `Controls/OptionType.cs`。
4. **折叠 section 要同步三处**：`Option.AdvancedSection`、`FoldedSections`、
   `OptionListControl.CollapsedSectionIds`（后者是 sticky 依赖属性，每次赋值 `OptionList`
   都要清）。
5. **改 `.Gen.` 文件无效**：改生成器或 `MpvConfOptions/mpv-options.json`。

## 改完必须跑的检查器

```bash
python tools/check-sections.py
python tools/check-localization.py
python tools/check-settings-drift.py
python tools/check-empty-sections.py
python tools/check-advanced-flag.py
python tools/check-conf-lines.py
```

## 上下文裁剪提示

改某一行选项 → 先 `grep -n "nameof(AppContext.AppSetting.你的属性)" SettingsPage.Options.cs`
找到它的 `sectionMap` 条目，再改对应 `Options.<域>.cs`。**不要通读 `SettingsPage.Options.cs`。**
改生成的选项 → 只碰 `tools/gen-schema-options.py` + `mpv-options.json`，然后 `--check`。
