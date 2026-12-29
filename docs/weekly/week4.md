# 第 4 周复盘 · 核心功能 1 — 代码审查（2027-01-06 ~ 2027-01-12）

> 复盘时间：2026-12-29（提前完成：12-29 提前开工，一天做完 6 项）｜ 状态：✅ 已补全
> 工时口径（2026-12-22 起）：**不统计、不计算任何工时**（不填周工时 / 实际工时，也不做计划 vs 实际对比）；每日完成用时只记在本地 `笔记/每日记录.md`，不在周复盘汇总。
> 模板：`docs/weekly/_template.md` ｜ Excel 同步：待九思把「任务清单」W4-01 ~ W4-06 改为「已完成」（不填工时），并填「进度复盘」第 7 行

## 0. 本周三行（W4-06 验收）

1. **做了什么**：W4-01 ~ W4-06 六项全部完成——选中 `.cs` 准备带行号审查输入（`ScriptReviewInput`）；审查专用 Prompt + 纯 JSON 数组 Schema（`ReviewPrompt` / `CodeReviewResult` / `ReviewResultParser`，解析失败降级纯文本并保留原回复）；窗口「审查结果」区按严重度排序的可点击问题卡片，点击定位到脚本行、单条复制（`ReviewIssueLocator` + `AssetDatabase.OpenAsset`）；`BadExample.cs` 去掉答案注释（26 行、4 雷）后跑 5 次评测：**4/4 雷每轮全检出（100%）、行号 100% 精确、误报 0、降级 0**；审查报告导出 `review-report.md` + 一键复制完整报告 / 问题清单（`ReviewReportBuilder` / `ReviewReportWriter`）；280 个 EditMode 测试全绿；`AGENTS.md` 升 v0.4。
2. **最大收获**：**评测（Eval）比「感觉能用」可靠**——固定 26 行埋雷素材、预先写死评分口径（命中 = 语义 + 行号 ±1、额外合理建议不计误报）、同一套 Prompt + 解析器跑 5 轮，得到可复跑的数字：检出率 100%（20/20）、行号 20/20 精确、误报 0/21、额外合理建议 1 条、解析降级 0；也看清了模型的「不稳定面」——第 5 轮输出顺序 14→19→16→8、雷 1 严重度中 4 次 / 高 1 次，所以程序必须自己归一、排序、钳制行号，不能直接信任模型输出。
3. **下周想改的**：第 5 周进入「生成 Editor 脚本 + Tool Calling」——第一动作先做「只生成并显示脚本、不保存」，3 个真实需求（批量重命名 / 创建文件夹 / 检查缺失 Script）都能编译；写文件前必弹确认、只允许 `Assets/Editor/Generated`、禁止自动执行生成代码；工具 schema（4 个）先写、再写执行器与两轮回调；用 5 条指令（含模糊 / 错误）记成功率 ≥ 4/5，失败先看原始 `tool_calls` JSON；改属性 / 改名要支持 `Undo`。

## 1. 一句话结论

6 项任务 6/6 完成：编辑器 AI 助手从「能问答」升级为「能审查」——选中脚本即可拿到带行号输入、结构化问题清单、可点击定位 / 单条复制 / 排序展示、可导出 Markdown 报告；评测基线 4 雷 5 次全部检出（平均 100%，验收线「至少检出 2 个」）、行号 100% 精确、0 误报；测试 116 → 280；节奏仍是提前开工后一天集中做完（开工 1 天 / 7，计划窗口 2027-01-06 ~ 01-12 提前 8 天收尾），没达标的仍是开工天数（目标 ≥ 5 天）。

## 2. 任务与产出

> 口径（2026-12-22 起）：**不统计、不计算任何工时**（不填周工时 / 实际工时，也不做计划 vs 实际对比）。每日完成用时只记在本地 `笔记/每日记录.md`，不在周复盘汇总。

