# W4-05 导出审查报告与问题清单（review-report.md + 一键复制）记录

> 日期：2026-12-29 ｜ 对应代码：`5062146` ｜ 任务：第 4 周 · W4-05「导出审查报告与修复建议」

## 一、这一步要解决什么

W4-03 让审查结果在窗口里「可点击、可单条复制」，但审查结论还缺一份**能归档、能分享、能贴进作品集**的产物。W4-05 补上「报告导出」：

1. 把最近一次成功审查的问题按「问题清单 + 修复前后对比建议」写成 Markdown 报告 `review-report.md` 到项目根目录，同时保留带时间戳的副本便于追溯；
2. 报告内容整齐可读：概览统计、问题清单表、逐条「修复前原文 vs 修复后建议方向」；
3. 窗口里支持「复制报告」「复制问题清单」一键写入剪贴板；
4. 边界清晰：无结果 / 解析降级 / 0 条问题不生成空报告；行号越界 / 空行 / 缺原文如实写明，不编造代码；写文件失败只提示不抛异常。

## 二、实现要点

### 1. 新增 `Assets/Editor/Core/ReviewReportBuilder.cs`（379 行）

全部为纯函数（不写文件、不碰 Unity API），把 `CodeReviewResult` + `ScriptReviewInput.ReviewInput` 拼成 Markdown：

| 成员 | 作用 |
|---|---|
| `LatestFileName = "review-report.md"` | 固定文件名（每次导出覆盖为最新一份） |
| `TimestampedPrefix` / `TimestampFormat` | 时间戳文件前缀 `review-report-` 与格式 `yyyyMMdd-HHmmss`（本地时间、补零、可直接排序） |
| `BuildTimestampedFileName(timestamp)` | `review-report-20261229-174530.md` |
| `FormatCountsSummary(result)` | `共 4 条问题（高 1 / 中 2 / 低 1）`；有未识别严重度追加 ` / 未识别严重度 U`；null → `未解析` |
| `BuildReport(result, input, generatedAt, model = null)` | 完整报告：`# 代码审查报告：{文件名}` + 元信息行（生成时间 ｜ 脚本 ｜ 行数 ｜ 模型，模型空白时省略）→ `## 概览`（脚本行数 / 字符数、审查结果统计、排序口径、解析提示[有跳过或越界时]、说明）→ `## 问题清单`（表 `\| # \| 严重度 \| 行号 \| 问题 \| 修复建议 \|`）→ `## 修复前后对比`（逐条：位置 / 问题 / 建议 + 修复前原文行 + 修复后（建议方向））；排序同 `GetSortedIssues()`（高 → 中 → 低、同行号升序）；无结果 / 降级 / 0 条返回空串 |
| `BuildIssueList(result, input)` | 紧凑清单（适合贴聊天 / 提交说明）：`{文件名} 审查问题清单：{统计}` + 每条 `N. 【严重度】路径:行号` + 缩进两行的 `问题：…` / `建议：…` |
| `FormatExportStatus` / `FormatExportLog` / `FormatExportFailedLog` | 窗口状态行与 Console 导出文案 |
| `FormatCopyReportLog` / `FormatCopyIssueListLog` | Console 复制文案 |
| `AppendIssueComparison` / `AppendBeforeSnippet`（private） | 逐条对比小节；「修复前」只从 `input.Content` 取问题所在行原文（不调模型、不改写）；越界 → `第 N 行超出脚本范围（脚本共 L 行），无法提取对应源码。`；空行 → `第 N 行为空行，无对应源码。`；缺原文 → `缺少脚本原文，无法提取对应源码。`；「修复后」标注「建议方向」并输出 `issue.Suggestion`（空则 `（模型未给出建议）`） |
| `NormalizeInline` / `EscapeTableCell`（private） | 多行折成单行并 trim；表格单元格竖线转义为 `\|`，避免 Markdown 表格列错位 |

> 为什么「修复后」只写建议方向：审查 Schema（W4-02）只有 `line / severity / issue / suggestion` 四个字段，`suggestion` 是文字建议，不是改后代码；报告概览与每节都明确标注「不是可直接套用的完整改写，请人工核对后再改代码」，避免误导。

### 2. 新增 `Assets/Editor/Core/ReviewReportWriter.cs`（68 行）

