# Unity 编辑器 AI 助手（unity-ai-editor-assistant）

在 Unity Editor 中接入大模型（LLM）的编辑器工具：用自然语言完成代码审查、生成 Editor 脚本，并通过 Tool Calling 驱动编辑器操作。

## 功能清单（v1 草稿）

> W5-06 整理的草稿（对应 `54bc03b` / 489 个测试），W6-01 追加第 13 项（对应 `e7b9730` / 519 个测试），W6-02 追加第 14 项（对应 `b4a3b0f` / 556 个测试）；第 6 周 W6-03 写项目叙事时在此基础上补截图、架构图与三步安装说明。

| # | 功能 | 你能做什么 | 入口 | 状态 |
|---|---|---|---|---|
| 1 | 对话提问 | 输入问题 → 流式逐字显示回复 → 结束显示 token 用量；失败有中文原因与退避重试；请求可随时停止并保留已输出内容 | 窗口 `Window/AI 助手`「发送 / 停止」 | ✅ W1 ~ W3 |
| 2 | System Prompt 与固定输出结构 | 默认带固定三节输出（`## 结论` → `## 代码` → `## 注意事项`），窗口开关可对比有无 System Prompt | 窗口开关「使用 System Prompt」 | ✅ W3-03 |
| 3 | 上下文打包 | 附上 Project 选中的 `.cs` 脚本（8,000 字符预算截断 + token 估算 + 截断提示） | 窗口开关「附上选中的 .cs 脚本」 | ✅ W3-04 |
| 4 | 代码块渲染与一键复制 | 回复里的 ``` 代码块带标题栏与「复制代码」（只复制正文，不含围栏） | 输出区代码块 | ✅ W3-05 |
| 5 | 代码审查 | 选中 `.cs` → 带行号审查输入 → 结构化问题清单（高 / 中 / 低、可点击定位到行、单条 / 全部复制）→ 导出 Markdown 报告（`review-report.md`）；解析失败降级纯文本并保留原回复 | 按钮「审查选中脚本」/ 菜单 `Tools/AI 助手/审查选中脚本` | ✅ W4-01 ~ W4-05 |
| 6 | 生成 Editor 脚本 | 自然语言描述需求 → 生成完整可编译的 Editor 脚本（单个 `public class` + using + `[MenuItem]`）→ 五项静态检查 + 逐行完整预览 + 复制；`finish_reason=length` / 大括号不配平按失败处理（不展示 / 不复制半截脚本） | 按钮「生成脚本」 | ✅ W5-01 |
| 7 | 生成脚本保存与护栏 | 只允许保存到 `Assets/Editor/Generated/{类名}.cs`；保存前必弹确认（同名提示覆盖不可撤销）；保存后 `AssetDatabase.Refresh()` 刷新编译，**不自动执行** | 按钮「保存到 Assets/Editor/Generated」 | ✅ W5-02 |
| 8 | Tool Calling 工具选择 | 4 个编辑器工具（`create_object` / `rename_objects` / `set_property` / `add_component`）的中文 Schema 与仓库根 `tools.json`；只展示模型选了哪个工具与参数，不改场景 | 按钮「测试工具选择」 | ✅ W5-03 |
| 9 | 自然语言操作场景（确认后执行） | 一句话让 AI 用工具改场景：每轮先弹确认框（工具名 + 参数）→ 本地执行 → 结果回传模型 → 继续或总结（最多 3 轮）；每次工具调用一个 Undo 组，Ctrl+Z 一次撤销；状态行写明成功 / 失败个数 | 按钮「执行 AI 操作」 | ✅ W5-04 / W5-05 |
| 10 | 失败护栏 | 模糊指令不猜、不调工具、直接追问；找不到物体 / 组件 / 预制体 / 标签或参数非法只报错不改场景；失败 / 异常自动回滚本次 Undo 组且不留空撤销记录 | 自动生效 | ✅ W5-05 |
| 11 | 配置与 Key 安全 | Key 三级优先（环境变量 / 设置页临时 Key 仅内存 / 仓库外本地配置），界面只显示掩码；`baseUrl` / `model` 可配置 | 菜单 `Window/AI 助手设置` | ✅ W2 |
| 12 | 测试与质量 | 556 个 EditMode 测试（请求体精确 JSON、SSE、解析容错、目录护栏、工具校验、真实执行器与 Undo、请求用量与费用估算等）；代码审查评测基线：4 雷 5 轮全部检出、行号 100% 精确、误报 0 | Unity Test Runner → EditMode → Run All | ✅ W2 ~ W6 |
| 13 | 请求参数与状态提示 | 设置页可改温度（0~2）/ 最大 token（64~8192）/ 超时（1~300 秒），应用后**无需重启即生效**；窗口顶部显示「就绪 / 请求中…（操作）/ 出错：原因」与当前参数摘要；请求日志第一行直接列出生效参数 | 菜单 `Window/AI 助手设置`「请求参数」区；窗口顶部状态条 | ✅ W6-01 |
| 14 | 请求用量与费用估算 | 每次请求结束记录模型 / 输入·输出 token（优先服务端 `usage`，缺失按字符粗估并标注）/ 耗时（含重试）/ 尝试次数 / 费用估算（DeepSeek 公开价目，仅供参考）；窗口底部固定显示最近一次请求的用量与费用，Console 同步打印；明细以 JSON Lines 追加到 `Logs/ai-assistant-requests.jsonl`（**不含 API Key / 请求头**） | 窗口底部「请求用量与费用估算」区；`Logs/ai-assistant-requests.jsonl` | ✅ W6-02 |

**适用对象**：Unity 编辑器开发 / 工具开发学习者，以及想给 Editor 加 AI 能力但不想让模型直接乱改工程的团队。**仅 Editor 程序集**，不进入 Player 构建。

**已知限制（草稿）**：只在 Windows + Unity 2022.3.17f1c1 上验证；仅兼容 OpenAI 风格接口（默认 DeepSeek）；工具集目前 4 个且顺序执行，不支持并行调用；生成脚本保存后靠 Unity 刷新编译，不自动执行；代码审查评测基线只覆盖 26 行小文件与单个模型；上下文打包超 8,000 字符只保留开头（截断不报错但有提示）。

**Roadmap（草稿）**：第 6 周——设置页与状态提示、日志 / token 成本估算、项目叙事式 README 与架构图、技术文章、2–3 分钟演示视频与 v1.0 Release；第 7 周——AI NPC 对话 Demo（加分作品）；之后——更多编辑器工具、工具开关、场景快照 / 回滚。

## 技术栈

- Unity 2022.3.17f1c1（2D 模板）
- C#（Editor 程序集）
- LLM API：兼容 OpenAI 接口的服务（DeepSeek / 通义千问等，第 2 周接入）

## 目录结构

```
Assets/              Unity 资源（脚本、场景、编辑器扩展）
  Editor/Core/        LLMClient、LLMConfig、LLMResult、LLMRequestSettings、RequestUsageRecord、RequestCostEstimator、RequestUsageLog、RequestUsageWriter、SystemPrompt、ContextPacker、ScriptReviewInput、ReviewPrompt、CodeReviewResult、ReviewResultParser、ReviewIssueLocator、ReviewReportBuilder、ReviewReportWriter、ScriptGenerationPrompt、GeneratedScriptResult、GeneratedScriptParser、GeneratedScriptWriter、EditorToolDefinition、EditorToolDefinitions、ToolCall、ToolArguments、ToolInvocation、ToolExecutionResult、ToolConversation、ToolAgentPrompt、ToolExecutor、CodeBlockParser、SseParser、SseDownloadHandler
  Editor/UI/          AI 助手聊天窗口（含顶部状态条与参数摘要（W6-01）、审查输入区、审查请求、审查结果列表与定位、报告导出与复制、工具调用区（W5-03 仅测试选择 / W5-04 确认后执行 + 结果回传）、脚本生成 / 保存确认与代码预览、代码块渲染与一键复制、底部「已到最底部」提示、底部「请求用量与费用估算」（W6-02））、设置窗口（含请求参数区）
  Tests/Editor/       EditMode 测试（556 个）
  Scripts/Test/       BadExample.cs（W4-01 / W4-04 代码审查评测用埋雷脚本，26 行，4 个雷已去掉答案注释）
  Scenes/             默认场景 SampleScene