| 任务 | 状态 / 日期 | 产出 / 链接（commit、笔记、实测） |
|---|---|---|
| W4-01 读取选中脚本并准备审查输入 | ✅ 12-29 | 新增 `ScriptReviewInput.cs`（`NormalizeNewLines` 统一 `\n`；`CountLines` 空文本 0 行 / 末尾换行不额外算行；`BuildNumberedContent` 生成右对齐行号前缀 `N \| 原文`，空行只写 `N \|`；`Prepare` 产出路径 / 文件名 / 原文 / 带行号文本 / 行数 / 字符数 / token 估算 / 超预算标记；摘要 / 日志 / 预览文案）；`ContextPacker` 抽出 `TryReadSelectedScriptText` 共用读盘与错误文案；窗口「审查输入」区（摘要、折叠预览前 10 行、未选中黄色提示）、操作栏「审查选中脚本」按钮、菜单 `Tools/AI 助手/审查选中脚本`；实测 `BadExample.cs` 初始 33 行 / 1,072 字符 / 带行号 1,231 字符（约 616 tokens）；新增 `ScriptReviewInputTests` 30 个（116 → **146**）；记录 `docs/practice/W4-01-review-input-notes.md`；提交 `920e97f` + 文档 `d9fc03f` |
| W4-02 设计审查 Prompt 与输出 Schema | ✅ 12-29 | 新增 `ReviewPrompt.cs`（`System` 1,145 字符：角色 + 六类审查项 GC/内存、空引用、性能、命名与可读性、Unity 生命周期、热更边界 + 硬约束：只报有把握 / 必须引用左侧行号 / severity 仅高·中·低 / 每条 ≤ 80 字 / 最多 8 条 / 无问题 `[]` + 纯 JSON 数组 Schema `line/severity/issue/suggestion` + 不泄露答案的样例 + `BuildUserMessage`）；新增 `CodeReviewResult.cs`（`ReviewSeverity.Normalize` 中英文别名归一、`GetSortedIssues()` 严重度 → 行号、各计数）；新增 `ReviewResultParser.cs`（746 行自包含 JSON 游标：剥围栏 / 括号配对提取数组 / 逐条校验 / `line` 接受整数·整浮点·数字字符串 / severity 别名 / `[]` 成功 0 条 / 失败降级并保留 `RawText` + 中文原因）；窗口「审查选中脚本」变为真实审查请求（流式显示原始回复、成功缓存 `_lastReviewResult`、输出区与 Console 统计、降级 `[降级显示]`、受停止按钮控制）；新增 `ReviewPromptTests` 8 + `ReviewResultParserTests` 48 + 窗口 9 个（146 → **211**）；记录 `docs/practice/W4-02-review-prompt-notes.md`；提交 `0fe91e1` + 文档 `2e3b7b7` |
| W4-03 审查结果列表 UI 与定位 | ✅ 12-29 | 新增 `ReviewIssueLocator.cs`（`ResolveTarget` 行号钳制：越界 → 末行、`<1` → 第 1 行、0 行脚本 `CanLocate=false`；`LineTarget`；卡片 / 剪贴板 / 状态 / 日志纯函数文案；`TryOpenAtLine` 用 `AssetDatabase.LoadAssetAtPath<MonoScript>` + `AssetDatabase.OpenAsset(script, line)` 跳行，失败写 `路径:行号` 到剪贴板兜底 + Warning）；窗口「审查结果」区五状态（无结果 / 审查中 / 降级 / 0 条 / N 条），问题卡片 `【高】第 N 行 / 问题 / 建议`（`wordWrap`、`richText=false`），点卡片或「定位」打开脚本跳行、右侧「复制」写剪贴板并 1.5 秒「已复制 ✓」，底部显示定位状态；`ResetReviewResultState` 统一清理；新增 `ReviewIssueLocatorTests` 36 个（211 → **247**）；记录 `docs/practice/W4-03-review-list-notes.md`；提交 `e839aba` + 文档 `7af5b25` |
| W4-04 用埋雷测试脚本做评测 | ✅ 12-29 | `BadExample.cs` 删除类头说明与 4 处「雷 N」答案注释（33 → 26 行 / 673 字符），4 雷行号重定位为 L8 公共字段命名 / L14 `_target` 未判空 / L16 每帧 `new List` / L19 每帧 `GetComponent`；用与窗口同一套 `ReviewPrompt.System` + `BuildUserMessage` + `ReviewResultParser` + 同请求体（`stream=false`、`max_tokens=1024`）跑 5 轮有效评测：**每轮 4/4（平均检出率 100%，20/20 格）、行号 20/20 精确、误报 0/21、额外合理建议 1 条（第 4 轮 L22）、解析降级 0**；严重度：雷 3 高 5/5、雷 1 中 4 / 高 1、雷 2 中 5/5、雷 4 低 5/5；中途 2 次 `HTTP 500 internal_error` 退避重跑；`prompt_tokens=852`（估算 1,020）；记录 `docs/practice/W4-04-eval-record.md`；提交 `1494d74` + `65dde44` |
| W4-05 导出审查报告与修复建议 | ✅ 12-29 | 新增 `ReviewReportBuilder.cs`（`BuildReport`：标题 + 元信息（生成时间 / 脚本 / 行数 / 模型）+ 概览 + 问题清单表 + 逐条修复前后对比；`BuildIssueList` 紧凑清单；时间戳文件名 / 统计 / 导出与复制文案；表格单元格 `\|` 与换行转义；「修复前」取脚本原文对应行、越界 / 空行 / 缺原文写明原因不编造；「修复后」标为建议方向）；新增 `ReviewReportWriter.cs`（`TryExport` 写项目根目录 `review-report-yyyyMMdd-HHmmss.md` 与 `review-report.md`，UTF-8 无 BOM，失败返回中文原因不抛异常）；窗口结果列表下方新增「导出报告 (.md)」「复制报告」「复制问题清单」按钮行 + 状态行 + 1.5 秒「已复制 ✓」，`.gitignore` 忽略 `/review-report*.md`；`minSize` 440×580；新增 `ReviewReportBuilderTests` 28 + `ReviewReportWriterTests` 5（247 → **280**）；离线校验 48 项断言全过；记录 `docs/practice/W4-05-export-report-notes.md`；提交 `5062146` + 文档 `ae38f3b` |
| W4-06 第 4 周复盘与 AGENTS.md 更新 | ✅ 12-29 | 本篇 `docs/weekly/week4.md`（量化数据：5 轮评测 4/4、检测 100%、行号 100%、误报 0、测试 116 → 280）；`AGENTS.md` 升 **v0.4**（新增 §9 评测基线；已知坑补答案注释 / 模型输出需程序归一与排序 / 富文本尖括号 / 报告落盘与表格转义 / 评测期 500 重试 / 外部编辑器跳行）；`docs/ARCHITECTURE.md` 与 `README.md` 同步第 4 周完成状态；本次 W4-06 文档提交 |