整个导出功能里**唯一写文件**的地方：

- `TryExport(projectRoot, reportMarkdown, timestamp, out timestampedPath, out latestPath, out error)`：
  - 校验：根目录空 → `项目根目录为空`；报告空 → `没有可导出的审查报告内容`；
  - `Path.GetFullPath` 后依次写 `review-report-yyyyMMdd-HHmmss.md` 与 `review-report.md`，编码 `new UTF8Encoding(false)`（UTF-8 无 BOM）；
  - 成功返回两份完整路径；`IOException` 等异常捕获为 `写入报告文件失败：{ex.Message}`，**不向外抛**。
- 路径由调用方传入（窗口传项目根目录，测试传临时目录），不依赖 Unity API。

### 3. `AIAssistantWindow.cs`（1369 → 1560 行）

- **新增字段**：`_lastReviewModel`（本次审查模型名，写进报告元信息）、`_lastReviewExportStatus`（导出 / 复制状态行）、`_copiedExportKind`（`CopiedExportNone/Report/IssueList`）与 `_copiedExportFlashUntil`（1.5 秒「已复制 ✓」）。
- **导出按钮行**：`DrawReviewResultArea` 在有问题时（解析成功且 N > 0）末尾调 `DrawReviewExportBar()`：「导出报告 (.md)」（`ExpandWidth`）+「复制报告」（82px）+「复制问题清单」（96px），按钮下方显示 `_lastReviewExportStatus`；解析降级 / 0 条 / 尚无结果时整行不显示。
- **`ExportReviewReport()`**：用 `_lastReviewResult` / `_lastReviewedInput` / `_lastReviewModel` 调 `ReviewReportBuilder.BuildReport` → `ReviewReportWriter.TryExport(GetProjectRoot(), report, now, …)`；成功写状态行 + `Debug.Log(FormatExportLog)`，失败写 `导出失败：{error}` + `Debug.LogWarning(FormatExportFailedLog)`；不弹阻塞对话框。
- **`CopyReviewReport()` / `CopyReviewIssueList()`**：分别写完整报告 / 紧凑清单到 `EditorGUIUtility.systemCopyBuffer`，置 `_copiedExportKind` 与 1.5 秒计时，写状态行 + 对应 Console 日志；`OnEditorUpdate` 到期清理并重绘。
- **`GetProjectRoot()`**：`Application.dataPath` 的上一级（`Directory.GetParent`，异常或取不到时退回 `dataPath`）——报告写根目录而不是 `Assets/`，不触发 Unity 资源导入。
- **`ResetReviewResultState()`**：追加清空 `_lastReviewModel` / `_lastReviewExportStatus` / `_copiedExportKind` / `_copiedExportFlashUntil`；新审查与「清空」复用。
- **`ReviewSelectedScriptAsync`**：发请求前记录本次配置的 `model` 到 `_lastReviewModel`（取请求配置而非响应 `model`）。
- 头部说明、类注释、输出区 `[审查结果]` 提示同步补导出入口；`minSize` 440×540 → **440×580**。

### 4. 测试（247 → 280）

| 文件 | 用例数 | 覆盖 |
|---|---|---|
| `ReviewReportBuilderTests.cs`（新） | 28 | 时间戳文件名（格式 / 补零）；`BuildReport` 完整 Markdown 精确比较、模型段省略（null / 空白）、无解析提示省略解析行、跳过与越界生成解析提示、严重度 → 行号排序、表格竖线与换行转义、越界行不输出代码块、空行提示、`input` 为 null 降级、未知严重度、null / 降级 / 0 条返回空；`BuildIssueList` 格式 / 降级与 0 条空 / 折平换行；`FormatCountsSummary`；`FormatExportStatus` / `FormatExportLog` / `FormatExportFailedLog` |
| `ReviewReportWriterTests.cs`（新） | 5 | 双文件落盘且内容一致、UTF-8 无 BOM、固定名覆盖且时间戳文件保留、空报告失败、空白根目录 / 非法路径失败返回中文原因（临时目录测试，`finally` 清理） |

测试总数：**247 → 280**。

### 5. `.gitignore`

追加 `/review-report*.md`：导出产物写到仓库根，不入库。