Packages/            包依赖清单（manifest.json）
ProjectSettings/     Unity 工程设置
docs/ARCHITECTURE.md 项目说明与架构（时间线 / 调用流程 / 每个脚本说明 / 扩展约定）
docs/weekly/         周复盘（week1.md ~ week5.md）
docs/demo/           W5-06 demo v1 脚本、分镜与录制清单（视频 demo-v1.mp4 12-31 决定暂时跳过，需要时按清单录制）
docs/practice/       练习与审查记录
.cursorignore        Cursor 索引排除 Unity 生成目录与工程文件
.gitignore           忽略 Library/Temp/Logs/UserSettings 等本机缓存
AGENTS.md            项目约定 v1.2（AI 协作前必读）
tools.json           W5-03 工具 Schema 导出（4 个编辑器工具，缩进版，单测逐字符比对防漂移）
```

## 打开方式

Unity Hub → Projects → Add → 选择本目录（或在 `F:\Projects\unity-ai-editor-assistant` 中打开）。
编辑器版本：**2022.3.17f1c1**。

## 开发约定

- `Library/`、`Temp/`、`Logs/`、`UserSettings/` 不提交，由 Unity 自动生成。
- 任何 API Key、Token、本地密钥文件不得提交到仓库（已在 `.gitignore` 中忽略 `.env`、`*.env`、`secrets/`）。
- 每次提交粒度 = 一个完整任务；改代码前先 commit，方便回滚与 diff 审查。
- 完整的命名规范、目录边界、红线与验收标准见 [`AGENTS.md`](AGENTS.md)。
- 项目从建项以来的改动、代码调用流程与每个脚本的说明见 [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md)；每次任务收尾同步更新。

## 学习进度

本项目对应 8 周「Unity × AI」学习计划（2026-12-16 ~ 2027-02-09），
**第 1、2 周已完成（12-22 提前收官）**：编辑器内已跑通「提问 → 请求 → 回复 / 可读报错 / 可取消 / Key 安全存储」的最小闭环。
**第 3 周已完成（2026-12-25 ~ 12-26 提前完成，6/6）**：W3-01 接入 SSE 流式输出（回复逐字显示），W3-02「停止」主按钮（点击后中止请求、保留已输出内容、可再次发送），W3-03 System Prompt 与固定输出结构（`## 结论` → `## 代码` → `## 注意事项`，窗口开关可做有无对比，对比记录见 `docs/practice/W3-03-system-prompt-compare.md`），W3-04 上下文打包（选中 `.cs` 脚本后按 8,000 字符预算截断并拼到问题前，窗口显示字符 / token 估算与截断提示，实测记录见 `docs/practice/W3-04-context-pack-notes.md`），W3-05 输出区代码块渲染与一键复制（` ``` ` 代码块带 helpBox、等宽自动折行与标题栏，「复制代码」只复制正文不含围栏、按钮短暂显示「已复制 ✓」，记录见 `docs/practice/W3-05-code-block-notes.md`），W3-06 第 3 周复盘 `docs/weekly/week3.md` 与 `AGENTS.md` v0.3（已知坑补充 SSE 断行 / 空闲超时 / 上下文截断 / 嵌套 ScrollView 样式警告等）。
**第 4 周已完成（代码审查，2026-12-29 提前完成，6/6）**：W4-01 审查输入准备——窗口「审查输入」区随选中显示 `.cs` 文件名 / 总行数 / 字符数 / 带行号后 token 估算，可折叠预览前 10 行带行号文本（每行 `N | 原文`）；操作栏「审查选中脚本」按钮或菜单 `Tools/AI 助手/审查选中脚本` 读取全文（不截断，超 8,000 字符仅提示），记录见 `docs/practice/W4-01-review-input-notes.md`；`Assets/Scripts/Test/BadExample.cs` 已埋好 4 个雷作为评测素材（注释标「雷 N」，发给模型前需去掉）。W4-02 审查 Prompt 与输出 Schema——「审查选中脚本」升级为**真实审查请求**：固定六类审查项（GC/内存、空引用、性能、命名与可读性、Unity 生命周期、热更边界）的审查专用 System Prompt（不受「使用 System Prompt」开关影响），要求返回纯 JSON 数组 `line / severity / issue / suggestion`（最多 8 条，无问题 `[]`）；`ReviewResultParser` 容错解析（剥围栏与说明文字、逐条校验跳过非法条目、`severity` 别名归一、行号越界提示），成功输出 `共 N 条问题（高 X / 中 Y / 低 Z）` 并缓存结果，失败**降级为纯文本**并保留原始回复，记录见 `docs/practice/W4-02-review-prompt-notes.md`。W4-03 审查结果列表 UI 与定位——窗口「审查结果」区把问题按严重度排序展示为可点击卡片（`【高】第 N 行 / 问题 / 建议`），点击卡片或「定位」用 `AssetDatabase.OpenAsset` 打开外部脚本编辑器跳到对应行（越界钳制到最后一行并提示，打开失败把 `路径:行号` 写入剪贴板兜底），「复制」把「路径:行号 + 严重度 + 问题 + 建议」写入剪贴板；降级 / 0 条 / 审查中各有提示，记录见 `docs/practice/W4-03-review-list-notes.md`。W4-04 埋雷脚本评测——去掉 `BadExample.cs` 的答案注释（26 行、4 雷：`_target` 未判空 L14、每帧 `new List` L16、每帧 `GetComponent` L19、`public float moveSpeed` L8），用同一套审查 Prompt + 解析器对干净脚本跑 5 次真实审查：4/4 雷每轮全检出（平均检出率 100%、行号 100% 精确）、误报 0、额外合理建议 1 条、解析降级 0，记录见 `docs/practice/W4-04-eval-record.md`；W4-05 导出审查报告与问题清单——结果列表下方新增「导出报告 (.md)」「复制报告」「复制问题清单」，报告（概览 + 问题清单表 + 逐条修复前后对比）写到项目根目录 `review-report-yyyyMMdd-HHmmss.md` 与固定名 `review-report.md`（UTF-8 无 BOM，产物已 `.gitignore`），`复制报告` / `复制问题清单` 一键写剪贴板，记录见 `docs/practice/W4-05-export-report-notes.md`；W4-06 第 4 周复盘——`docs/weekly/week4.md`（5 轮评测 4/4 雷全检出、检出率 100%、行号 100%、误报 0、测试 116 → 280）与 `AGENTS.md` v0.4（新增 §9 评测基线与 W4 已知坑）。**280 个 EditMode 测试全绿**。
**第 5 周已完成（脚本生成 + Tool Calling，2026-12-30 ~ 12-31 提前完成，6/6）**：W5-01 自然语言生成 Editor 脚本（3 个真实需求全部五项检查通过、离线编译 0/0；截断 / 大括号不配平判失败）、W5-02 保存确认与目录护栏（只允许 `Assets/Editor/Generated/{类名}.cs`，确认后落盘并刷新编译，不自动执行）、W5-03 4 个编辑器工具的中文 Schema 与 `tools.json`（真实接口两轮 5/5 返回预期 tool call）、W5-04 本地工具执行器与多轮回调（确认框 → 执行 → 结果回传 → 最多 3 轮后强制总结，每次调用一个 Undo 组；真实接口 3 轮跑通）、W5-05 端到端 5 条自然语言指令试跑 **5/5**（含模糊指令直接追问、错误对象如实报错不改场景）+ 失败护栏（失败 / 异常回滚 Undo 组、失败不留空记录、状态行标出成功 / 失败个数）+ `ToolExecutorTests` 18 个（测试 280 → **489**）、W5-06 第 5 周复盘 `docs/weekly/week5.md`、demo v1 脚本与录制清单 `docs/demo/README.md`、本「功能清单（v1 草稿）」、`AGENTS.md` v1.0。各任务细节与实测见 `docs/practice/W5-01-gen-script-notes.md` ~ `W5-05-e2e-failure-notes.md`，调用流程见 `docs/ARCHITECTURE.md` §6.15 ~ §6.18。**489 个 EditMode 测试全绿**。
**第 6 周进行中（作品化，2026-12-31 开工）**：W6-01 设置页请求参数与窗口状态条——设置页新增温度 / 最大 token / 超时三项请求参数（存 `EditorPrefs`，应用后**无需重启即生效**），窗口顶部新增「就绪 / 请求中…（操作）/ 出错：原因」状态条与当前参数摘要，五条请求链路统一经 `LLMRequestSettings.CreateClient` 创建客户端，请求日志第一行直接列出生效参数（`temperature=…，max_tokens=…，超时=…s`）；测试 489 → **519**（`LLMRequestSettingsTests` 11 + `LLMClientTests` +14 + `AIAssistantWindowTests` +5）。细节见 `docs/practice/W6-01-request-settings-notes.md`，调用流程见 `docs/ARCHITECTURE.md` §6.19。
**第 6 周进行中（续）**：W6-02 请求用量统计、费用估算与请求日志——每次请求（对话 / 审查 / 生成脚本 / 工具选择 / AI 操作的每一轮与总结轮）记录模型、输入 / 输出 token（优先服务端 `usage`，缺失按字符粗估并标注）、耗时（含重试）、尝试次数与费用估算（`RequestCostEstimator` 按 DeepSeek 公开价目：`deepseek-chat` 2 / 8、`deepseek-reasoner` 4 / 16 元每百万 token，未知模型默认价）；窗口底部固定显示「请求用量与费用估算」（最近一次请求的耗时 / token / 费用约 ¥x，不再滚动滚走），Console 打印 `[AI 助手] 请求用量：…`，每条记录以 JSON Lines 追加到 `Logs/ai-assistant-requests.jsonl`（已 gitignore，**不含 API Key / 请求头**）；测试 519 → **556**（`RequestUsageLogTests` 26 + `RequestUsageWriterTests` 9 + `LLMClientTests` +2）。细节见 `docs/practice/W6-02-usage-cost-notes.md`，调用流程见 `docs/ARCHITECTURE.md` §6.20。**556 个 EditMode 测试全绿**。