- **开工天数：1 / 7**（12-29 一天集中完成；本周计划窗口 2027-01-06 ~ 01-12，属提前开工并提前收尾）。目标 ≥ 5 天未达，原因同前几周：任务拆分小、已有前 3 周的规范与测试基础，AI 协作直接产出完整文件，一天内分 6 段把 6 项做完，没有主动分散到每天。
- **本周提交**：12-29 共 **13 次**（截至 `e831318`），均已推送 `origin/main`——W4-01 ~ W4-05 各 2 次（代码 + 文档），W4-06 3 次（周复盘 / AGENTS 更新 + 提交数口径修正 + 文档收尾 `e831318`）；`65dde44` → `ae38f3b` → `eb3d3dc` → `4dc2620` → `e831318`。
- **本周交付物**：`Assets/Editor/Core/` 新增 `ScriptReviewInput.cs`、`ReviewPrompt.cs`、`CodeReviewResult.cs`、`ReviewResultParser.cs`、`ReviewIssueLocator.cs`、`ReviewReportBuilder.cs`、`ReviewReportWriter.cs` 及 `ContextPacker.cs` 共用读取；`Assets/Editor/UI/AIAssistantWindow.cs`（审查输入区、审查请求、审查结果列表与定位、报告导出与复制）；`Assets/Tests/Editor/` 新增 `ScriptReviewInputTests.cs`、`ReviewPromptTests.cs`、`ReviewResultParserTests.cs`、`ReviewIssueLocatorTests.cs`、`ReviewReportBuilderTests.cs`、`ReviewReportWriterTests.cs` 及 `AIAssistantWindowTests.cs` 更新（共 280 个测试）；`Assets/Scripts/Test/BadExample.cs`（26 行评测素材）；`docs/practice/W4-01 ~ W4-05` 五份记录、`docs/weekly/week4.md`、`AGENTS.md` v0.4、`docs/ARCHITECTURE.md`（§6.11 ~ §6.14、§7.14 ~ §7.20）、`README.md`。

### 本周关键数字

