# 分区 L · 本地化 / Language

## 职责

9 种语言的词汇表。`AppLang` 是**唯一的用户可见文案来源**，`Languages/*.json` 是
运行时加载的译文。

## 数字

**本文件不写数字。** 属性数与各语言缺口由检查器给出：

```powershell
python tools\check-localization.py    # AppLang 属性总数 × 9 个语言文件，并列出每种语言的缺口
```

权威读数与缺口后果见 [`docs/localization.md`](../../../../docs/localization.md) §2。

## 入口文件

| 文件 | 作用 |
|---|---|
| `LanguageManager.cs` | 加载 / 归一化语言代码 / 发 `LanguageChanged` |
| `LanguageFile.cs` | JSON 解析（一次解析成字典，不反射） |
| `LanguageCode.cs` | 语言代码常量与 `Normalize` |
| `AppLang*.cs` | 词汇表。手写 partial 可改，`.Gen.cs` 由生成器覆盖 |
| `CustomizeStrings.cs` | **独立伴随表**，不是 `AppLang` 成员（设置定制模式专用） |

## 对外接口

| 类型 | 成员 | 谁在用 |
|---|---|---|
| `AppContext.AppLang` | 全部属性 | 全应用 |
| `AppContext.SwitchLanguage(code)` | 切语言 + 通知 mpv | 设置页 |
| `LanguageManager.GetAvailableLanguages()` | 枚举 `Languages/*.json` | 设置页 |

## 依赖

- **不依赖任何功能域**。它是词汇表，任何区都可以用它，它不能用任何区。

## 硬规则

1. **所有用户可见文案必须走 `AppLang`**，不准在 XAML 或 C# 里写死字符串。
2. **新文案写 `en-US.json` + `zh-CN.json`**（每个语言文件都必须有键；
   缺失会被 `check-localization.py` 报为 hand-written 缺失）。
3. **属性格式是 `public string X { get; set; }`，带空格**。正则漏空格会静默返回空集。
4. **`CustomizeStrings` 的键没有 `AppLang` 属性是设计**，`check-localization` 会报
   "expected"，不要"修"它。

## 改完必跑

```bash
python tools/check-localization.py
```

## 上下文裁剪提示

加一条文案 → 只读 `AppLang.Shell.cs` 或对应 partial 的相邻 10 行，
再改 `en-US.json` + `zh-CN.json`。**不要通读 `AppLang.cs`。**
