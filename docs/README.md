# docs

本目录是 mpvw 的**架构文档**。它描述系统现在的样子，不描述它怎么变成这样。

## 这个目录写什么

| 写 | 不写 |
|---|---|
| 模块边界与职责划分 | 实现细节（算法步骤、逐行解释、控件属性值） |
| 依赖方向与允许/禁止的引用 | 变更记录、时间线、提交哈希、日期基线 |
| 数据流与所有权（谁读、谁写、何时） | 已废弃方案、被推翻的结论 |
| 对外契约与不变量 | 任何面向未来的清单（计划、未完成项） |
| 关键设计决策**及其理由** | 可以从代码直接读出来的事实 |

实现细节的写法是**指向**，不是复述：给出 `path:line` 让读者去看代码本身。
一条文档里的规则如果删掉之后代码仍然无法被理解，它属于本文档；如果它只是
把代码翻译成中文，它不该存在。

历史由 git 承担。一份文档如果需要「只增不改」「保留当时的结论」这类豁免，
它记录的就是历史，不该在这个目录里。

## 目录

| 路径 | 规定什么 | 读者 |
|---|---|---|
| [`architecture.md`](architecture.md) | 四层与 8 个域的职责边界、禁止事项、**实测**依赖方向与环；§9 是规范层承载方式 | 准备跨目录改代码的人 |
| [`settings-contract.md`](settings-contract.md) | 设置界面：三层分工、身份与分组、强制规则、已知例外登记 | 改 `Domains/Settings`、`SettingsModel`、`MpvConf` 的人 |
| [`mpv-conf.md`](mpv-conf.md) | `mpv.conf` 的三档优先级、托管块所有权、让路规则、配置目录唯一派生点 | 改配置写入或设置持久化的人 |
| [`deploy-layout.md`](deploy-layout.md) | 配置层如何部署、构建产物在哪、哪些文件不能被覆盖 | 改部署或打包的人 |
| [`localization.md`](localization.md) | `AppLang` 构成、9 个语言文件的缺口、菜单与 `menus.json` | 改文案或菜单的人 |
| [`motion.md`](motion.md) | 三条曲线、三个时长、Translation 通道、减弱动画闸门 | 加或改动效的人 |
| [`runtime-facts.md`](runtime-facts.md) | 路径、IPC 管道、截图与 UIA、崩溃定位、命令字符串顺序 | 需要行为验证或排查运行期问题的人 |
| [`verification.md`](verification.md) | 32 个检查器、两个测试套件、构建链路、**验证盲区** | 任何人提交前 |
| [`upstream-gap.md`](upstream-gap.md) | 与上游的许可边界、结构性差异、主动偏离 | 想「上游有这个我们为什么没有」的人 |
| [`README.md`](README.md) | 本文件：文档总入口与维护规则 | 第一次进这个目录的人 |

`docs/` 下没有子目录。新增文档直接放这一层，并在上表加一行——`check-doc-links.py`
会让「没登记」变成一次失败，而不是一份没人读的文档。

本目录之外还有两处文档，各有自己的入口：

| 目录 | 内容 | 入口 |
|---|---|---|
| [`../specs/`](../specs/README.md) | 规范：系统**必须做到**什么（可判真假的行为约束） | [`../specs/README.md`](../specs/README.md) |
| [`../src/mpvw-app/`](../src/mpvw-app/DOMAINS.md) | 模块索引：改某个区该打开哪几个文件 | [`../src/mpvw-app/DOMAINS.md`](../src/mpvw-app/DOMAINS.md) |

## 改 X 之前该读 Y

| 要改的东西 | 先读 | 理由 |
|---|---|---|
| `Domains/Settings/**` 下任何选项行 | [`settings-contract.md`](settings-contract.md) | 命名、分组与例外登记都在那里 |
| `MpvSettings.cs` 的 `ToCommand` / `MpvOptionNames` | [`settings-contract.md`](settings-contract.md) → [`mpv-conf.md`](mpv-conf.md) | 一个决定运行时下发，另一个决定落盘与让路 |
| `ManagedMpvConfig.cs` / `MpvConfOverrides.cs` | [`mpv-conf.md`](mpv-conf.md) | 所有权按行判定；配置目录只有一个派生点 |
| `ConfigDeployer.cs` / `data/deploy-config.ps1` | [`deploy-layout.md`](deploy-layout.md) | 部署目标与排除表是两份手工同步的清单 |
| `Lexicon/**` / `Languages/*.json` / `Menus/menus.json` | [`localization.md`](localization.md) | 只有 `zh-CN` 是完整的 |
| `Infrastructure/Motion/**` 或任何动画 | [`motion.md`](motion.md) | 时长/曲线/通道三者只有一种正确写法 |
| 往任一层加文件 | [`architecture.md`](architecture.md) | 先看该层禁止什么 |
| 提交前 | [`verification.md`](verification.md) | 哪些检查器必须跑、哪些地方没有测试 |

## 文档与代码冲突时

**以代码为准**，并把冲突记进对应文档。这不是一句免责声明：文档能错的唯一方式
就是代码变了而文档没变，所以冲突是文档的缺陷，不是代码的缺陷。

## 数字口径

- 新增数字一律附**重算命令**；缺命令就不写数字。没有命令的数字会在下一次改动后
  变成一句自信的错误陈述。
- 行数按「数 `\n`，末尾无换行则 +1」统计。`Measure-Object -Line` 不计空行，会少报
  约 10%；`-split` 得到的 `.Count` 会多 1。
- 文件数与行数统一只数 `.cs` / `.xaml`；`README.md` 等非代码文件不计入。
- 重算命令：文件数与行数见 [`architecture.md`](architecture.md) §7，依赖方向同节，
  检查器与测试见 [`verification.md`](verification.md) §6。

## 维护规则

完整规则见仓库根 [`AGENTS.md`](../AGENTS.md) 的「文档维护」一节，那里是**权威**。
这里只重复三条最容易违反的：

1. **改代码的会话不写文档。** 它只能提交文档修改建议；由主代理裁定是否采纳，
   采纳后派文档编写子代理执行。这条规则由 `tools/doc-guard` 插件强制，不是约定。
2. **删除优先于标注。** 一段内容过时了，删掉它，不要写「已废弃」。
3. **没有时间感。** 文档里不出现「现在」「最近」「已经」「将」这类词；只写
   「是什么」。判断方法：这句话明年还成立吗？不成立就不写。

## 本目录受检查器管辖

| 检查器 | 问的问题 |
|---|---|
| `tools/check-doc-freshness.py` | 有没有日期基线、历史叙述、或声称某个仍存在的文件已被删除 |
| `tools/check-doc-references.py` | 每个 `file:line` 是否解析得到 |
| `tools/check-doc-ranges.py` | 每个 `file:a-b` 的两端是否落在同一块 |
| `tools/check-doc-tooling.py` | 文档让人去运行或阅读的路径，在**干净检出**里是否存在 |
| `tools/check-doc-links.py` | 每个相对链接是否解析得到；本目录每份文档是否能从本文件到达 |

五个都递归扫描 `docs/**` 与 `specs/**`（`check-doc-freshness` 另扫 `AGENTS.md`、
`CONTEXT.md`、`src/**/README.md`、`data/docs/*.md`），都**没有排除名单**。

排除名单曾经指向一个已删除的文件，于是检查器一直报 OK，而索引里还在列着那个文件。
这就是为什么现在没有豁免：一个「不检查某个文件」的条目，在文件消失之后不会自己失效，
它只会静默地缩小覆盖面。

本机存在但被 `.gitignore` 排除的路径不算存在：README 的读者 clone 之后没有它。