| 指标 | 结果 |
|---|---|
| 测试总数 | 116 → **280**（W4-01 +30、W4-02 +57、W4-03 +36、W4-05 +33；W4-04 不改代码） |
| 评测检出率 | **100%**（5 轮 × 4 雷 = 20/20 格；每轮 4/4；验收线「至少检出 2 个」） |
| 行号准确率 | **100%**（20/20 精确命中，无 ±1、无越界） |
| 误报 / 额外合理建议 / 解析降级 | **0 / 1 / 0**（5 轮共 21 条问题中 0 误报） |
| 评测请求用量 | `prompt_tokens=852`（估算 1,020，约 1.2 倍保守）；`completion_tokens` 208 ~ 291 |
| `BadExample.cs` | 33 → **26 行**、673 字符（带行号 797 字符）；4 雷：L8 / L14 / L16 / L19 |
| `AIAssistantWindow.cs` | 1105 → **1560 行**（minSize 440×540 → 440×580） |

## 3. 最大收获（能讲给别人听）

1. **评测（Eval）意识：AI 功能靠「感觉」不可靠，要有固定测试集和指标**：先去掉 `BadExample.cs` 里会泄露答案的「雷 N」注释，确认 4 个雷的新行号（L8 / L14 / L16 / L19），再预先写死评分口径（命中 = 语义 + 行号 ±1；与 4 雷无关但成立的建议算「额外合理建议」不计误报；解析降级单独记并保留在 5 轮里），用同一套 `ReviewPrompt.System` + `ReviewResultParser` 跑 5 轮——得到可复跑的数字：每轮 4/4、行号 20/20 精确、误报 0/21、额外合理建议 1 条（L22 `MovePosition` 在 `Update` 里调用的物理帧时机）、降级 0。**评测也暴露了「不稳定面」**：第 5 轮模型输出顺序是 14 → 19 → 16 → 8（同为「中」时顺序反了），雷 1 严重度「中」4 次 / 「高」1 次——所以「排序交给 `GetSortedIssues()`、严重度交给 `ReviewSeverity.Normalize`、行号交给 `ResolveTarget` 钳制」，不把模型输出当最终结果。局限也写清：1 个 26 行小文件、1 个模型、默认温度、5 次；换 Prompt / 换模型必须复跑同一素材对比。
2. **「让模型按格式答题」「让程序可靠收卷」「让结果可操作」是三层，各用不同手段**：W4-02 刻意让审查 Prompt 不复用三节 Markdown 的 `SystemPrompt`（格式冲突、不受窗口开关影响），要求纯 JSON 数组 `line / severity / issue / suggestion`（最多 8 条、无问题 `[]`）；解析侧不用 `JsonUtility`（顶层数组限制、无法逐条校验、`line` 类型不一），自写最小 JSON 游标（剥围栏、括号配对、逐条丢弃非法条目、`line` 接受整数 / 整浮点 / 数字字符串、severity 别名归一），只有找不到数组 / 截断 / 语法错 / 全部不合格才**降级为纯文本并保留原回复**——超长被截断也不会丢内容。W4-03 再把可操作做出来：排序缓存 `_sortedReviewIssues`（不在 `OnGUI` 每帧排序）、卡片把「定位 / 复制」放右侧、点卡片用 `AssetDatabase.OpenAsset(script, line)` 跳行，越界钳制到最后一行并注明、打不开就把 `路径:行号` 写剪贴板兜底；文案与钳制全部放纯函数（`ReviewIssueLocator` 36 个单测），Unity API 只留 `TryOpenAtLine` 一个调用点。W4-05 的报告同样拆成「纯函数生成（`ReviewReportBuilder`）+ 唯一落盘点（`ReviewReportWriter`）+ 窗口只传路径与剪贴板」。
3. **可核对与诚实比「看起来智能」重要**：报告的「修复前」只从 `ReviewInput.Content` 取原文（越界 / 空行 / 缺原文分别写明原因，绝不编造代码）；「修复后」如实标为模型给出的**建议方向**（Schema 只有 `suggestion` 文字，没有改后代码），并在概览里写明「不是可直接套用的完整改写，请人工核对后再改代码」；`BadExample.cs` 的答案注释在评测前就删掉而不是靠 Prompt 提醒模型别看；导出失败、定位失败都只写状态行 / Warning 并给兜底（剪贴板 / 原因），不抛异常、不弹阻塞对话框、不生成空报告。