## 三、离线校验

- 离线编译预检（`Check.csproj`：netstandard2.1 / C# 9，引用全部 `Assets/Editor` 与 `Assets/Tests/Editor` + Unity 2022.3 DLL）：**0 warning / 0 error**。
- `.scratch/w4-05-verify` 控制台程序直接用真实 `BadExample.cs` 调 `ReviewReportBuilder` 并落盘：**48 项断言全部通过**，确认 L8 / L14 / L16 / L19 原文行提取正确、排序正确（高 → 中 → 低）、越界 / 空行 / 转义 / 两份文件落盘与覆盖正常。

## 四、验收步骤与结果（2026-12-29，九思在 Unity 中验证通过）

1. Unity 重新导入后 Console **0 error / 0 warning**；Test Runner → EditMode → Run All：**280 passed**。
2. 关掉 Clash 系统代理，Project 选中 `Assets/Scripts/Test/BadExample.cs`，打开 `Window/AI 助手` → 「审查选中脚本」，等结果列表出现。
3. 列表下方出现「导出报告 (.md)」「复制报告」「复制问题清单」；点「导出报告 (.md)」：窗口状态行显示 `已导出：review-report-YYYYMMDD-HHMMSS.md（同时更新 review-report.md）；共 N 条问题；M 字符。`；Console 输出 `[AI 助手] 已导出审查报告：F:\Projects\unity-ai-editor-assistant\review-report-….md（同时更新 F:\Projects\unity-ai-editor-assistant\review-report.md）；…`；打开项目根目录 `review-report.md` 可见标题 / 元信息 / 概览 / 问题清单表 / 逐条修复前后对比。
4. 点「复制报告」→ 按钮 1.5 秒「已复制 ✓」，粘贴为完整 Markdown；点「复制问题清单」→ 粘贴为紧凑清单；Console 分别输出 `已复制审查报告到剪贴板：…` / `已复制问题清单到剪贴板：…`。
5. 解析降级 / 0 条问题时按钮行不出现；点「清空」或重新审查后导出状态、复制提示不残留。

## 五、设计取舍与边界

| 事项 | 取舍 | 原因 |
|---|---|---|
| 文件命名 | 时间戳文件 + 固定名 `review-report.md` 各写一份 | 时间戳留历史可追溯；固定名方便「最新报告」引用与验收（任务要求 `review-report.md`） |
| 写盘位置 | 项目根目录（`Application.dataPath` 上一级），不入 `Assets/` | 不触发 Unity 资源导入；`.gitignore` 的 `/review-report*.md` 可直接忽略 |
| 「修复前」 | 直接取 `ReviewInput.Content` 对应行原文，不调用模型 | 原文可核对、不会编造；越界 / 空行 / 缺原文分别写明原因 |
| 「修复后」 | 如实标为模型建议方向（`suggestion` 文本），不生成改后代码 | 审查 Schema 没有改后代码字段；避免让读者误以为是可直接编译的改写 |
| 表格转义 | 单元格折成单行 + 竖线写 `\|` | 模型建议可能带 `|` 或多行，不转义会使 Markdown 表格错列 |
| 写文件 | 失败返回 false + 中文原因，窗口状态行 + Warning，不弹对话框 | 导出属辅助动作，不阻塞编辑器；失败原因可见 |
| 剪贴板 | 完整报告与紧凑清单分两个按钮 | 分享 / 提交通常用紧凑清单，归档 / 粘贴到文档用完整报告 |
| 无内容时 | 空结果 / 降级 / 0 条返回空串且不显示按钮行 | 不生成只有标题的空报告 |

**边界**：报告不含 API Key 与完整提示词原文；模型名取本次请求配置（不读响应 `model`）；同一秒内重复导出会覆盖同名时间戳文件；`review-report.md` 被 `.gitignore` 忽略，不会进入版本库；报告导出与按钮交互需在 Unity 窗口手工验收（纯逻辑由 33 个新增测试覆盖）。

## 六、下一步

- W4-06：第 4 周复盘 `docs/weekly/week4.md`（量化数据：4 雷 100% 检出 / 0 误报 / 行号 100%、测试 116 → 280），把评测结论写进 `AGENTS.md`（升 v0.4），并准备第 5 周 Tool Calling。
