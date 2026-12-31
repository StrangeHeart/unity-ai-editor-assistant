# Unity 编辑器 AI 助手（unity-ai-editor-assistant）

在 Unity Editor 中接入大模型（LLM）的编辑器工具：用自然语言完成代码审查、生成 Editor 脚本，并通过 Tool Calling 驱动编辑器操作。

## 技术栈

- Unity 2022.3.17f1c1（2D 模板）
- C#（Editor 程序集）
- LLM API：兼容 OpenAI 接口的服务（DeepSeek / 通义千问等，第 2 周接入）

## 目录结构

```
Assets/              Unity 资源（脚本、场景、编辑器扩展）
  Editor/Core/        LLMClient、LLMConfig、LLMResult、SystemPrompt、ContextPacker、ScriptReviewInput、ReviewPrompt、CodeReviewResult、ReviewResultParser、ReviewIssueLocator、ReviewReportBuilder、ReviewReportWriter、ScriptGenerationPrompt、GeneratedScriptResult、GeneratedScriptParser、GeneratedScriptWriter、EditorToolDefinition、EditorToolDefinitions、ToolCall、ToolArguments、ToolInvocation、ToolExecutionResult、ToolConversation、ToolAgentPrompt、ToolExecutor、CodeBlockParser、SseParser、SseDownloadHandler
  Editor/UI/          AI 助手聊天窗口（含审查输入区、审查请求、审查结果列表与定位、报告导出与复制、工具调用区（W5-03 仅测试选择 / W5-04 确认后执行 + 结果回传）、脚本生成 / 保存确认与代码预览、代码块渲染与一键复制、底部「已到最底部」提示）、设置窗口
  Tests/Editor/       EditMode 测试（489 个）
  Scripts/Test/       BadExample.cs（W4-01 / W4-04 代码审查评测用埋雷脚本，26 行，4 个雷已去掉答案注释）
  Scenes/             默认场景 SampleScene
Packages/            包依赖清单（manifest.json）
ProjectSettings/     Unity 工程设置
docs/ARCHITECTURE.md 项目说明与架构（时间线 / 调用流程 / 每个脚本说明 / 扩展约定）
docs/weekly/         周复盘（week1.md、week2.md、week3.md、week4.md）
docs/practice/       练习与审查记录
.cursorignore        Cursor 索引排除 Unity 生成目录与工程文件
.gitignore           忽略 Library/Temp/Logs/UserSettings 等本机缓存
AGENTS.md            项目约定（AI 协作前必读）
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
**第 5 周进行中（脚本生成，2026-12-30 起）**：W5-01 自然语言生成 Editor 脚本——输入框写需求点操作栏「生成脚本」，用生成专用 System Prompt（1,076 字符：单个 `public class` + 类名与文件名一致 + 写全 using + `[MenuItem("Tools/...")]` + 无占位符 + 改场景 / 重命名 / 写文件前确认框与 Undo）流式请求（`max_tokens=4096`）；`GeneratedScriptParser` 提取代码、识别类名、给出建议保存路径 `Assets/Editor/Generated/{类名}.cs` 与五项检查（using / UnityEngine / UnityEditor / `[MenuItem]` / 无占位符）；窗口「脚本生成」区完整逐行显示全部代码并支持「复制脚本」；`finish_reason = "length"`（截断）或大括号不配平时按解析失败处理并保留原始回复，不展示 / 不复制半截脚本，记录见 `docs/practice/W5-01-gen-script-notes.md`。W5-02 生成脚本保存与安全护栏——新增 `GeneratedScriptWriter`（`InspectTarget` 两道目录护栏只允许 `Assets/Editor/Generated/{合法类名}.cs`，`TrySave` 未确认不覆盖、UTF-8 无 BOM、末尾补换行、自动建目录）；「脚本生成」区新增「保存到 Assets/Editor/Generated」按钮：护栏 → `EditorUtility.DisplayDialog` 确认（同名提示覆盖不可撤销、按钮「覆盖保存」）→ 写盘 → `AssetDatabase.Refresh()` 刷新编译，**不自动执行生成的脚本**；同时修正窗口布局（顶部说明默认折叠、窗口整体外层滚动、输出区固定 240~520px 高度并在末尾显示「—— 已到最底部（输出共 N 行 / M 字符）——」），记录见 `docs/practice/W5-02-save-guard-notes.md`。W5-03 工具 Schema 与 `tool_calls` 解析——新增 `EditorToolDefinition` / `EditorToolDefinitions` / `ToolCall`：定义 4 个编辑器工具（`create_object(prefabName, name, position)` / `rename_objects(keyword, prefix)` / `set_property(name, property, value)`（13 项属性枚举）/ `add_component(name, component)`）的中文 Schema 并导出仓库根 `tools.json`；`LLMClient.SendChatAsync` 支持可选 `toolsJson`（请求体追加 `"tools":[...],"tool_choice":"auto"`，不传时与旧请求体逐字节一致），`ParseResponse` 解析 `choices[0].message.tool_calls` 到 `LLMResult.ToolCalls`；窗口新增「工具调用（W5-03：只选择，不执行）」区与「测试工具选择」按钮，输入「把 Cube 改名」显示模型返回的 `rename_objects` 与参数 JSON，**不执行任何场景操作**（执行器与两轮回调在 W5-04），记录见 `docs/practice/W5-03-tool-schema-notes.md`。W5-04 本地工具执行器与多轮回调——新增 `ToolArguments`（手写最小 JSON 解析）、`ToolInvocation`（4 个工具参数校验）、`ToolExecutionResult`（回传模型的 tool 消息 JSON / ✓✗ 行 / 日志 / 统计）、`ToolConversation`（多轮 messages：system / user / assistant(`tool_calls`) / tool）、`ToolAgentPrompt`（执行用 System Prompt、`MaxToolRounds = 3`、确认框与全部文案）、`ToolExecutor`（**唯一改场景入口**：`create_object` / `rename_objects` / `set_property` / `add_component`，每次调用一个 Undo 组，找不到对象 / 组件 / 预制体 / 标签或参数非法只报错不改场景）；`LLMClient` 新增 `SendChatWithMessagesAsync` 与 `BuildMessagesRequestBody`；窗口「工具调用」区新增「执行 AI 操作」：每轮 tool_calls 先弹确认框 → `ToolExecutor` 执行 → 结果作为 `role:"tool"` 消息回传 → 模型继续或总结，最多 3 轮后不带 tools 强制总结，记录见 `docs/practice/W5-04-tool-executor-notes.md`。W5-05 端到端测试与失败护栏——用 5 条真实自然语言指令（多步改名 + 标记 static、创建 Player、给 Sphere 加 Rigidbody、模糊指令「把场景整理一下」、错误指令「把 Wall 的 static 设为 true」）真实接口试跑 5/5：`ToolAgentPrompt.SystemPrompt` 末尾补模糊 / 错误指令护栏（指令模糊、缺少对象名或工具做不了时不猜、不调工具，直接请用户补充）；`FormatCompletedStatus` / `FormatCompletedLog` 新增 `failedCount`，有失败调用时状态行写明「成功 X 个，失败 Y 个，失败调用未修改场景；成功的改动可 Ctrl+Z 撤销」；`ToolExecutor.Execute` 失败或异常时用 `Undo.RevertAllDownToGroup` 回滚本次 Undo 组（部分修改不残留、失败不留空撤销记录），`set_property` 的 `tag` 先用 `InternalEditorUtility.tags` 校验（Unity 2022 赋未定义 tag 不抛异常、只打日志并静默不生效）；新增 `ToolExecutorTests` 18 个，复用 EditMode 测试运行器的临时场景真实调用 `ToolExecutor` 验证 4 工具执行、失败不改场景、一次 Ctrl+Z 整体撤销、失败不留空 Undo 组，记录见 `docs/practice/W5-05-e2e-failure-notes.md`。**489 个 EditMode 测试全绿**。