## 4. 卡点与解决

| 卡点 | 怎么解决的 / 还没解决 | 以后怎么避免 |
|---|---|---|
| `BadExample.cs` 的「雷 N」注释与类头说明会把答案直接给模型（评测失真） | W4-04 删掉答案注释与类头 `///`（33 → 26 行），用 Git 历史/答案表对照；重新确认 4 雷行号 L8 / L14 / L16 / L19 后再评测 | **评测素材不写答案注释**；改素材后同步更新 `W4-04-eval-record.md` §2 答案表并复跑 |
| `JsonUtility` 不能解析顶层数组、也无法逐条校验 / 容忍 `line` 为字符串 | W4-02 自写 746 行容错 JSON 游标（`ReviewResultParser`）：剥围栏、括号配对提取数组、跳过非法条目、记录越界与未识别严重度、失败降级并保留原始回复 | 模型输出是「候选」不是「数据」：先写解析容错与降级，再写 UI；不依赖 `JsonUtility` 解析模型返回的数组 |
| 模型输出顺序 / 严重度不稳定（第 5 轮 14→19→16→8；雷 1 中 4 / 高 1） | 解析后由 `GetSortedIssues()` 按严重度 → 行号程序排序并缓存；严重度经 `ReviewSeverity.Normalize` 归一（中英文别名 31 组测试） | 不信任模型输出顺序与原始 severity 字符串；UI 只消费程序归一后的结果；评测表记录波动而不是要求每次一致 |
| 问题卡片 `richText` 误解析（模型输出 `List<Vector3>` 尖括号会被当富文本标签吞掉） | `GetIssueCardStyle` 设 `richText = false` + `wordWrap = true`，高度用 `CalcHeight` 预计算 | 展示模型原文的 `GUIStyle` 一律关 `richText`；不把模型输出当富文本拼色 |
| 外部编辑器跳行依赖 `Preferences > External Tools` 配置；脚本被删 / 改名 / 0 行脚本都会失败 | `ReviewIssueLocator` 钳制行号到最后一行 / 第 1 行并标注；`OpenAsset` 失败或找不到 `MonoScript` 返回中文原因，位置写剪贴板兜底 + Warning 日志 | 定位失败必须留「位置」兜底；`TryOpenAtLine` 不在 EditMode 单测里（避免启动外部编辑器），真实跳行靠窗口验收 |
| 报告 Markdown 表格被问题 / 建议里的竖线或多行撑破 | `EscapeTableCell` 折成单行并把 `\|` 转义；对比小节与清单用 `NormalizeInline` | 拼 Markdown 表格必须转义单元格的竖线与换行；测试断言里保留一条带 `\|` 与换行的用例 |
| 评测期间 DeepSeek 2 次返回 `HTTP 500 internal_error` | 评测脚本加对数退避重试（最多 3 次，间隔 3 秒）并记录 `attempts`，重跑后 5 轮全部 `attempts=1` 有效 | 瞬时 5xx 不当检出失败：评测记录保留失败次数与重试情况；不把重试后的样本重复计轮次 |
| 审查不截断、`max_tokens = 1024`、最多 8 条：长脚本 / 长 JSON 可能被截断 | 审查输入超 8,000 字符只黄色提示不截断；Prompt 用「最多 8 条 + 每条 ≤ 80 字」降低截断概率；截断时解析器走降级并保留原文 | 已知边界写入文档；后续若需大文件审查，先设计分段 / 预算，再改动 Prompt 与解析器 |
| `git push` 不稳定（`Empty reply` / 超时 / `Connection was reset`；12-29 多次重试后成功） | 清代理环境变量 + `-c "http.https://github.com.proxy="` + `-c "http.version=HTTP/1.1"` 直连重试；7897 代理当时未启动 | 推送失败先重试直连 HTTP/1.1；仍失败再确认代理端口是否在监听 |
| 使用 AI 助手前 Clash Verge 系统代理导致证书错误 | 关系统代理后直连正常（第 3 周已验证） | 每次实测前先确认系统代理已关；报错按「配置 → 直连 → 代理」分层排查 |

## 5. 下周调整（最多 3 条，可执行）

- [ ] **第 5 周第一动作：先做「只生成并显示脚本、不保存」（W5-01）**——输入 3 个真实需求（批量重命名、创建文件夹、检查缺失 Script），提示词要求输出单个 C# 文件（含 `using`、`MenuItem`、类名明确、无占位符、可编译），脚本显示在窗口并标出建议保存路径；先在 Unity 里编译通过再往下做。
- [ ] **安全护栏先于功能（W5-02 / W5-04）**：写文件前 `EditorUtility.DisplayDialog` 确认、只允许 `Assets/Editor/Generated`、同名覆盖单独提示、**生成的代码不自动执行**；工具执行改场景对象（改名 / 改属性 / 加组件）前 `Undo.RegisterCompleteObjectUndo`，找不到对象报错不硬改；5 条指令（含模糊 / 错误）成功率 ≥ 4/5，失败先看原始 `tool_calls` JSON。
- [ ] **沿用本周三条硬习惯**：改任何文案 / 常量 / Prompt / 接口全量 `Run All`（当前 280 个）；测试素材不放答案注释、评测先定口径再跑并写记录；用 AI 助手前关 Clash 系统代理；push 先直连 HTTP/1.1 重试，失败再换代理。

## 6. 需要 AI / 计划调整的事项

- **计划不用改**：第 4 周 6 项全部完成，第 5 周（生成 Editor 脚本与 Tool Calling，24h / 6 项）按原计划进行；第 5 周 README 已存在，直接按「W5-01 自然语言生成 Editor 脚本」开工。
- **第 5 周第一件事（可执行动作）**：读 `周计划/第05周-生成脚本与ToolCalling/README.md` 的 W5-01 节——做「只生成并显示脚本、不保存」的版本（输入需求 → 生成完整 Editor 脚本 → 显示并标出保存路径）；跑通后再加 W5-02 保存确认与目录护栏。
- **需要同步到状态卡的注意**：`AGENTS.md` 已升 **v0.4**——新增 §9「评测基线（W4-04 起）」（素材、当前基线数字、何时必须复跑、局限）；已知坑新增答案注释、模型输出需程序归一排序、`richText=false`、报告落盘与表格转义、评测期 500 重试、外部编辑器跳行；测试总数 280。当前 `BadExample.cs` 为 26 行无答案注释版本，**不要加回「雷 N」注释**。
- **遗留问题**：无（状态卡「⏳ 遗留问题」为空）；仅保留非阻塞事项——Excel「任务清单」W3-01 ~ W3-06、W4-01 ~ W4-06 待九思改「已完成」，环境提醒（Clash 系统代理、push 直连 / 代理切换）。

## 7. 验收对照

本周交付 / 验收标准（第 4 周 README 顶部）：
- [x] 问题列表含 `line / severity / issue / suggestion`——W4-02 Schema 四字段 + `ReviewResultParser` 逐条校验（48 个测试）；W4-03 卡片显示严重度 / 行号 / 问题 / 建议
- [x] 测试脚本 3 个问题至少检出 2 个——W4-04 实测 5 轮每轮 **4/4**（平均 100%，20/20 格）；行号 100% 精确、误报 0
- [x] 可导出 md 报告——W4-05 实测（九思验收）项目根目录生成 `review-report-yyyyMMdd-HHmmss.md` + `review-report.md`（概览 / 问题清单表 / 逐条修复前后对比），「复制报告」「复制问题清单」写入剪贴板
- [x] 问题列表可点击定位到脚本行——W4-03 `AssetDatabase.OpenAsset(script, line)` 跳行（越界钳制、失败剪贴板兜底）

W4-06 验收：
- [x] `docs/weekly/week4.md` 完成并有量化数据——本篇（5 轮评测、检出率 100%、行号 100%、误报 0、测试 116 → 280）
- [x] 评测结论写进 `AGENTS.md`——升 v0.4：§9 评测基线 + 已知坑 6 条
- [x] 下周（Tool Calling）准备明确 1 个第一动作——见第 6 节（先做只生成不保存的 W5-01）
- [x] 文档同步——`docs/ARCHITECTURE.md`（§4.7 第 4 周完成、§6.14、§7.19 / §7.20、时间线与测试数）与 `README.md` 已更新为第 4 周完成 / 280 测试
- [ ] Excel 已同步——「任务清单」W3-01 ~ W3-06、W4-01 ~ W4-06 改为「已完成」（不填工时）、「进度复盘」第 6 / 7 行待九思填写（AI 不直接改 Excel 状态）
