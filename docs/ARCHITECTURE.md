# 项目说明与架构（从建项到当前）

> 仓库：`unity-ai-editor-assistant`  
> 最后更新：2027-01-01 ｜ 对应代码状态：`b4a3b0f` ｜ 阶段：第 6 周完成（W6-01 ~ W6-06 完成，v1.0 已发布；共 556 个测试；第 1 ~ 6 周全部完成）  
> 维护约定：本文档只写**已经发生的事实**；每次任务收尾按 [§9 维护清单](#9-如何扩展本文档维护约定) 补充。新增/修改脚本、调用链、配置项、错误类型后必须同步本文件。

## 目录

| 章节 | 内容 | 什么时候看 |
|---|---|---|
| [1. 文档说明](#1-文档说明) | 用途、读者、约定 | 第一次读 |
| [2. 项目概览](#2-项目概览) | 目标、边界、技术栈 | 了解背景 |
| [3. 目录结构](#3-目录结构) | 每个目录 / 文件的用途 | 找文件 |
| [4. 改动时间线](#4-改动时间线从建项开始) | 建项至今每次提交改了什么 | 回顾 / 交接 |
| [5. 架构与模块职责](#5-架构与模块职责) | 分层、依赖、模块关系 | 改代码前 |
| [6. 代码调用流程](#6-代码调用流程) | 发送、配置、重试、取消、停止按钮、System Prompt、上下文打包、审查输入准备、审查请求与结果解析、审查结果列表与定位、审查报告导出、自然语言生成脚本与截断检测、生成脚本保存与目录护栏、工具 Schema 与 tool_calls 选择、本地工具执行与多轮回调、端到端失败护栏、设置页、请求用量与费用估算 | 调试 / 面试讲流程 |
| [7. 脚本说明](#7-脚本说明) | 每个脚本的职责、成员、调用关系 | 改某个脚本前 |
| [8. 配置、外部接口与日志](#8-配置外部接口与日志) | 配置文件、请求体、Console 日志 | 排查请求问题 |
| [9. 如何扩展本文档](#9-如何扩展本文档维护约定) | 补充模板与检查清单 | 每次任务收尾 |
| [10. 相关文档与术语](#10-相关文档与术语) | 链接、术语表 | 延伸阅读 |

---

## 1. 文档说明

- **目的**：把「项目怎么一步步长成现在这样」「代码之间怎么调用」「每个脚本负责什么」写清楚，作为开发、复盘、面试讲解和后续扩展的**单一事实文档**。
- **读者**：项目作者（九思）、协作 AI（Cursor / WorkBuddy 等）、以及后续查看作品集的面试官。
- **写法约定**：
  - 只写已提交、已验证的事实；计划中的内容写在周计划 / README，不写进本文档。
  - 不出现任何真实 API Key；配置示例统一写占位文字。
  - 章节编号保持稳定；新增内容优先**追加到对应表格末尾**，不要重排旧行。
- **怎么读**：
  - 第一次了解项目：§2 → §3 → §4 → §5。
  - 要改代码 / 改调用链：§5 → §6 → §7 对应脚本 → §9 清单。
  - 排查请求失败：§6.2 ~ §6.4 → §8。

---

## 2. 项目概览

**是什么**：在 Unity Editor 中接入大模型（LLM）的编辑器工具。已实现「在编辑器窗口里向 DeepSeek（OpenAI 兼容接口）流式提问并显示回复」「代码审查（选中脚本 → 结构化问题列表 → 点击定位 → 导出报告）」「自然语言生成 Editor 脚本（W5-01 生成 → 校验 → 显示 → 复制；W5-02 保存确认 → 目录护栏 → 写入 `Assets/Editor/Generated/` → 刷新编译）」三个闭环，以及 Tool Calling 全链路（W5-03 工具 Schema 与 `tool_calls` 解析；W5-04 确认后由本地执行器改场景 → 结果回传模型 → 多轮直到总结；W5-05 端到端 5 条指令试跑与失败护栏：模糊指令不猜不调工具、失败调用回滚 Undo 组、状态行标出成功 / 失败个数）。

**当前能力（截至 2027-01-01，第 6 周完成：W6-01 ~ W6-06 完成，功能到 W5-05 + W6-01 ~ W6-05 用量 / README / 技术文章 / v1.0 发布；W6-06 完成第 6 周复盘与发布数据；第 1 ~ 6 周全部完成，共 556 个测试）**：

- 菜单 `Window/AI 助手` 打开聊天窗口：输入问题 → **流式**请求（SSE，`stream:true`）→ 回复逐块追加显示 → 结束显示 token 用量；非流式 `SendChatAsync` 仍保留可用。
- **System Prompt 与固定输出结构**（W3-03）：请求默认带 `SystemPrompt.Default`（角色「Unity 资深工具工程师」+ 回答范围 + 硬约束 + 固定三节「`## 结论` → `## 代码`（` ```csharp ` 代码块）→ `## 注意事项`」）；窗口开关可关闭做对比（默认开启并持久化）；成功后 Console 打印结构检查结果。
- **上下文打包**（W3-04）：窗口「附上选中的 .cs 脚本」开关（默认开启并持久化）打开时，发送会读取 Project 窗口当前选中的 `.cs` 脚本，按单文件 ≤ 8,000 字符截断（优先在换行处切）后拼到 user message 前，并注明路径 / 用量 / 截断信息；窗口实时显示路径、字符与 token 估算及截断警告；选不中 / 非 `.cs` 时给出原因且不阻塞发送；成功后 Console 对照输出「估算 tokens」与服务端 `usage.prompt_tokens`。
- **代码块渲染与一键复制**（W3-05）：输出区按 ` ``` ` 围栏把回复分成普通文本与代码块；代码块带 helpBox 背景、标题栏（如 `C# 代码块 #1 · 7 行 · 128 字符`，未闭合追加 ` · 未闭合`）与「复制代码」按钮，正文用系统等宽字体（Consolas / Menlo 等）自动折行显示；复制只写代码正文（不含围栏与语言标记），按钮短暂显示「已复制 ✓」并打印 Console 日志；流式输出中未闭合的代码块同样实时显示与复制。
- **审查输入准备**（W4-01）：窗口「审查输入（W4-01）」区随 Project 选中自动显示当前 `.cs` 的文件名 / 总行数 / 字符数 / 带行号后的字符数与 token 估算，可折叠预览前 10 行带行号文本（每行 `N | 原文`，行号右对齐）；操作栏「审查选中脚本」按钮或菜单 `Tools/AI 助手/审查选中脚本` 读取选中脚本**全文**（不截断，带行号后超过 8,000 字符仅黄色提示）并在 Console 打印路径与行数；未选中 / 场景对象 / 文件夹 / 非 `.cs` / 读取失败时给出中文原因。
- **审查请求与结构化解析**（W4-02）：点「审查选中脚本」或菜单 `Tools/AI 助手/审查选中脚本` 会用**审查专用 Prompt**（`ReviewPrompt.System`，1,145 字符：固定六类审查项 + 硬约束 + 纯 JSON 数组 Schema `line / severity / issue / suggestion`，最多 8 条；不受「使用 System Prompt」开关影响）流式请求模型，输出区实时显示原始回复；结束后 `ReviewResultParser` 容错解析（可剥 ` ``` ` 围栏与前后说明文字、逐条校验并跳过字段不全条目、容忍尾逗号与 `line` 字符形式、`severity` 中英文别名归一为高 / 中 / 低、`[]` 视为 0 条成功、记录行号越界条数），成功时输出区与 Console 给出 `共 N 条问题（高 X / 中 Y / 低 Z）` 并把结果缓存到 `_lastReviewResult`（`GetSortedIssues()` 按严重度→行号排好序，留给 W4-03 列表 UI）；解析失败**降级为纯文本**，保留原始回复并标注 `[降级显示] …` 与中文原因，不丢内容。
- **审查结果列表与定位**（W4-03）：新增「审查结果（W4-03）」区，把解析出的问题按严重度（高 → 中 → 低、同行号升序）展示为可点击卡片（`【高】第 N 行 / 问题：… / 建议：…`，越界条目标注 `超出脚本范围`）；点击卡片或「定位」调用 `AssetDatabase.OpenAsset(script, line)` 打开脚本并跳到对应行（行号越界钳制到最后一行并提示；打开失败把 `路径:行号` 写入剪贴板兜底）；右侧「复制」把 `路径:行号 【严重度】 + 问题 + 建议` 写入剪贴板；解析降级 / 0 条 / 审查中各有提示，新审查与「清空」会重置列表。
- **埋雷脚本评测基线**（W4-04）：`Assets/Scripts/Test/BadExample.cs`（26 行，4 雷：`_target` 未判空 L14、`Update` 每帧 `new List` L16、每帧 `GetComponent` L19、`public float moveSpeed` L8）已去掉泄露答案的「雷 N」/ 类头注释；用同一套 `ReviewPrompt.System` + `ReviewResultParser` 跑 5 次审查（`deepseek-chat`）：**4/4 雷全部检出（平均检出率 100%、行号 100% 精确）、误报 0、额外合理建议 1 条、解析降级 0**，记录见 `docs/practice/W4-04-eval-record.md`。
- **审查报告导出与复制**（W4-05）：审查结果列表下方新增「导出报告 (.md)」「复制报告」「复制问题清单」按钮行（仅解析成功且有 N 条问题时显示）。导出把「标题 + 元信息（生成时间 / 脚本 / 行数 / 模型）+ 概览 + 问题清单表 + 逐条修复前后对比」写入**项目根目录**两份 UTF-8（无 BOM）文件：`review-report-yyyyMMdd-HHmmss.md`（带时间戳存档）与 `review-report.md`（固定名，最新一份）；「修复前」取脚本原文对应行（越界 / 空行 / 缺原文写明原因），「修复后」如实标为模型建议方向；「复制报告」把完整 Markdown 写入剪贴板，「复制问题清单」写入紧凑清单（标题 + 每条 `路径:行号 / 问题 / 建议`）；按钮 1.5 秒显示「已复制 ✓」，状态行与 Console 给出结果。报告产物已加入 `.gitignore`（`/review-report*.md`）。
- **自然语言生成 Editor 脚本**（W5-01）：在输入框写需求（如「批量给选中的物体加前缀」），点操作栏「生成脚本」→ 用**生成专用 System Prompt**（`ScriptGenerationPrompt.System`，1,076 字符：单个 `public class` + 类名与文件名一致 + 写全 using + 至少一个 `[MenuItem("Tools/...")]` + 无 TODO / 占位 + 改场景 / 重命名 / 写文件前 `EditorUtility.DisplayDialog` 确认并 `Undo.RegisterCompleteObjectUndo`）流式请求（`max_tokens=4096`，`finish_reason` 回填到 `LLMResult`）。回复由 `GeneratedScriptParser` 提取代码（优先 csharp 且含 `class` 的围栏块，兼容裸代码）、识别类名、给出建议保存路径 `Assets/Editor/Generated/{类名}.cs`，并做五项检查（using / `using UnityEngine;` / `using UnityEditor;` / `[MenuItem]` / 无占位符）。窗口「脚本生成」区显示类名、保存路径、行数 / 字符数、`✓ / ✗` 检查清单与**完整逐行等宽代码预览**（可滚动查看全部代码），支持「复制脚本」（1.5 秒「已复制 ✓」）与同名文件提醒；`finish_reason = "length"` 或大括号不配对时按解析失败处理并保留原始回复，**不展示 / 不复制半截脚本**；生成阶段**不写任何文件**（保存由 W5-02 按钮触发）。`Assets/Editor/Generated/` 已加入 `.gitignore`。
- **生成脚本保存与安全护栏**（W5-02）：「脚本生成」区新增「保存到 Assets/Editor/Generated」按钮，保存顺序固定为**护栏 → 确认 → 落盘 → 刷新**：`GeneratedScriptWriter.InspectTarget` 做两道目录护栏（只允许 `Assets/Editor/Generated/{合法类名}.cs`，拒绝绝对路径 / 盘符 / `..` / 子目录 / 非法文件名，再用 `Path.GetFullPath` 校验前缀，越界连确认框都不弹）→ `EditorUtility.DisplayDialog` 模态确认（新文件「保存」；同名文件提示「覆盖不可撤销」、按钮「覆盖保存」）→ `TrySave` 写盘（UTF-8 无 BOM、末尾补换行、自动建目录；目标已存在且未确认覆盖时拒绝）→ 成功后 `AssetDatabase.Refresh()` 触发导入编译；**不自动执行生成的脚本**，需从菜单手动运行。取消 / 拒绝 / 失败都不改磁盘，并写状态行与 Console。窗口顶部使用说明改为默认折叠的 `Foldout`、`OnGUI` 整体可纵向滚动；底部「输出」区固定自适应高度（240~520px，内部可滚动）并在末尾显示 `—— 已到最底部（输出共 N 行 / M 字符）——`。
- **工具 Schema 与 `tool_calls` 解析**（W5-03）：`EditorToolDefinitions` 定义 4 个编辑器工具（`create_object(prefabName, name, position)` / `rename_objects(keyword, prefix)` / `set_property(name, property, value)`（`property` 为 13 项枚举：`active`、`static`、`tag`、`layer`、`position.x~z`、`rotation.x~z`、`localScale.x~z`）/ `add_component(name, component)`）的中文 description 与 JSON Schema，导出仓库根 `tools.json`（单测逐字符比对防漂移）。`LLMClient.SendChatAsync` 新增可选 `toolsJson`，传入时请求体追加 `"tools":[...],"tool_choice":"auto"`（不传时与旧请求体逐字节一致），`ParseResponse` 解析 `choices[0].message.tool_calls` 到 `LLMResult.ToolCalls`（跳过残缺项；响应 `content` 为空也成功）。窗口操作栏下方新增「工具调用」区与「仅测试选择」按钮：输入指令（如「把 Cube 改名」）→ 非流式请求 → 展示模型返回的工具名与参数 JSON（`1. rename_objects` + `{"keyword": "Cube", "prefix": "Renamed_"}`），**不执行任何场景操作**；没有返回 tool call 时提示 `finish_reason` 并把原始回复追加到输出区。
- **本地工具执行器与多轮回调**（W5-04）：窗口「工具调用」区新增「执行 AI 操作」——模型返回 `tool_calls` 后先弹确认框（`确认执行 AI 操作`，列出每个工具名与参数 JSON，提示会改场景且可 Ctrl+Z 撤销），点「执行」后由 `ToolExecutor` 调用 Unity Editor API 真正改场景（4 个工具；每次调用合并为一个 Undo 组，Ctrl+Z 一次撤销；找不到物体 / 组件 / 预制体 / 标签或参数非法只报错不改场景），执行结果以 `{"ok","tool","message","affected"}` 作为 `role:"tool"` 消息经 `ToolConversation` 回传，模型继续请求工具或总结；最多 `ToolAgentPrompt.MaxToolRounds = 3` 轮工具调用，到上限后不带 tools 再请求一次强制总结。`LLMClient` 新增 `SendChatWithMessagesAsync(messagesJson, token, toolsJson, maxTokens)`（完整 messages 数组、与 `SendChatAsync` 共用重试循环）。工具区每条调用下方显示 `✓ / ✗` 结果行，输出区显示 `[模型第 N 轮]` / `[执行 #n]` / `[AI 总结]`；取消确认框则场景不变，停止保留已执行改动（可 Ctrl+Z 撤销）。
- **端到端测试与失败护栏**（W5-05）：用 5 条真实自然语言指令（正常多步、单步创建、加组件、模糊指令「把场景整理一下」、错误指令「把 Wall 的 static 设为 true」）真实接口试跑并记录（5/5）；`ToolAgentPrompt.SystemPrompt` 末尾补模糊 / 错误指令护栏（指令模糊、缺少对象名或工具做不了时不猜、不调用工具，直接请用户补充）；`FormatCompletedStatus` / `FormatCompletedLog` 新增 `failedCount`——有失败调用时状态行写明「成功 X 个，失败 Y 个，失败调用未修改场景；成功的改动可 Ctrl+Z 撤销」，无失败保持原文案；`ToolExecutor.Execute` 失败或异常时用 `Undo.RevertAllDownToGroup(undoGroup)` 回滚本次 Undo 组（异常前已做的部分修改不残留、撤销栈不留空记录）；`set_property` 的 `tag` 先用 `InternalEditorUtility.tags` 校验是否已在 Tag Manager 定义（Unity 2022 赋未定义 tag 不抛异常、只打日志并静默不生效）；新增 `ToolExecutorTests` 18 个，复用 EditMode 测试运行器打开的 untitled 临时场景真实调用执行器，覆盖 4 个工具执行 / 失败不改场景 / `Undo.PerformUndo` 一次撤销整个调用 / 失败不留空 Undo 组。
- **设置页请求参数与窗口状态条**（W6-01）：设置页新增「请求参数」区——温度（0~2 滑块，默认 1.0）、最大 token（64~8192，默认 1024）、超时（1~300 秒，默认 30），点「应用请求参数」写入 `EditorPrefs`（越界自动钳制并提示），另有「恢复默认请求参数」；窗口每次发请求前经 `LLMRequestSettings.CreateClient(config)` 重新读取参数创建 `LLMClient`，**改完无需重启 / 重编译，下一次请求立即生效**；五条请求链路（发送 / 审查 / 生成脚本 / 工具选择 / AI 操作）全部接入顶部状态条「就绪 / 请求中…（当前操作）/ 出错：原因」与当前参数摘要行（模型 · 温度 · 最大 token · 超时，`OnEnable` / `OnFocus` 刷新）；请求体末尾追加 `"temperature":0.5`（`null` 时不带该字段，旧请求体逐字节不变）；三条请求日志第一行输出生效参数 `temperature=…，max_tokens=…，超时=…s`；生成脚本请求 `max_tokens` 取 `max(设置值, 4096)`。
- **请求用量、费用估算与请求日志**（W6-02）：每次请求（对话 / 审查 / 生成脚本 / 工具选择 / AI 操作的每一轮与总结轮）结束后记录用量——模型、输入 / 输出 token（**优先用服务端 `usage`**，服务端没返回时按请求 / 回复字符数粗估并标注「按字符粗估」）、耗时（`LLMResult.DurationMilliseconds`，含重试与退避等待）、尝试次数、成功与否与费用估算（`RequestCostEstimator` 按 DeepSeek 公开价目估算：`deepseek-chat` 输入 2 / 输出 8 元每百万 token、`deepseek-reasoner` 4 / 16，未知模型按默认价并标「默认单价」）；窗口底部固定显示「请求用量与费用估算」区（最近一次请求的耗时 / 输入·输出·合计 token / 费用约 ¥x，放在外层滚动之外不随滚动滚走）；Console 同时打印 `[AI 助手] 请求用量：…`；每条记录以 JSON Lines 追加到 `{项目根}/Logs/ai-assistant-requests.jsonl`（`RequestUsageWriter`，UTF-8 无 BOM，`Logs/` 已在 `.gitignore`），**字段只有统计信息，不含 API Key 与请求头**；日志写入失败只打 Warning，不影响请求结果。
- **项目叙事 README 与实机截图**（W6-03）：仓库 `README.md` 重写为面向陌生人的项目叙事——一句话定位 + 「30 秒看懂」（是什么 / 给谁用 / 解决什么问题、四道闸门、四个可复现数字）→ 4 张 Unity 实机截图（`docs/images/01-main-window.png` 审查结果 + 底部用量、`02-tool-confirm.png` 确认框、`03-tool-summary.png` 执行后 Hierarchy / Inspector、两次 `set_property` 的 ✓ 结果与「AI 操作完成：共 3 轮模型请求，执行 3 个工具调用（可 Ctrl+Z 撤销）」、`04-generate-script.png` 脚本生成区）→ 功能清单 14 项（能做 / 入口 / 状态）→ Mermaid 架构图（窗口层 / 核心层 / 本地存储 / 外部节点）与「一次执行 AI 操作怎么走」→ 三步安装与配置（含拷 `Assets/Editor` 到已有工程）→ 4 个使用示例（审查 4 雷全中 / 生成脚本 / 确认后改场景 + 失败护栏 / 用量与 JSONL 日志）→ 测试与质量 → 10 条已知限制 → Roadmap → 文档导航 / 目录结构 / 开发约定 → 6 行学习进度；截图统一放 `docs/images/`，说明（每张画面、截法与脱敏要求）在 `docs/images/README.md`；本任务纯文档、无代码改动，测试仍为 556。
- **技术文章（掘金）**（W6-04）：2027-01-01 约 21:00 在掘金发布《模型只提议，程序做动作：我在 Unity 编辑器里给 AI 装了四道闸门》<https://juejin.cn/post/7725440102507905051>（作者 九思152；5 节：为什么做 / 架构三个唯一入口 / SSE 字节级难点 / Tool Calling 安全闭环 / 评测·用量与收获；约 1,926 汉字，配 2 张实机截图 01 / 03）；正文源稿 `docs/articles/w6-04-technical-article.md`、发布指南 `docs/articles/w6-04-publish-guide.md`（标题 / 摘要 / 标签 / 配图上传表 / 三平台步骤 / 检查清单），实现记录 `docs/practice/W6-04-article-notes.md`；README 增加「技术文章」入口，Roadmap W6-04 ✅、学习进度 4/6；纯文档、无代码改动，测试仍为 556。注意 `/spost/…` 是分享短链（404），规范链接一律用 `/post/…`；仓库已于 W6-05 转公开，文末 GitHub 链接对读者生效。
- **v1.0 发布与开源**（W6-05）：2027-01-01 打 tag `v1.0`、补 MIT `LICENSE` 与发布说明 `docs/release/v1.0.md`（GitHub Release 正文源稿：能做什么 / 四道闸门 / 556 测试等数字 / 三步上手 / 里程碑 / 已知限制），仓库由 private 转为 public 并发布 GitHub Release v1.0；仓库转公开是九思确认后执行，转公开前扫描密钥 / 本机路径 / 大文件；演示视频 W6-05 复核仍暂不录（按 `docs/demo/README.md` 需要时补录，不阻塞 v1.0）；无代码改动，测试仍为 556。
- **第 6 周复盘与发布数据**（W6-06）：`docs/weekly/week6.md`（第 1 ~ 6 周复盘齐全）记录 W6-01 ~ W6-06 产出与提交、量化数据（测试 489 → 519 → 556；代码提交 `e7b9730` +890 / −32、`b4a3b0f` +1,339 / −6；README 304 行 / 38 个本地链接 / 4 张截图；文章约 1,926 汉字；`docs/release/v1.0.md` 4,226 字符）、3 条收获、12 条卡点、发布数据快照（截至 2027-01-01 21:30：仓库 public / MIT、star 0 / fork 0 / watch 0 / open issue 0、1,830 KB / 210 个入库文件、68 次提交、Release v1.0 id `506495973`、traffic 浏览 1 次 / clone 0、掘金阅读数前台不显示待九思后台补录）、24h / 72h 观察口径与阈值、第 7 周决定（九思 2027-01-01 21:30 确认按原计划做 AI NPC 对话 Demo，备选方案保留触发条件）、验收对照；`README.md` 学习进度 6/6 与 Roadmap W6-06、`docs/weekly/` 导航；`AGENTS.md` 升 v1.6（验收项「写周复盘时」+ 已知坑「周复盘与发布数据口径」）；Excel「进度复盘」第 9 行写入最大收获 / 主要卡点 / 下周调整；无代码改动，测试仍为 556。
- 失败可读：超时 / 网络 / 401 / 402 / 429 / 5xx / 解析失败 / 未配置 / 取消，分类给出中文提示。
- 自动重试：对临时性错误按 1s、2s 退避重试，最多重试 2 次（共 3 次尝试）；流式下只在**尚未输出任何内容前**失败才重试。
- 请求可停止：请求中主按钮变为「停止」，点击后下一帧中止 UnityWebRequest 并保留已输出内容，按钮恢复后可立即再次发送；关闭窗口自动取消。
- API Key 安全存储：环境变量 / 设置页临时 Key（仅内存）/ 仓库外本地配置三级优先，另有旧位置回退；界面只显示掩码。
- 556 个 EditMode 测试全绿；不进入 Player 构建（仅 Editor 程序集）。

**边界与技术栈**：

| 项目 | 约定 |
|---|---|
| Unity | 2022.3.17f1c1（LTS），2D 模板，Built-in 渲染管线 |
| 语言 | C# 9 / .NET Standard 2.1，4 空格缩进，Allman 大括号 |
| 程序集 | 仅 Editor 侧：`Assets/Editor/`、`Assets/Tests/Editor/` 编入 `Assembly-CSharp-Editor`（无 asmdef） |
| 命名空间 | 根 `UnityAiAssistant`，当前使用 `UnityAiAssistant.Editor.Core`、`.UI`、`.Tests` |
| LLM 接口 | OpenAI 兼容 `/chat/completions`（默认 DeepSeek：`https://api.deepseek.com`、`deepseek-chat`） |
| 测试 | Unity Test Framework 1.1.33，EditMode 测试 |
| 依赖说明 | `com.boxqkrtm.ide.cursor`（Cursor 集成，生成 `.slnx` + SDK-style `.csproj`）；`.cursorignore` 排除 Unity 生成目录 |

**红线与规范**：见仓库根目录 [`AGENTS.md`](../AGENTS.md)（当前 v1.6）。本文档不重复红线全文，只在涉及脚本时提示注意点。

---

## 3. 目录结构

```
unity-ai-editor-assistant/
├─ Assets/
│  ├─ Editor/                       # 编辑器代码（不进入 Player 构建）
│  │  ├─ Core/                      # 纯逻辑与配置：不依赖 UI
│  │  │  ├─ LLMClient.cs            # 请求（普通 / 流式 SSE）、超时、重试、取消、响应解析；W6-01：可选 temperature / defaultMaxTokens、请求日志首行参数摘要；W6-02：三个 Send* 记录总耗时（DurationMilliseconds）
│  │  │  ├─ LLMRequestSettings.cs   # W6-01：请求参数设置（温度 / 最大 token / 超时，EditorPrefs）、钳制、CreateClient、摘要文案
│  │  │  ├─ RequestUsageRecord.cs    # W6-02：请求用量记录（场景 / 模型 / token / 耗时 / 尝试次数 / 成功 / 错误类别 / 费用）；优先服务端 usage，缺失按字符粗估
│  │  │  ├─ RequestCostEstimator.cs  # W6-02：费用估算（元）——DeepSeek 公开价目单价表（chat 2 / 8、reasoner 4 / 16，未知模型默认 2 / 8）
│  │  │  ├─ RequestUsageLog.cs       # W6-02：用量摘要 / Console 日志 / 耗时与费用格式 / JSON 行拼装（纯函数，无密钥字段）
│  │  │  ├─ RequestUsageWriter.cs    # W6-02：用量日志落盘——追加写 Logs/ai-assistant-requests.jsonl（UTF-8 无 BOM，失败返回中文原因）
│  │  │  ├─ LLMConfig.cs            # 配置读取/保存/校验/Key 安全/路径
│  │  │  ├─ LLMResult.cs            # 请求结果与错误分类；W6-02：DurationMilliseconds（总耗时）与 WithDuration
│  │  │  ├─ SystemPrompt.cs         # System Prompt 常量（角色/范围/约束/输出格式）与结构校验
│  │  │  ├─ ContextPacker.cs        # W3-04：选中脚本读取、预算截断、token 粗估、拼 user message
│  │  │  ├─ ScriptReviewInput.cs    # W4-01：审查输入准备——选中 .cs 全文、带行号文本、行数 / 字符统计
│  │  │  ├─ ReviewPrompt.cs         # W4-02：审查专用 System Prompt（六类审查项 + JSON Schema）与 user message 拼接
│  │  │  ├─ CodeReviewResult.cs     # W4-02：审查问题模型、severity 归一与排序、统计计数
│  │  │  ├─ ReviewResultParser.cs   # W4-02：审查回复容错 JSON 解析（剥围栏 / 逐条校验 / 失败降级）
│  │  │  ├─ ReviewIssueLocator.cs   # W4-03：问题定位与复制——行号钳制、卡片 / 剪贴板 / 日志文案、AssetDatabase.OpenAsset 跳行
│  │  │  ├─ ReviewReportBuilder.cs  # W4-05：审查报告与问题清单 Markdown 生成（概览 / 清单表 / 修复前后对比）与导出 / 复制文案
│  │  │  ├─ ReviewReportWriter.cs   # W4-05：报告落盘——项目根目录时间戳文件 + review-report.md（UTF-8 无 BOM，失败返回原因）
│  │  │  ├─ ScriptGenerationPrompt.cs # W5-01：脚本生成专用 System Prompt（单文件单类 / using / MenuItem / 无占位符 / 确认框与 Undo）与 user message
│  │  │  ├─ GeneratedScriptResult.cs  # W5-01：生成脚本解析结果（代码 / 类名 / 建议保存路径 / 行数 / 五项检查 / 原始回复）
│  │  │  ├─ GeneratedScriptParser.cs  # W5-01：生成回复解析——代码提取、类名与保存路径、五项检查、截断与大括号配平判定、文案
│  │  │  ├─ GeneratedScriptWriter.cs  # W5-02：生成脚本落盘——目录护栏（只允许 Assets/Editor/Generated/{类名}.cs）、覆盖保护、确认 / 保存 / 取消文案
│  │  │  ├─ EditorToolDefinition.cs   # W5-03：工具参数 Schema（ToolParameter：String / EnumString / NumberArray）与工具定义（EditorToolDefinition）
│  │  │  ├─ EditorToolDefinitions.cs  # W5-03：4 个编辑器工具定义（create_object / rename_objects / set_property / add_component）、SystemPrompt、tools JSON 导出
│  │  │  ├─ ToolCall.cs              # W5-03：模型返回的一次工具调用模型（Id / Name / ArgumentsJson）与工具选择状态 / 日志 / 输出区文案
│  │  │  ├─ ToolArguments.cs         # W5-04：手写最小 JSON 解析（对象 / 数组 / 转义 / 数字 / 布尔）与标量 / 数字数组取值
│  │  │  ├─ ToolInvocation.cs        # W5-04：4 个工具的参数解析与校验（未知工具 / 缺参 / 类型错误 / property 枚举 / position 三元组）
│  │  │  ├─ ToolExecutionResult.cs   # W5-04：一次工具调用结果（成功 / 失败 / 说明 / 受影响对象）与 tool 消息 JSON / ✓✗ 行 / 日志 / 统计
│  │  │  ├─ ToolConversation.cs      # W5-04：工具多轮对话 messages（system / user / assistant(tool_calls) / tool）拼接与转义
│  │  │  ├─ ToolAgentPrompt.cs       # W5-04：执行用 System Prompt、MaxToolRounds=3、确认框与全部状态 / 日志文案（W5-05：模糊指令护栏、失败计数文案）
│  │  │  ├─ ToolExecutor.cs          # W5-04：本地工具执行器（唯一改场景入口；4 个工具、每次调用一个 Undo 组、失败不改场景；W5-05：失败 / 异常回滚 Undo 组、tag 预校验）
│  │  │  ├─ CodeBlockParser.cs      # W3-05：按 ``` 围栏切分文本 / 代码块、语言显示名、标题与统计文案
│  │  │  ├─ SseParser.cs            # SSE 增量解析（字节缓冲 → Delta / Done 事件，纯逻辑）
│  │  │  └─ SseDownloadHandler.cs   # DownloadHandlerScript：收字节 → 喂解析器 → 事件入队
│  │  └─ UI/                        # EditorWindow 面板
│  │     ├─ AIAssistantWindow.cs           # 聊天窗口 Window/AI 助手（含顶部状态条与参数摘要（W6-01）、审查输入区、审查请求、审查结果列表与定位、报告导出与复制、工具调用区（W5-03 仅测试选择 / W5-04 确认后执行 + 结果回传 / W5-05 失败计数）、脚本生成 / 保存确认与代码预览、代码块渲染与复制、底部「请求用量与费用估算」（W6-02））
│  │     └─ AIAssistantSettingsWindow.cs   # 设置窗口 Window/AI 助手设置（W6-01：请求参数区——温度 / 最大 token / 超时 / 应用 / 恢复默认）
│  ├─ Tests/Editor/                 # EditMode 测试（556 个）
│  │  ├─ LLMClientTests.cs          # 42 个：请求体（含 stream:true / System Prompt / tools / 多轮 messages / W6-01 temperature）/ 响应解析（含 tool_calls）/ 错误体提取 / 参数日志摘要 / 构造校验 / W6-02 WithDuration 与 WithAttempts 保留耗时
│  │  ├─ LLMRequestSettingsTests.cs # 11 个：W6-01 钳制 / 摘要 / 默认值 / EditorPrefs 存取 / 恢复默认 / CreateClient 与请求体链路
│  │  ├─ RequestUsageLogTests.cs     # 26 个：W6-02 单价表与估算 / 用量记录（usage 优先 / 字符粗估 / 失败记 0）/ 摘要与 Console 日志 / 耗时与费用格式 / JSON 行与转义（无密钥字段）
│  │  ├─ RequestUsageWriterTests.cs  # 9 个：W6-02 追加写与自动建目录 / UTF-8 无 BOM / 路径解析 / 空记录与空路径失败 / 写失败不抛异常
│  │  ├─ LLMConfigTests.cs          # 3 个：配置文件读取与校验
│  │  ├─ LLMErrorHandlingTests.cs   # 16 个：状态码 / 中文提示 / 网络错误 / 重试判定
│  │  ├─ LLMConfigSecurityTests.cs  # 14 个：Key 优先级 / 保存删除 / 掩码 / 路径偏好
│  │  ├─ SseParserTests.cs          # 12 个：分块/跨块行/UTF-8 汉字跨块/usage/[DONE]/错误块
│  │  ├─ SystemPromptTests.cs       # 6 个：Prompt 要素 / 三节标题顺序 / 输出结构校验
│  │  ├─ ContextPackerTests.cs      # 24 个：路径判断 / 预算截断 / token 估算 / user message 拼接
│  │  ├─ CodeBlockParserTests.cs    # 18 个：围栏分段 / 未闭合块 / CRLF / 语言名 / 标题 / 代码块统计
│  │  ├─ ScriptReviewInputTests.cs  # 30 个：换行归一化 / 行数口径 / 带行号对齐 / 统计与文案 / 预算提示 / 预览
│  │  ├─ ReviewPromptTests.cs       # 8 个：审查 Prompt 要素 / 六类审查项 / Schema 字段 / 行号与条数约束 / user message 拼接
│  │  ├─ ReviewResultParserTests.cs # 48 个：正常数组 / 围栏 / 说明文字 / 各类降级 / 字段校验 / 行号容错 / severity 别名 / 排序与计数
│  │  ├─ ReviewIssueLocatorTests.cs # 36 个：行号钳制 / 定位状态与日志 / 卡片与剪贴板文案 / 复制日志
│  │  ├─ ReviewReportBuilderTests.cs # 28 个：报告全文 / 清单表转义 / 排序 / 越界与空行 / 降级空报告 / 问题清单 / 导出与复制文案
│  │  ├─ ReviewReportWriterTests.cs  # 5 个：双文件落盘 / 无 BOM / 覆盖 / 空报告 / 非法目录失败
│  │  ├─ ScriptGenerationPromptTests.cs # 12 个：生成 Prompt 要素 / 单文件单类 / MenuItem / 安全底线 / BuildUserMessage / MaxTokens
│  │  ├─ GeneratedScriptParserTests.cs  # 47 个：代码提取 / 类名 / 保存路径 / 五项检查 / 占位符 / 截断 / 大括号配平 / 文案
│  │  ├─ GeneratedScriptWriterTests.cs  # 19 个：目录护栏 / 越界与非法路径拒绝 / 新建落盘与无 BOM / 覆盖保护 / 确认与状态文案
│  │  ├─ EditorToolDefinitionsTests.cs  # 23 个：4 个工具定义 / 参数 Schema / 枚举与数组约束 / tools JSON（紧凑与缩进）/ tools.json 逐字符比对 / 转义与校验
│  │  ├─ ToolCallTests.cs           # 17 个：构造归一 / 内联与列表文案 / 选择状态与日志 / 无 tool call 与空指令文案
│  │  ├─ ToolInvocationTests.cs     # 25 个：4 个工具参数解析 / 未知工具与缺参 / 类型与枚举错误 / position 校验 / 字符串转义
│  │  ├─ ToolExecutionResultTests.cs # 10 个：tool 消息 JSON / 转义 / ✓✗ 行 / 日志 / 成功失败统计
│  │  ├─ ToolConversationTests.cs   # 20 个：system / user / assistant(tool_calls) / tool 消息拼接 / id 兜底 / 替换 system / 确认框文案 / W5-05 模糊指令护栏与失败计数文案
│  │  ├─ ToolExecutorTests.cs       # 18 个：在测试运行器临时场景真实调用 ToolExecutor——4 工具执行 / 失败不改场景 / Undo 一次撤销 / 失败不留空 Undo 组
│  │  └─ AIAssistantWindowTests.cs  # 29 个：主按钮（5）+ 停止文案（2）+ 上下文日志（3）+ 复制日志（2）+ 审查日志与提示文案（9）+ 输出区底部提示（3）+ W6-01 顶部状态条文案与类型映射（5）
│  ├─ Scripts/Test/BadExample.cs    # W4-01/W4-04：代码审查评测用埋雷脚本（26 行，4 个雷；W4-04 已去掉答案注释；运行时程序集）
│  └─ Scenes/SampleScene.unity      # 默认场景（未使用）
├─ Packages/manifest.json           # 包依赖（含 cursor 集成、test-framework 1.1.33）
├─ ProjectSettings/                 # Unity 工程设置（按红线不随意修改）
├─ docs/
│  ├─ ARCHITECTURE.md               # 本文档：项目说明与架构
│  ├─ weekly/                       # 周复盘：_template.md、week1.md、week2.md、week3.md、week4.md、week5.md、week6.md
│  ├─ demo/                         # W5-06 demo v1 脚本 / 分镜 / 录制清单（README.md；视频 demo-v1.mp4 12-31 决定暂时跳过，需要时按清单录制）
│  ├─ images/                       # W6-03 README 实机截图：README.md（截图清单与脱敏要求）+ 01-main-window.png / 02-tool-confirm.png / 03-tool-summary.png / 04-generate-script.png
│  ├─ articles/                     # W6-04 技术文章：w6-04-technical-article.md（正文源稿，5 节 / 约 1,926 汉字）+ w6-04-publish-guide.md（标题 / 摘要 / 配图上传表 / 三平台步骤 / 检查清单）
│  ├─ release/                      # W6-05 发布说明：v1.0.md（GitHub Release 正文源稿，同步用于仓库内发布说明）
│  └─ practice/                     # 第 1~5 周练习与记录
│     ├─ W1-04-prompts.md           # W1-04 A/B 提示词
│     ├─ W1-04-compare.md           # W1-04 A/B 对比结论
│     ├─ W1-04-review-sample.cs     # W1-04 审查练习素材（不参与编译）
│     ├─ W1-05-api-test.md          # W1-05 接口验证记录
│     ├─ w1-05-ask.ps1 / .sh        # W1-05 手动测试脚本（读旧版本地配置）
│     ├─ W2-05-review.md            # W2-05 代码审查记录（13 条 → 采纳 5 / 不采纳 8）
│     ├─ W3-01-sse-sample.txt       # W3-01 真实 SSE 原始抓包（curl -N，100 条 data:）
│     ├─ W3-01-sse-notes.md         # W3-01 SSE 结构分析与实现要点
│     ├─ W3-03-system-prompt-compare.md  # W3-03 有/无 System Prompt 对比记录
│     ├─ W3-04-context-pack-notes.md     # W3-04 上下文打包实测记录、设计要点与边界
│     ├─ W3-05-code-block-notes.md       # W3-05 代码块解析与一键复制：实现要点、验收与踩坑
│     ├─ W4-01-review-input-notes.md     # W4-01 审查输入准备：行号规则、实测数据、验收与边界
│     ├─ W4-02-review-prompt-notes.md    # W4-02 审查 Prompt 与输出 Schema：解析容错、降级策略、实测与边界
│     ├─ W4-03-review-list-notes.md      # W4-03 审查结果列表与定位：行号钳制、OpenAsset 跳行、复制与边界
│     ├─ W4-04-eval-record.md            # W4-04 埋雷脚本评测：答案表、评分口径、5 次结果、检出率与误报统计
│     ├─ W4-05-export-report-notes.md    # W4-05 审查报告导出：报告结构、写盘约定、转义与边界
│     ├─ W5-01-gen-script-notes.md       # W5-01 自然语言生成 Editor 脚本：Prompt / 解析 / 截断修正、试跑记录与边界
│     ├─ W5-02-save-guard-notes.md       # W5-02 生成脚本写入文件与安全护栏：目录护栏 / 确认框 / 落盘 / 界面修正与边界
│     ├─ W5-03-tool-schema-notes.md      # W5-03 工具 Schema 与 tool_calls 解析：4 个工具 / 请求体与解析 / 试跑记录与边界
│     ├─ W5-04-tool-executor-notes.md    # W5-04 本地工具执行器与多轮回调：参数解析 / 4 个工具执行与 Undo / 多轮 messages / 试跑与边界
│     ├─ W5-05-e2e-failure-notes.md      # W5-05 端到端测试与失败护栏：5 条指令试跑、模糊指令护栏、失败回滚 Undo 组、tag 预校验、ToolExecutorTests
│     ├─ W6-01-request-settings-notes.md # W6-01 设置页请求参数与窗口状态条：EditorPrefs 存参数、无需重启生效、状态条、日志首行参数摘要
│     ├─ W6-02-usage-cost-notes.md      # W6-02 请求用量统计、费用估算与请求日志：usage 优先 / 字符粗估、单价表、窗口底部摘要、jsonl 日志（无 Key）
│     ├─ W6-03-readme-notes.md          # W6-03 项目叙事 README：README 新结构、4 张实机截图（1920×1030 整屏 ×3 + 454×209 确认框特写）、Mermaid 架构图、链接与数字核对、设计取舍
│     ├─ W6-04-article-notes.md         # W6-04 技术文章：源稿 5 节结构、掘金发布（规范链接 / 2 张配图）、字数与数字核对、设计取舍
│     └─ W6-05-release-notes.md         # W6-05 v1.0 发布：发布材料（LICENSE / Release Notes）、tag、转公开、GitHub Release 与验证
├─ LICENSE                          # MIT 许可证（W6-05）
├─ AGENTS.md                        # 项目约定 v1.6（AI 协作前必读；§9 评测基线）
├─ README.md                        # 仓库说明与入口（W6-03 项目叙事：30 秒看懂 / 实机截图 / 功能清单 14 项 / Mermaid 架构图 / 三步安装 / 4 个示例 / 已知限制 / Roadmap；W6-04 技术文章入口；W6-05 许可证与 v1.0 发布入口；W6-06 学习进度 6/6）
├─ tools.json                       # W5-03：4 个工具 Schema 的缩进版导出（由 EditorToolDefinitions.BuildToolsJsonFileContent 生成，单测比对防漂移）
├─ .gitignore                       # 忽略 Library/Temp/Logs/UserSettings 等与导出 / 生成产物
└─ .cursorignore                    # 让 Cursor 索引时跳过 Unity 生成目录与工程文件
```

> 说明：`Library/`、`Temp/`、`Obj/`、`Logs/`、`UserSettings/` 等由 Unity 生成或属本机数据，不提交。`Assets/Editor/Generated/`（W5-02 起生成脚本的写入目录）与 `Generated.meta` 已加入 `.gitignore`，生成脚本属于本机产出，不入库。请求用量日志 `Logs/ai-assistant-requests.jsonl`（W6-02）也在 `Logs/` 下，随该目录忽略。

---

## 4. 改动时间线（从建项开始）

> 日期均为**实际提交日期**（与八周计划表里的「计划周日期」不同：第 2 周提前在 12-21 ~ 12-22 完成）。  
> 统计：截至 `6cfe5c0` 共 68 次提交（git 实际计数；第 1 周 8 次 + 第 2 周前环境准备 3 次 + 第 2 周 10 次 + 文档与口径 2 次 + W3-01 2 次 + W3-02 2 次 + W3-03 2 次 + W3-04 2 次 + W3-05 2 次 + W3-06 1 次 + W4-01 2 次 + W4-02 2 次 + W4-03 2 次 + W4-04 2 次 + W4-05 2 次 + W4-06 2 次 + W4-06 收尾 1 次 + W4-06 统计收尾 1 次 + W5-01 1 次 + W5-01 文档同步 1 次 + W5-02 1 次 + W5-02 文档同步 1 次 + W5-03 1 次 + W5-03 文档同步 1 次 + W5-04 1 次 + W5-04 文档同步 1 次 + W5-05 1 次 + W5-05 文档同步 1 次 + W5-06 文档 1 次（`1b2d2bd`）+ W6-01 1 次 + W6-01 文档 1 次（`be14e0f`）+ W5-06 demo 跳过文档 1 次（`849ee06`）+ W6-02 1 次（`b4a3b0f`），明细合计 60 次、另 3 次为早期明细遗漏；另有 W6-02 文档 `939a890` 与 W6-03 文档 `5498522` 各 1 次、W6-04 文档 `220df76` 1 次、W6-05 发布材料 `b675f0e` 1 次，合计 67 次；加 W6-05 回填提交 `6cfe5c0` 1 次，以 git 计数 68 次为准；W6-06 文档提交（本次）另计，含本次共 69 次。

### 4.1 总览

| 阶段 | 实际日期 | 提交数 | 关键结果 |
|---|---|---|---|
| 建项与第 1 周 | 2026-12-17 ~ 12-19 | 8 | Unity 工程、`.gitignore`、`AGENTS.md` v0.1、W1-04/W1-05 练习、第 1 周复盘 |
| 第 2 周前环境准备 | 2026-12-19 | 3 | `com.boxqkrtm.ide.cursor`、场景同步、`.cursorignore` |
| 第 2 周（最小闭环） | 2026-12-21 ~ 12-22 | 10 | EditorWindow、LLMClient、超时/重试、Key 安全存储与设置页、Code Review 修复、周复盘（8 次任务提交 + 2 次口径修正提交） |
| 本文档与口径 | 2026-12-22 | 2 | 新增 `docs/ARCHITECTURE.md` 并同步入口；周复盘模板不再统计工时 |
| 第 3 周（交互升级，完成） | 2026-12-25 ~ 12-26 | 11 | W3-01 SSE 流式输出（`SseParser`、`SseDownloadHandler`、`SendChatStreamAsync`、逐字显示，测试 40 → 53）；W3-02 停止按钮与请求取消（主按钮「发送 / 停止 / 正在停止…」切换、停止耗时日志，测试 53 → 60）；W3-03 System Prompt 与固定输出结构（`SystemPrompt` 常量 + 请求体 system 消息 + 窗口开关与结构检查，测试 60 → 69）；W3-04 上下文打包（`ContextPacker` 读取选中脚本、8k 预算截断 + 换行回退、token 粗估、拼到 user message 前、窗口状态提示与截断警告，测试 69 → 96）；W3-05 代码块渲染与一键复制（`CodeBlockParser` 围栏分段、等宽自动折行 + helpBox + 标题栏 + 复制按钮、未闭合块可复制，测试 96 → 116）；W3-06 第 3 周复盘 `docs/weekly/week3.md` 与 `AGENTS.md` v0.3 |
| 第 4 周（代码审查，完成） | 2026-12-29 | 13 | W4-01 审查输入准备（`ScriptReviewInput` 读取选中 `.cs` 全文、行号前缀文本、行数与字符统计、窗口「审查输入」区与「审查选中脚本」按钮 / 菜单入口、`ContextPacker` 抽共用读取、`BadExample.cs` 埋雷素材，测试 116 → 146）；W4-02 审查 Prompt 与输出 Schema（`ReviewPrompt` 六类审查项 + JSON 数组 Schema、`CodeReviewResult` / `ReviewSeverity` 归一与排序、`ReviewResultParser` 容错解析与失败降级、窗口接入审查请求与统计日志，测试 146 → 211）；W4-03 审查结果列表 UI 与定位（`ReviewIssueLocator` 行号钳制 + 卡片 / 剪贴板 / 日志文案 + `AssetDatabase.OpenAsset` 跳行、窗口「审查结果」区可点击卡片 + 定位 / 复制 + 降级 / 0 条 / 审查中状态，测试 211 → 247）；W4-04 埋雷脚本评测（`BadExample.cs` 去掉答案注释，5 次审查 4/4 雷全检出、平均检出率 100%、误报 0、行号 100%、记录 `W4-04-eval-record.md`）；W4-05 导出审查报告与问题清单（`ReviewReportBuilder` / `ReviewReportWriter`、窗口「导出报告 (.md)」「复制报告」「复制问题清单」、测试 247 → 280）；W4-06 第 4 周复盘（`docs/weekly/week4.md` 量化数据 + `AGENTS.md` v0.4 新增 §9 评测基线与已知坑）；W4-06 收尾（`e831318` 补全 §4.7 第 4 周 7 条文档 / 复盘提交行、校正 4 条提交时间并更新进度标记） |
| 第 5 周（脚本生成 + Tool Calling，完成） | 2026-12-29 ~ 12-31 | 11 | W4-06 统计收尾（`068d0f6` 对齐提交数统计、补全第 3 周 6 条缺失提交与「文档与口径」记录）；W5-01 自然语言生成 Editor 脚本（`ScriptGenerationPrompt` / `GeneratedScriptResult` / `GeneratedScriptParser`、`LLMResult.FinishReason` 与 `SendChatStreamAsync` 的 `maxTokens`、窗口「生成脚本」按钮与「脚本生成」结果区（类名 / 保存路径 / 五项检查 / 逐行代码预览 / 复制脚本 / 同名提醒）、`finish_reason=length` 与大括号不配平判失败，测试 280 → 339）；W5-01 文档同步（`923c481`：ARCHITECTURE / 练习记录 / README / `AGENTS.md` v0.5）；W5-02 生成脚本保存与目录护栏（`GeneratedScriptWriter` 两道目录护栏 + 覆盖保护、窗口「保存到 Assets/Editor/Generated」与确认框、`SaveGeneratedScript`、`GeneratedScriptParser` 文案更新；同时修正窗口顶部说明折叠 + 外层滚动 + 输出区固定高度与「已到最底部」提示，测试 339 → 361）；W5-03 工具 Schema 与 `tool_calls` 解析（`EditorToolDefinition` / `EditorToolDefinitions` / `ToolCall`、仓库根 `tools.json`、`LLMClient` 支持 `tools` / `tool_choice` 并解析 `tool_calls`、窗口「工具调用（只选择，不执行）」区与「测试工具选择」按钮，测试 361 → 411）；W5-04 本地工具执行器与多轮回调（`ToolArguments` / `ToolInvocation` / `ToolExecutionResult` / `ToolConversation` / `ToolAgentPrompt` / `ToolExecutor`、`LLMClient.SendChatWithMessagesAsync` 与 `BuildMessagesRequestBody`、窗口「执行 AI 操作」确认框 + 多轮循环 + 结果回传 + 最多 3 轮后强制总结，测试 411 → 469）；W5-04 文档同步（`b105251`：ARCHITECTURE / 练习记录 / README / `AGENTS.md` v0.8）；W5-05 端到端测试与失败护栏（`ToolAgentPrompt` 模糊指令护栏 + 完成文案失败计数、`ToolExecutor` 失败 / 异常回滚 Undo 组与 `tag` 预校验、`ToolExecutorTests` 18 个真实调用执行器，测试 469 → 489）；W5-05 文档同步（`54bc03b`：ARCHITECTURE / 练习记录 / README / `AGENTS.md` v0.9）；W5-06 第 5 周复盘（`docs/weekly/week5.md`、`docs/demo/README.md` demo v1 脚本与录制清单、`README.md` 功能清单 v1 草稿、`AGENTS.md` v1.0；本次 W5-06 文档提交不计入本行提交数） |
| 第 6 周（作品化，完成） | 2026-12-31 ~ 2027-01-01 | 10 | W6-01 设置页请求参数与窗口状态条（`LLMRequestSettings`：EditorPrefs 存温度 / 最大 token / 超时 + 钳制 + `CreateClient`；`LLMClient` 可选 `temperature` / `defaultMaxTokens`、请求日志首行参数摘要；设置页请求参数区；窗口顶部状态条与参数摘要；测试 489 → 519）；W6-02 请求用量统计、费用估算与请求日志（`RequestUsageRecord` / `RequestCostEstimator` / `RequestUsageLog` / `RequestUsageWriter`：优先服务端 usage、缺失按字符粗估、按 DeepSeek 公开价目估算费用、追加写 `Logs/ai-assistant-requests.jsonl` 且不含 Key；`LLMResult.DurationMilliseconds` 与 `WithDuration`、`LLMClient` 三个 `Send*` 记录总耗时（流式重试循环抽成 `SendChatStreamWithRetryAsync`）；窗口底部固定显示最近一次请求的耗时 / token / 费用估算，五条链路 6 处调用 `RecordRequestUsage`；测试 519 → 556）；W6-03 项目叙事 README 与实机截图（仓库 `README.md` 重写为 30 秒看懂 / 4 张实机截图 / 功能清单 14 项 / Mermaid 架构图 / 三步安装 / 4 个示例 / 已知限制 / Roadmap；新增 `docs/images/` 4 张截图与 `docs/images/README.md`、`docs/practice/W6-03-readme-notes.md`；无代码改动，测试仍 556；W6-04 技术文章（掘金发布《模型只提议，程序做动作：我在 Unity 编辑器里给 AI 装了四道闸门》<https://juejin.cn/post/7725440102507905051>；新增 `docs/articles/` 源稿与发布指南、`docs/practice/W6-04-article-notes.md`；README / ARCHITECTURE / AGENTS v1.4 同步；无代码改动，测试仍 556；W6-01 文档、W5-06 demo 跳过文档、W6-02 文档、W6-03 文档与 W6-04 文档提交均不计入本行提交数）；W6-05 v1.0 发布（新增 MIT `LICENSE` 与 `docs/release/v1.0.md` Release Notes 源稿、打 tag `v1.0`、仓库转公开并发布 GitHub Release；演示视频暂不录；无代码改动，测试仍 556）；W6-06 第 6 周复盘（新增 `docs/weekly/week6.md`：发布数据快照 + 24h / 72h 观察口径 + 第 7 周决定「按原计划做 AI NPC 对话 Demo」；`README.md` 学习进度 6/6、`AGENTS.md` v1.6、`docs/ARCHITECTURE.md` 同步；无代码改动，测试仍 556）；本行 10 次 = W6-01 2 + W5-06 收尾 1 + W6-02 2 + W6-03 1 + W6-04 1 + W6-05 2 + W6-06 1） |

### 4.2 建项与第 1 周（2026-12-17 ~ 12-19）

| 提交 | 时间 | 任务 | 改动要点 | 影响文件 |
|---|---|---|---|---|
| `ea40627` | 12-17 20:13 | 建项 | 初始化 Unity 2022.3.17f1c1 2D 工程；加 `.gitignore`（Library/Temp/Logs/UserSettings 等）与 README | 工程骨架、`.gitignore`、`README.md` |
| `f4d43a2` | 12-17 20:38 | W1-03 | 定稿 `AGENTS.md` v0.1：环境、命名、目录边界、红线与验收标准 | `AGENTS.md` |
| `d1bf5b8` | 12-17 20:46 | W1-04 | 添加代码审查练习素材、A/B 提示词与对比模板 | `docs/practice/W1-04-*` |
| `2495882` | 12-17 21:22 | W1-04 | 填写 A/B 对比笔记（A 版 9 条散文 vs B 版 10 条 JSON，B 版行号整体 -5 偏移等差异） | `docs/practice/W1-04-compare.md` |
| `27a8a3d` | 12-19 20:40 | W1-05 | 添加 API Key 说明与 curl 测试脚本（从 `UserSettings/ai-assistant.local.json` 读 Key） | `docs/practice/W1-05-api-test.md`、`w1-05-ask.sh` |
| `e8c296b` | 12-19 21:03 | W1-05 | 脚本去掉 Python 依赖，新增 PowerShell 版（TLS 1.2、绕过系统代理、BOM 处理） | `docs/practice/w1-05-ask.ps1`、`.sh` |
| `d738d6f` | 12-19 21:21 | W1-06 | 新增周复盘模板与第 1 周复盘初稿 | `docs/weekly/_template.md`、`week1.md` |
| `17f86a6` | 12-19 21:30 | W1-06 | 补全第 1 周复盘（任务 / 工时 / 收获 / 卡点 / 调整） | `docs/weekly/week1.md` |

**这一阶段做成了什么**：工程与仓库就位、协作规范写成 `AGENTS.md`、用「同一段坏代码 A/B 提示词」验证了「输出格式决定可检查性」、用 curl 验证 DeepSeek 接口与 Key 读取方式、沉淀了第 1 周复盘。此时**还没有任何 C# 业务代码**。

### 4.3 第 2 周前环境准备（2026-12-19 晚）

| 提交 | 时间 | 改动要点 | 影响文件 |
|---|---|---|---|
| `c66e522` | 12-19 22:49 | 接入 Cursor 编辑器集成包 `com.boxqkrtm.ide.cursor`：自动生成 `.slnx` 与 SDK-style `.csproj`，解决 Cursor 中 C# 语言服务与「无 .sln/.csproj」问题（需 .NET SDK ≥ 9，本机已装 10.0.405） | `Packages/manifest.json`、`Packages/packages-lock.json` |
| `eecd929` | 12-19 23:36 | 同步 Unity 2022.3 重存的 `SampleScene` 与 `SceneTemplateSettings` | `Assets/Scenes/*`、`ProjectSettings/SceneTemplateSettings.json` |
| `4b090b9` | 12-19 23:41 | 添加 `.cursorignore`：排除 `Library/Temp/Obj/Logs/UserSettings/Build` 与 `*.csproj`、`*.slnx` | `.cursorignore` |

### 4.4 第 2 周：最小闭环（2026-12-21 ~ 12-22）

| 提交 | 时间 | 任务 | 改动要点 | 影响脚本 / 文件 |
|---|---|---|---|---|
| `9cef567` | 12-21 15:13 | W2-01 | 创建聊天窗口骨架：菜单 `Window/AI 助手`，输入框 + 字数、发送 / 清空（空输入禁用）、可滚动输出区；发送先 `Debug.Log` 占位 | `Assets/Editor/UI/AIAssistantWindow.cs` |
| `56f2817` | 12-21 15:31 | W2-02 | 新增 `LLMClient`（`UnityWebRequest` 异步 POST + `JsonUtility` 解析）与 `LLMConfig`、`LLMResult`；窗口接入真实请求（请求中禁用发送、取消按钮、tokens 用量）；10 个测试 | `LLMClient.cs`、`LLMConfig.cs`、`LLMResult.cs`、`AIAssistantWindow.cs`、`LLMClientTests.cs`、`LLMConfigTests.cs` |
| `372af5a` | 12-21 15:31 | W2-02 收尾 | 配置示例改用占位文字，避免密钥扫描误报 | `docs/practice/W1-04-review-sample.cs` |
| `4ba1db3` | 12-21 15:48 | W2-03 | 30s 超时（`timeout` + 逐帧 Stopwatch 兜底）；临时错误 1s/2s 退避重试 2 次；错误分类与中文提示；`Attempts` / `IsRetryable()`；新增 14 个测试（累计 24） | `LLMClient.cs`、`LLMResult.cs`、`AIAssistantWindow.cs`、`LLMErrorHandlingTests.cs` |
| `1cb7a00` | 12-21 16:33 | W2-04 | `LLMConfig` 重写：Key 三级优先 + 旧位置回退 + 路径存 EditorPrefs + 保存/删除/掩码；新增设置页（临时 Key、保存、删除、改路径、迁移旧配置）；窗口加「设置…」；新增 12 个测试（累计 36） | `LLMConfig.cs`、`AIAssistantSettingsWindow.cs`、`LLMConfigSecurityTests.cs`、`AIAssistantWindow.cs`、`LLMClient.cs` |
| `49c7825` | 12-22 16:11 | W2-05 | 按 Code Review 修 5 处：取消改为逐帧主线程检查并 Abort（删除 `SynchronizationContext` / `AbortRequest`）；发送异常兜底转 `LLMResult`；`baseUrl` 仅 http/https；`redirectLimit = 0` + 3xx 提示；超时判断抽 `ContainsTimeoutKeyword`；修 W2-04 遗留的 401 测试断言；新增 4 个测试（累计 40） | `LLMClient.cs`、`LLMConfig.cs`、`LLMErrorHandlingTests.cs`、`LLMConfigSecurityTests.cs`、`docs/practice/W2-05-review.md` |
| `a27cf62` | 12-22 16:43 | W2-06 | 第 2 周复盘 `week2.md`；`AGENTS.md` 升 v0.2（Key 存储、网络红线、测试全量 Run All、已知坑 5 条） | `docs/weekly/week2.md`、`AGENTS.md` |
| `ec6a9c3` | 12-22 16:44 | W2-06 收尾 | 补 `week2.md` 的 W2-06 提交号 | `docs/weekly/week2.md` |
| `21cfcab` | 12-22 16:51 | 文档 | 第 2 周工作总结改为 Markdown 并更新交付物引用 | `docs/weekly/week2.md` |
| `bdb4f94` | 12-22 16:56 | 文档 | 统一第 2 周提交次数口径为 8 次（`9cef567` → `ec6a9c3`） | `docs/weekly/week2.md` |

**这一阶段的关键演进**：

1. **10 → 24 → 36 → 40 个测试**：W2-02 先建立最小单测（请求体/解析/配置），W2-03 补齐错误与重试，W2-04 补齐 Key 安全，W2-05 补齐重定向与 `baseUrl` 协议校验。
2. **一次真实隐患的暴露与修复**：W2-04 改了 401 提示文案，却漏改断言旧路径的测试；W2-05 全量 Run All 时暴露，随后修复并写进 `AGENTS.md`。
3. **W2-05 审查采纳项的价值**：取消回调线程安全问题靠手工点「取消」测不出来（点取消时表现正常），只能靠读代码发现；这促成了「AI 审查 + 自己核对行号 + 全量回归」的流程。

**另录（文档与口径，2026-12-22，2 次）**：`3aee380` 新增 `docs/ARCHITECTURE.md` 并在 `AGENTS.md` / `README.md` 补入口、统一工时口径（周复盘不再统计工时）；`e4f6615` 周复盘模板改为只保留每日完成用时。这两次不计入第 2 周 10 次，单独计在 §4.1「本文档与口径」行。

### 4.5 提交前自查（历史规律）

- 敏感信息扫描：`git grep -nE "sk-[A-Za-z0-9]{10,}" -- . ':!*.meta'` 应无结果。
- 新文件带 `.meta` 一起提交；根目录 `.csproj` 由 Unity 的 Cursor 包自动重建，不入库。
- 推送：先试 7897 代理，失败再清掉代理环境变量直连（详见 `AGENTS.md` 已知坑）。

### 4.6 第 3 周：交互升级 — 流式输出与上下文（2026-12-25 起）

| 提交 | 时间 | 任务 | 改动要点 | 影响脚本 / 文件 |
|---|---|---|---|---|
| `36a5f20` | 12-25 15:46 | W3-01 | 接入 SSE 流式输出：新增 `SseParser`（字节缓冲按行解码，处理 `delta.content` / `finish_reason` / `usage` / `[DONE]` / error 块 / 非法 JSON）与 `SseDownloadHandler`（`DownloadHandlerScript` 收字节 → 喂解析器 → 事件入队）；`LLMClient` 新增 `SendChatStreamAsync`（`stream:true`、空闲超时、输出前才重试、每帧合并增量）；窗口改为流式追加显示；新增 `SseParserTests` 12 个 + 请求体 `stream:true` 1 个（累计 53）；抓包与分析见 `docs/practice/W3-01-sse-sample.txt`、`W3-01-sse-notes.md` | `SseParser.cs`、`SseDownloadHandler.cs`、`LLMClient.cs`、`AIAssistantWindow.cs`、`SseParserTests.cs`、`LLMClientTests.cs`、`docs/practice/W3-01-*` |
| `4b714ef` | 12-25 15:49 | W3-01 文档 | 同步 W3-01 文档：`docs/ARCHITECTURE.md` 补 SSE 流式（时间线 / 调用链 / `SseParser` / `SseDownloadHandler` 说明，测试 53）；README 同步 | `docs/ARCHITECTURE.md`、`README.md` |
| `f20b3b7` | 12-25 16:02 | W3-02 | 停止按钮与请求取消：窗口「发送 / 停止 / 正在停止…」合并为同一主按钮（`GetPrimaryButtonState` 状态机）；点击停止 → `RequestStop()` 置位取消令牌并开始计时 → 下一帧 `LLMClient` 主线程 `Abort()` 并打印含块数/字符数/耗时的取消日志；取消后输出 `[已停止] 请求已中止，已保留已输出内容（N 字符）。`；`finally` 恢复「发送」并打印「点击停止到结束耗时 X ms」；新增 `AIAssistantWindowTests` 7 个（累计 60） | `AIAssistantWindow.cs`、`LLMClient.cs`、`AIAssistantWindowTests.cs` |
| `cb1e30f` | 12-25 16:04 | W3-02 文档 | 同步 W3-02 文档：`docs/ARCHITECTURE.md` 补停止按钮与请求取消（时间线 / 调用链 / 主按钮状态机，测试 60）；README 同步 | `docs/ARCHITECTURE.md`、`README.md` |
| `62fc334` | 12-25 16:31 | W3-03 | System Prompt 与输出格式约定：新增 `SystemPrompt.cs`（`Default` 643 字符：角色 / 回答范围 / 硬约束 / 固定三节 `## 结论` → `## 代码`（` ```csharp `）→ `## 注意事项`；标题常量 + `FindMissingSections` 结构校验）；`LLMClient.BuildRequestBody` 支持可选 `systemPrompt`（system 在 user 前，空白则与旧请求体一致），请求日志标注是否启用；窗口新增「使用 System Prompt」开关（默认开、`EditorPrefs` 持久化），成功后打印结构检查日志；新增 `SystemPromptTests` 6 个 + `LLMClientTests` 3 个（累计 69）；对比记录见 `docs/practice/W3-03-system-prompt-compare.md` | `SystemPrompt.cs`、`LLMClient.cs`、`AIAssistantWindow.cs`、`SystemPromptTests.cs`、`LLMClientTests.cs`、`docs/practice/W3-03-system-prompt-compare.md` |
| `7c85bde` | 12-25 16:34 | W3-03 文档 | 同步 W3-03 文档：`docs/ARCHITECTURE.md` 补 System Prompt 与输出结构约定（对比记录 / 调用链 / `SystemPrompt` 说明，测试 69）；新增 `docs/practice/W3-03-system-prompt-compare.md`；README 同步 | `docs/ARCHITECTURE.md`、`docs/practice/W3-03-system-prompt-compare.md`、`README.md` |
| `546c55f` | 12-25 16:56 | W3-04 | 上下文打包：新增 `ContextPacker.cs`（`TryReadSelectedScript` 从 `Selection.activeObject` 解析 `.cs` 路径并读盘；`Pack` 按 `MaxScriptChars = 8000` 截断、优先回退换行、统计原文/已用/截断字符数；`EstimateTokens` 以 2 字符 ≈ 1 token 粗估；`BuildUserMessage` 把说明 + 脚本代码块 + `【问题】` 拼成 user message；`FormatUsage` 统一用量文案）；窗口新增「附上选中的 .cs 脚本」开关（默认开、`EditorPrefs` 持久化、监听 `Selection.selectionChanged` 刷新提示），输入区下方显示路径 / 用量 / 截断警告 / 整条请求估算，输出区多一行 `[上下文]`，成功后打印 `[AI 助手] 上下文打包：…` 对照 `usage.prompt_tokens`；`SendAsync` 发送时重新读盘并把打包结果作为 `prompt` 传入现有流式链路；新增 `ContextPackerTests` 24 个 + `AIAssistantWindowTests` 3 个（累计 96）；实测记录见 `docs/practice/W3-04-context-pack-notes.md` | `ContextPacker.cs`、`AIAssistantWindow.cs`、`ContextPackerTests.cs`、`AIAssistantWindowTests.cs`、`docs/practice/W3-04-context-pack-notes.md` |
| `dce89ac` | 12-25 16:57 | W3-04 文档 | 同步 W3-04 文档：`docs/ARCHITECTURE.md` 补上下文打包（实测记录 / 调用链 / `ContextPacker` 说明，测试 96）；新增 `docs/practice/W3-04-context-pack-notes.md`；README 同步 | `docs/ARCHITECTURE.md`、`docs/practice/W3-04-context-pack-notes.md`、`README.md` |
| `a7e95e5` | 12-26 20:28 | W3-05 | 输出区代码块与一键复制：新增 `CodeBlockParser.cs`（按 ` ``` ` 围栏把回复切成普通文本 / 代码块段，行首允许缩进、行内不触发、结束围栏后带文字不算闭合、CRLF 去 `\r`、流式中未闭合块返回 `IsClosed=false`；`GetLanguageDisplayName` 把 `cs` / `c#` / `csharp` 显示为 C#；`FormatCodeBlockTitle` 生成 `C# 代码块 #1 · N 行 · M 字符[ · 未闭合]`；`DescribeCodeBlocks` 生成验收统计）；窗口 `DrawOutputArea` 改为按片段绘制，`DrawCodeBlock` 用 helpBox + 标题栏 + 「复制代码」按钮 + 等宽自动折行（`GetCodeStyle` / 系统等宽字体 + `CalcHeight` 预计算高度，不嵌套 ScrollView），`CopyCodeBlock` 写 `EditorGUIUtility.systemCopyBuffer` 并 1.5 秒显示「已复制 ✓」、打印 `FormatCopyLog`，`OnEditorUpdate` 到时恢复按钮文案；成功后打印 `[AI 助手] 输出区代码块：…`；新增 `CodeBlockParserTests` 18 个 + `AIAssistantWindowTests` 2 个（累计 116）；验收与踩坑记录见 `docs/practice/W3-05-code-block-notes.md` | `CodeBlockParser.cs`、`AIAssistantWindow.cs`、`CodeBlockParserTests.cs`、`AIAssistantWindowTests.cs`、`docs/practice/W3-05-code-block-notes.md` |
| `4b82b44` | 12-26 20:31 | W3-05 文档 | 同步 W3-05 文档：`docs/ARCHITECTURE.md` 补代码块渲染与一键复制（验收 / 调用链 / `CodeBlockParser` 说明，测试 116）；新增 `docs/practice/W3-05-code-block-notes.md`；README 同步 | `docs/ARCHITECTURE.md`、`docs/practice/W3-05-code-block-notes.md`、`README.md` |
| `21f6ef2` | 12-26 20:36 | W3-06 | 第 3 周复盘与 `AGENTS.md` v0.3：新增 `docs/weekly/week3.md`；`AGENTS.md` 补 SSE 流式红线与已知坑（SSE 断行 / 空闲超时 / 上下文截断 / 嵌套 ScrollView 警告等）；`docs/ARCHITECTURE.md` 标记第 3 周完成并加 week3 索引；README 同步 | `docs/weekly/week3.md`、`AGENTS.md`、`docs/ARCHITECTURE.md`、`README.md` |

**这一阶段解决了什么**：把「整段回复等完才显示」改成「逐字出现」，首字延迟从数秒降到网络首包到达即可显示；同时验证了流式特有的三个边界——UTF-8 汉字跨块不乱码、长回答按「空闲超时」而不是总时长切断、已输出内容后失败不重试。W3-02 把「取消」从附属小按钮升级为正式的主按钮切换：点击后真正 `Abort` 断开连接（服务端随之停止生成，不再消耗 token），已输出内容不回滚，Console 用「点击停止到结束耗时 X ms」给出可验收的 1 秒内结束依据，按钮随即恢复为「发送」可再次发送。W3-03 把「模型自由发挥」变成「可约束、可检测」：System Prompt 以第 1 周四要素写成常量，固定三节输出与 ` ```csharp ` 代码块约定；同一问题实测显示无 System Prompt 时三节全缺/乱序、有 System Prompt 时三节齐全且顺序正确，为 W3-05 代码块识别与一键复制提供稳定的解析依据。W3-04 让模型「看得到当前脚本」：选中 `.cs` 即把源码截断打包进 user message，窗口与 Prompt 同时标明用量和截断；实测选中 `AIAssistantWindow.cs`（原文 21,297 字符）发送前 7,955 字符（换行处截断），整条请求估算 4,007 tokens、服务端实际 `prompt_tokens=2,409`（2 字符/token 粗估偏保守约 1.66 倍），未带脚本时仅 25 tokens——把「上下文 = token 成本」变成可见的数字。W3-05 把「回复 = 一坨文本」变成「可读、可复制」：按围栏把代码块单独用等宽字体 + helpBox + 标题栏显示，每个代码块一键写入剪贴板（只写正文、不含围栏），流式中未闭合的代码块也能实时显示与复制；修复初版嵌套 `ScrollView` 滚动条样式传参错误导致的 `horizontalscrollbardownbutton` 警告，改为自动折行。

### 4.7 第 4 周：代码审查（2026-12-29 起）

| 提交 | 时间 | 任务 | 改动要点 | 影响脚本 / 文件 |
|---|---|---|---|---|
| `920e97f` | 12-29 15:00 | W4-01 | 审查输入准备：新增 `ScriptReviewInput.cs`（`NormalizeNewLines` 统一换行为 `\n`；`CountLines` 行数口径：空文本 0 行、末尾换行不额外算行；`BuildNumberedContent` 生成右对齐行号前缀（`N` + `\|` + 原文），空行只写 `N \|`；`Prepare` 产出 `ReviewInput`（路径 / 文件名 / 原文 / 带行号文本 / 行数 / 字符数 / token 粗估 / 超预算标记）；`FormatSummary` / `FormatLog` / `BuildPreview` 文案；`TryReadSelectedScript` 复用读取）；`ContextPacker` 抽出 `TryReadSelectedScriptText` 共用读盘与错误文案；窗口新增 `_reviewInput` / `_reviewError` / `_showReviewPreview`、`DrawReviewInputArea`（摘要 + 折叠预览前 10 行 + 未选中黄色提示）、「审查选中脚本」按钮、`PrepareReviewInput` 与菜单 `Tools/AI 助手/审查选中脚本`（`OpenWindow()` 复用；`minSize` 调至 440×460）；新增 `ScriptReviewInputTests` 30 个（累计 146）；同提交纳入运行时评测素材 `Assets/Scripts/Test/BadExample.cs`（4 雷：每帧 `new List`、每帧 `GetComponent`、`_target` 未判空、`public float moveSpeed`，每处带「雷 N」注释，发给模型审查前需去掉）；记录见 `docs/practice/W4-01-review-input-notes.md` | `ScriptReviewInput.cs`、`ContextPacker.cs`、`AIAssistantWindow.cs`、`ScriptReviewInputTests.cs`、`Assets/Scripts/Test/BadExample.cs`、`docs/practice/W4-01-review-input-notes.md` |
| `d9fc03f` | 12-29 15:03 | W4-01 文档 | 同步 W4-01 文档：`docs/ARCHITECTURE.md` 补审查输入准备的能力 / 目录 / 调用链 / `ScriptReviewInput` 说明与测试（146）；新增 `docs/practice/W4-01-review-input-notes.md`；README 同步 | `docs/ARCHITECTURE.md`、`docs/practice/W4-01-review-input-notes.md`、`README.md` |
| `0fe91e1` | 12-29 15:13 | W4-02 | 审查 Prompt 与输出 Schema：新增 `ReviewPrompt.cs`（`MaxIssues = 8`、`ReviewCategories` 六类审查项、四个 Schema 字段常量、`SampleOutput` 不泄露答案的样例、`System` 1,145 字符审查专用 Prompt（角色 / 六类审查项 / 硬约束：只报有把握·必须引用左侧行号·severity 仅高·中·低·各 ≤ 80 字·不猜上下文 / 纯 JSON 数组输出与 `[]` 约定）、`BuildUserMessage` 拼行号说明 + 路径 + 带行号全文）；新增 `CodeReviewResult.cs`（`ReviewSeverity.Normalize` 中英文别名归一 + `GetRank`、`ReviewIssue` 四字段、`CodeReviewResult` 成功 / 降级 / 原始回复保留 / `InvalidItemCount` / `LineOutOfRangeCount` / 各严重度计数 / `GetSortedIssues()` 插入排序按严重度→行号）；新增 `ReviewResultParser.cs`（746 行自包含最小 JSON 游标：字符串转义 `\uXXXX`、数字、嵌套跳过、容忍尾逗号；`TryExtractJsonArrayText` 剥围栏 + 括号配对提取数组；逐条校验丢弃非法条目、`line` 接受整数 / 整数值浮点 / 数字字符串、越界保留计数；`[]` 为成功 0 条；空回复 / 无数组 / 未闭合 / 语法错 / 全部不合格 → 降级并附中文原因）；窗口「审查选中脚本」按钮与菜单改为 `ReviewSelectedScript()` → `ReviewSelectedScriptAsync()` 真实发起审查请求（审查专用 System Prompt、不受「使用 System Prompt」开关影响、流式显示原始回复、成功后解析并缓存 `_lastReviewResult` / `_lastReviewedInput`、输出 `FormatReviewRequestLog` / `FormatReviewResultLog` / `FormatReviewOutputNotice`、支持停止与降级提示、`Clear()` 清空缓存）；新增 `ReviewPromptTests` 8 个 + `ReviewResultParserTests` 48 个 + `AIAssistantWindowTests` +9 个（累计 211）；记录见 `docs/practice/W4-02-review-prompt-notes.md` | `ReviewPrompt.cs`、`CodeReviewResult.cs`、`ReviewResultParser.cs`、`AIAssistantWindow.cs`、`ReviewPromptTests.cs`、`ReviewResultParserTests.cs`、`AIAssistantWindowTests.cs`、`docs/practice/W4-02-review-prompt-notes.md` |
| `2e3b7b7` | 12-29 15:15 | W4-02 文档 | 同步 W4-02 文档：`docs/ARCHITECTURE.md` 补审查 Prompt / 结果解析 / 降级流程与 `ReviewPrompt` / `CodeReviewResult` / `ReviewResultParser` 说明（测试 211）；新增 `docs/practice/W4-02-review-prompt-notes.md`；README 同步 | `docs/ARCHITECTURE.md`、`docs/practice/W4-02-review-prompt-notes.md`、`docs/practice/W4-01-review-input-notes.md`、`README.md` |
| `e839aba` | 12-29 17:16 | W4-03 | 审查结果列表与定位：新增 `ReviewIssueLocator.cs`（`LineTarget` + `ResolveTarget` 行号钳制 `[1, 总行数]` 并标记越界；`FormatLocation` / `FormatSeverityTag` / `FormatIssueCardText`（三行卡片文本、越界追加范围提示）/ `FormatIssueClipboardText`（`路径:行号 【严重度】 + 问题 + 建议`）/ `FormatCopyIssueLog` / `FormatLocateStatus` / `FormatLocateLog` / `FormatLocateFailedLog`；`TryOpenAtLine` 用 `AssetDatabase.LoadAssetAtPath<MonoScript>` + `AssetDatabase.OpenAsset(script, line)` 跳行，失败返回中文原因不抛异常）；窗口新增 `_sortedReviewIssues`（缓存 `GetSortedIssues()` 排序结果）/ `_reviewIssueScroll` / `_lastLocateStatus` / `_isReviewing` / `_copiedIssueIndex` / `_copiedIssueFlashUntil` / `_issueCardStyle`，`OnGUI` 在操作栏与输出区之间加 `DrawReviewResultArea()`（尚无 / 审查中 / 降级 / 0 条 / N 条五种状态；`DrawReviewIssueItem` 整张卡片是按钮 + 右侧「定位」「复制」；`LocateIssue` 用最近一次审查快照定位、失败复制位置兜底；`CopyIssue` 写剪贴板并 1.5 秒「已复制 ✓」；`ResetReviewResultState()` 供新审查与 `Clear()` 复用；`OnEditorUpdate` 同时处理两套复制提示；`FormatReviewOutputNotice` 多条提示改为「结果已显示在「审查结果」列表…」；`minSize` 调至 440×540）；新增 `ReviewIssueLocatorTests` 36 个 + 更新 `AIAssistantWindowTests` 1 个断言（累计 247）；记录见 `docs/practice/W4-03-review-list-notes.md` | `ReviewIssueLocator.cs`、`AIAssistantWindow.cs`、`ReviewIssueLocatorTests.cs`、`AIAssistantWindowTests.cs`、`docs/practice/W4-03-review-list-notes.md` |
| `7af5b25` | 12-29 17:19 | W4-03 文档 | 同步 W4-03 文档：`docs/ARCHITECTURE.md` 新增 §6.13 审查结果列表与点击定位、§7.18 `ReviewIssueLocator` 等（测试 247）；新增 `docs/practice/W4-03-review-list-notes.md`；README 同步 | `docs/ARCHITECTURE.md`、`docs/practice/W4-03-review-list-notes.md`、`README.md` |
| `1494d74` | 12-29 17:22 | W4-04 | 埋雷脚本评测：`Assets/Scripts/Test/BadExample.cs` 删除类头 `///` 说明与 4 处 `// 雷 N：…` 注释（去掉答案泄漏，源码 33 → 26 行 / 673 字符；4 雷仍在：`public float moveSpeed` L8、`_target.position` 未判空 L14、`Update` 每帧 `new List` L16、`Update` 每帧 `GetComponent` L19）；用同一套 `ReviewPrompt.System` + `ReviewResultParser`（`deepseek-chat`，请求体同 `LLMClient`，`stream=false` 离线取整包）跑 5 次有效评测：4/4 雷每轮全检出（20/20 格，平均 100%）、行号 20/20 精确、无误报、额外合理建议 1 条（L22 `MovePosition` 物理帧时机 / `waypoints[0]` 冗余）、解析降级 0；记录见 `docs/practice/W4-04-eval-record.md` | `Assets/Scripts/Test/BadExample.cs`、`docs/practice/W4-04-eval-record.md` |
| `65dde44` | 12-29 17:23 | W4-04 文档 | 记录 W4-04 评测：新增 `docs/practice/W4-04-eval-record.md`（答案表 / 评分口径 / 5 次结果 / 原始 JSON 摘录 / 复现步骤）；`docs/ARCHITECTURE.md` 补评测基线（5 轮 4/4 检出、平均 100%、误报 0、行号 100%、降级 0）；README 同步 | `docs/practice/W4-04-eval-record.md`、`docs/ARCHITECTURE.md`、`README.md` |
| `5062146` | 12-29 17:49 | W4-05 | 导出审查报告与问题清单：新增 `ReviewReportBuilder.cs`（`BuildReport` 生成 Markdown 报告：标题 + 元信息（生成时间 / 脚本 / 行数 / 模型）+ 概览 + 问题清单表 + 逐条修复前后对比；`BuildIssueList` 生成紧凑问题清单；`BuildTimestampedFileName` / `FormatCountsSummary` / `FormatExportStatus` / `FormatExportLog` / `FormatExportFailedLog` / `FormatCopyReportLog` / `FormatCopyIssueListLog`；表格单元格 `\|` 与换行转义，「修复前」取脚本原文对应行、越界 / 空行 / 缺原文写明原因，「修复后」标为建议方向；无结果 / 降级 / 0 条返回空串）；新增 `ReviewReportWriter.cs`（`TryExport` 写项目根目录 `review-report-yyyyMMdd-HHmmss.md` + `review-report.md` 两份 UTF-8 无 BOM 文件，失败返回中文原因不抛异常）；窗口审查结果下方新增 `DrawReviewExportBar`（「导出报告 (.md)」「复制报告」「复制问题清单」）与 `ExportReviewReport` / `CopyReviewReport` / `CopyReviewIssueList` / `GetProjectRoot`，记录 `_lastReviewModel` 写进报告元信息、导出状态与复制提示 1.5 秒「已复制 ✓」、`ResetReviewResultState` 一并清理，`minSize` 440×580；新增 `ReviewReportBuilderTests` 28 个 + `ReviewReportWriterTests` 5 个（累计 280）；`.gitignore` 忽略 `/review-report*.md`；记录见 `docs/practice/W4-05-export-report-notes.md` | `ReviewReportBuilder.cs`、`ReviewReportWriter.cs`、`AIAssistantWindow.cs`、`ReviewReportBuilderTests.cs`、`ReviewReportWriterTests.cs`、`.gitignore`、`docs/practice/W4-05-export-report-notes.md` |
| `ae38f3b` | 12-29 17:52 | W4-05 文档 | 同步 W4-05 文档：`docs/ARCHITECTURE.md` 新增 §6.14 审查报告导出与一键复制、§7.19 `ReviewReportBuilder`、§7.20 `ReviewReportWriter`（测试 280）；新增 `docs/practice/W4-05-export-report-notes.md`；README 同步 | `docs/ARCHITECTURE.md`、`docs/practice/W4-05-export-report-notes.md`、`README.md` |
| `eb3d3dc` | 12-29 17:56 | W4-06 | 第 4 周复盘与 `AGENTS.md` v0.4：新增 `docs/weekly/week4.md`（W4-01 ~ W4-06 产出与提交、量化数据、3 条收获 / 卡点 / 第 5 周调整 / 验收对照）；`AGENTS.md` 新增 §9 评测基线（`BadExample.cs` 4 雷、基线数字、何时复跑、局限）与 6 条已知坑、测试数 116 → 280；`docs/ARCHITECTURE.md` 标记第 4 周完成（46 次提交 / 280 测试）并加入 week4 索引；README 同步 | `docs/weekly/week4.md`、`AGENTS.md`、`docs/ARCHITECTURE.md`、`README.md` |
| `4dc2620` | 12-29 17:56 | W4-06 收尾 | 修正第 4 周提交数口径：总统计改为 46 次 / 第 4 周 12 次（其后 `e831318` 增至 47 次 / 13 次）；`docs/weekly/week4.md` 同步 | `docs/ARCHITECTURE.md`、`docs/weekly/week4.md` |
| `e831318` | 12-29 18:05 | W4-06 收尾 | 补齐第 4 周提交时间线：§4.7 补 7 条文档 / 复盘提交、校正 4 条代码提交时间；顶部状态改 `4dc2620`；§2 能力标记改 W4-06、「是什么」改为已实现问答 + 代码审查两个闭环；§4.7 总结补 W4-06 复盘与 `AGENTS.md` v0.4 | `docs/ARCHITECTURE.md` |
| `068d0f6` | 12-29 18:09 | W4-06 统计收尾 | 对齐提交数统计：统一为 47 次 / 第 4 周 13 次（锚点 `e831318`）；§4.6 第 3 周补 6 条缺失提交（`4b714ef`、`cb1e30f`、`7c85bde`、`dce89ac`、`4b82b44`、`21f6ef2`）；§4.4 后补「另录（文档与口径，2026-12-22，2 次）」`3aee380`、`e4f6615`；§4.7 补 7 条文档 / 复盘提交行 | `docs/ARCHITECTURE.md` |

**这一阶段要解决什么**：代码审查要模型指出「第 N 行有什么问题」，上下文必须**带行号、可核对**。W4-01 先把「读选中脚本全文 → 带行号文本 → 界面与 Console 可见」做实：选中 `Assets/Scripts/Test/BadExample.cs`（33 行、1,072 字符）时界面显示 `文件名 / 总行数 / 字符数 / 带行号后 1,231 字符（约 616 tokens）`，Console 打印 `[AI 助手] 审查输入：…`；行号格式固定为 `N | 原文`（右对齐、空行不带尾随空格），为 W4-02 的审查 Prompt 与 JSON `line` 字段提供稳定的行号口径。与 W3-04 的取舍不同：审查不截断（超过 8,000 字符只提示），截断 / 分段策略留到设计审查 Prompt 时再定。W4-02 把「让模型按格式答题」与「程序能可靠收卷」拆开做：审查 Prompt 固定六类审查项、硬约束与纯 JSON 数组 Schema（`line / severity / issue / suggestion`、最多 8 条、无问题返回 `[]`），并刻意不复用三节 Markdown 的 `SystemPrompt`、不受窗口开关影响；解析侧不用 `JsonUtility`（顶层数组限制、无法逐条校验），自写容错解析器：能剥围栏与说明文字、逐条跳过字段不全条目、`severity` 别名归一、`[]` 视为 0 条成功，只有找不到数组 / 截断 / 语法错 / 全部不合格才**降级为纯文本并保留原始回复**——实测 `BadExample.cs` 审查请求（带行号 1,231 + System Prompt 1,145 + user message 1,328 字符）估算约 1,237 tokens，模型正常返回时为结构化列表，超长被截断也不会丢内容。W4-03 再把「一堆文本」变成「可操作的清单」：窗口新增「审查结果」区，用 W4-02 的 `GetSortedIssues()` 顺序渲染可点击卡片（严重度 + 行号 + 问题 + 建议），点击卡片或「定位」用公开 API `AssetDatabase.OpenAsset(script, line)` 在外部脚本编辑器打开并跳行——行号越界钳制到最后一行并提示、打开失败把 `路径:行号` 写入剪贴板兜底；「复制」把问题按 `路径:行号 【严重度】 / 问题 / 建议` 写入剪贴板；解析降级 / 0 条 / 审查中各有提示。定位逻辑集中在 `ReviewIssueLocator`（纯函数 + 唯一 Unity 调用点），用 36 个单测锁定行号钳制与全部文案；测试 211 → 247。W4-04 用评测替代「感觉能用」：先把 `BadExample.cs` 里的答案注释全部删掉（33 行 → 26 行，只留代码），用同一套 `ReviewPrompt.System` + `ReviewResultParser` 对干净脚本跑 5 次真实审查，按预先约定的评分口径逐条核对——4 个雷（`_target` 未判空 L14、每帧 `new List` L16、每帧 `GetComponent` L19、`public float moveSpeed` L8）在 5 轮中全部被检出（20/20，平均检出率 100%），行号 20/20 精确，0 误报，1 条额外合理建议（L22），0 次解析降级；这些数字成为后续改 Prompt / 换模型的回归基线。W4-05 把审查结果从「窗口里的列表」变成「可归档 / 可分享的产物」：新增 `ReviewReportBuilder` 生成 Markdown 报告（标题 + 元信息 + 概览 + 问题清单表 + 逐条修复前后对比）与紧凑问题清单，`ReviewReportWriter` 把报告写到项目根目录的 `review-report-yyyyMMdd-HHmmss.md` 与固定名 `review-report.md`（UTF-8 无 BOM；`review-report*.md` 已加 `.gitignore`，避免导出产物入库）；「修复前」直接取脚本原文对应行（不编造代码，越界 / 空行 / 缺原文写明原因），「修复后」如实标为模型的建议方向（Schema 只有 `suggestion` 文字，没有改后代码）；窗口列表下方新增「导出报告 (.md)」「复制报告」「复制问题清单」三个按钮，导出 / 复制结果写到状态行与 Console；表格单元格转义 `|` 与换行，保证 Markdown 不破版；测试 247 → 280。W4-06 把第 4 周收成复盘：`docs/weekly/week4.md` 汇总 W4-01 ~ W4-06 的产出、提交与量化数据（5 轮评测每轮 4/4 检出、行号 20/20 精确、误报 0、解析降级 0、测试 116 → 280），`AGENTS.md` 升 v0.4 新增 §9 评测基线（改审查 Prompt / 解析器 / 换模型 / 改 `max_tokens` 后用 `BadExample.cs` 复跑 5 次）与 6 条已知坑，并把提交数口径修正为 47 次（第 4 周 13 次），同时补齐 §4.7 提交表（含 `e831318` 收尾提交）。

### 4.8 第 5 周：脚本生成 + Tool Calling（2026-12-29 起）

| 提交 | 时间 | 任务 | 改动要点 | 影响脚本 / 文件 |
|---|---|---|---|---|
| `2a4dd26` | 12-30 15:55 | W5-01 | 自然语言生成 Editor 脚本并修正截断：新增 `ScriptGenerationPrompt.cs`（`System` 1,076 字符：角色 / 硬约束：真实 API、恰好一个 `public class` 且类名与文件名一致、写全 using、至少一个 `[MenuItem("Tools/...")]`、禁止 TODO / `NotImplementedException` / `...` 省略 / 占位注释、Editor-only、改场景物体 / 批量重命名 / 写文件前 `EditorUtility.DisplayDialog` 确认并 `Undo.RegisterCompleteObjectUndo`（创建用 `Undo.RegisterCreatedObjectUndo`、销毁用 `Undo.DestroyObjectImmediate`）、不联网不碰密钥 / 输出格式：只输出一个 ```csharp 代码块；`GeneratedFolder = "Assets/Editor/Generated"`、`CodeFence`、`MaxTokens = 4096`、`BuildUserMessage`）；新增 `GeneratedScriptResult.cs`（原始回复 / 代码 / 类名 / 建议保存路径 / 行数 / 字符数 / 五项检查 / 占位符明细 / 失败原因 / `PassesChecks` / `FailedCheckCount`）；新增 `GeneratedScriptParser.cs`（`Parse(reply, truncated = false)`：截断直接失败、代码提取优先 csharp 且含 class 的围栏块并兼容裸代码、类名优先 `public class`、`BuildSavePath` 防路径越界、`HasBalancedBraces` 忽略注释与字符串、`TODO` / `NotImplementedException` / 省略注释 / 占位注释检测，以及检查清单 / 摘要 / 同名提醒 / 请求与解析 / 降级日志 / 输出区摘要 / 复制文案）；`LLMResult` 新增 `FinishReason`（`Success` 与 `WithAttempts` 保留），`LLMClient.SendChatStreamAsync` 新增可选 `maxTokens` 参数（≤ 0 抛 `ArgumentOutOfRangeException`）并回填流式 / 非流式 `finish_reason`；窗口操作栏新增「生成脚本」按钮与 `GenerateScript` / `GenerateScriptAsync` 生成主链路（`finish_reason="length"` 时按截断传 `Parse`，不展示 / 不复制半截脚本），新增「脚本生成（W5-01）」结果区 `DrawGenerateResultArea`（尚无 / 正在生成 / 解析失败 / 成功 + 检查清单 + 复制脚本 / 复制提示；代码预览与输出区代码块改为**逐行等宽绘制**，滚动区高度 `Clamp(140, max(300, 窗高 × 0.55))`，完整显示全部代码）、`CopyGeneratedScript`、`HasExistingGeneratedFile`、`ResetGeneratedScriptState`，新增字段 `_lastGeneratedScript` / `_isGenerating` / `_generatedCodeScroll` / `_lastGenerateStatus` / `_copiedGeneratedScript` / `_copiedGeneratedFlashUntil`，`minSize` 440×640；新增 `ScriptGenerationPromptTests` 12 个 + `GeneratedScriptParserTests` 47 个（累计 339）；`.gitignore` 忽略 `/Assets/Editor/Generated/` 与 `/Assets/Editor/Generated.meta`；记录见 `docs/practice/W5-01-gen-script-notes.md` | `ScriptGenerationPrompt.cs`、`GeneratedScriptResult.cs`、`GeneratedScriptParser.cs`、`LLMResult.cs`、`LLMClient.cs`、`AIAssistantWindow.cs`、`ScriptGenerationPromptTests.cs`、`GeneratedScriptParserTests.cs`、`.gitignore`、`docs/practice/W5-01-gen-script-notes.md` |
| `923c481` | 12-30 15:59 | W5-01 文档同步 | 同步 W5-01 文档：`docs/ARCHITECTURE.md`（头部 `2a4dd26` / 339 测试、§4 统计截至 `2a4dd26` 共 49 次、新增 §4.8 第 5 周、§6.15 生成流程与截断检测、§7.21 ~ §7.23 三个新脚本、§7.7 测试 339）；新增 `docs/practice/W5-01-gen-script-notes.md`；`README.md`；`AGENTS.md` v0.5（测试 339 + 已知坑 3 条） | `docs/ARCHITECTURE.md`、`docs/practice/W5-01-gen-script-notes.md`、`README.md`、`AGENTS.md` |
| `e03757f` | 12-30 16:30 | W5-02 | 生成脚本保存与目录护栏：新增 `GeneratedScriptWriter.cs`（`AllowedFolder` / `ConfirmTitle` / `ConfirmCancelButton`；`InspectTarget` 两道目录护栏：只允许 `Assets/Editor/Generated/{合法标识符}.cs`，字符串层拒绝绝对路径 / 盘符 / `:` / 空段 / `.` / `..` / 子目录 / 非法文件名，`Path.GetFullPath` 再校验必须位于允许目录下；`TrySave` 未确认覆盖时拒绝、UTF-8 无 BOM、末尾补换行、自动建目录、失败返回中文原因不抛异常；`BuildFileContent`；确认框 / 保存 / 取消 / 拒绝 / 失败全部文案）；窗口「脚本生成」区新增「保存到 Assets/Editor/Generated」按钮与 `SaveGeneratedScript`（护栏 → `EditorUtility.DisplayDialog` 确认（同名提示覆盖不可撤销、按钮「覆盖保存」）→ 写盘 → `AssetDatabase.Refresh()`，不自动执行脚本）；界面修正：顶部使用说明默认折叠 `_showHeaderHelp` + 一行流程提示、`OnGUI` 整体套外层滚动 `_windowScroll`、输出区固定自适应高度 `Clamp(窗高 × 0.45, 240, 520)` 并在末尾追加 `FormatOutputBottomMarker`（「—— 已到最底部（输出共 N 行 / M 字符）——」）；`GeneratedScriptParser` 文案更新（保存路径 / 同名提醒「保存时会弹覆盖确认」/ 日志与输出区摘要「尚未保存」）；新增 `GeneratedScriptWriterTests` 19 + `AIAssistantWindowTests` 3（累计 361）；记录见 `docs/practice/W5-02-save-guard-notes.md` | `GeneratedScriptWriter.cs`、`GeneratedScriptWriter.cs.meta`、`AIAssistantWindow.cs`、`GeneratedScriptParser.cs`、`GeneratedScriptWriterTests.cs`、`GeneratedScriptWriterTests.cs.meta`、`AIAssistantWindowTests.cs`、`GeneratedScriptParserTests.cs` |
| `60873b5` | 12-30 16:58 | W5-03 | 工具 Schema 与 `tool_calls` 解析（只选择，不执行）：新增 `EditorToolDefinition.cs`（`ToolParameter` 参数 Schema 子集：`String` / `EnumString` / `NumberArray` 工厂、`EnumValues` / `ItemType` / `MinItems` / `MaxItems`；`EditorToolDefinition` 工具名 / 说明 / 参数列表、重复参数名校验、`FindParameter` / `GetRequiredParameterNames`）；新增 `EditorToolDefinitions.cs`（4 个工具 `create_object(prefabName, name, position)` / `rename_objects(keyword, prefix)` / `set_property(name, property, value)`（`SetPropertyNames` 13 项枚举）/ `add_component(name, component)` 的中文 description 与 Schema、`SystemPrompt`、`NamesText` / `Find`、紧凑 `BuildToolsJson()` 与缩进 `BuildToolsJson(pretty)` / `BuildToolsJsonFileContent()`、`EscapeJsonString`）；新增 `ToolCall.cs`（`Id` / `Name` / `ArgumentsJson` + `FormatInline` / `FormatCallsInline` / `FormatNames` / 选择状态 / 日志 / 输出区摘要 / 请求日志 / 无 tool call / 空指令文案）；仓库根新增 `tools.json`（缩进版 4 工具，5,416 字节 / 4,026 字符，单测逐字符比对防漂移）；`LLMResult` 新增 `ToolCalls` / `HasToolCalls`（`Success` 增加 `toolCalls` 可选参数，`Failure` 为空数组，`WithAttempts` 保留）；`LLMClient.SendChatAsync` 新增可选 `toolsJson`，`BuildRequestBody(..., toolsJson)` 在闭合括号前追加 `"tools":[...],"tool_choice":"auto"`（不传时与旧请求体逐字节一致），`ParseResponse` 解析 `choices[0].message.tool_calls` 经 `MapToolCalls` 映射为 `ToolCall[]`（跳过残缺项），请求 DTO 与响应 DTO 拆分（`ResponseMessage` / `ToolCallDto` / `ToolCallFunctionDto`），请求成功日志追加 `tool_calls=N（…）`；窗口新增「工具调用（W5-03：只选择，不执行）」区 `DrawToolCallArea` + 「测试工具选择」按钮 + `SelectTool` / `SelectToolAsync`（非流式，只展示工具名与参数 JSON，不执行）、`ResetToolCallState` 接入新请求与 `Clear()`，顶部流程提示与折叠说明补 W5-03；新增 `EditorToolDefinitionsTests` 23 + `ToolCallTests` 17 + `LLMClientTests` 10（累计 411）；记录见 `docs/practice/W5-03-tool-schema-notes.md` | `EditorToolDefinition.cs`、`EditorToolDefinitions.cs`、`ToolCall.cs`、`LLMClient.cs`、`LLMResult.cs`、`AIAssistantWindow.cs`、`EditorToolDefinitionsTests.cs`、`ToolCallTests.cs`、`LLMClientTests.cs`、`tools.json`、`docs/practice/W5-03-tool-schema-notes.md` |

| `e70a9cf` | 12-30 17:21 | W5-04 | 本地工具执行器与多轮回调：新增 `ToolArguments.cs`（手写最小 JSON 解析：对象 / 数组 / 转义 / 数字 / 布尔；`TryParse`、`Contains`、`TryGetScalarString`（字符串 / 数字 / 布尔转文本）、`TryGetNumberArray`（固定长度、元素可为数字字符串）、`FormatNumber`）；新增 `ToolInvocation.cs`（`ToolKind` 枚举 + `TryParse` 按 `EditorToolDefinitions` 同名参数与 13 项枚举校验 4 个工具，未知工具 / 缺参 / 空值 / 类型错误 / `position` 长度与元素非法 / 非法枚举统一返回中文原因）；新增 `ToolExecutionResult.cs`（`Ok` / `Fail`、`ToToolMessageContent` 生成 `{"ok","tool","message","affected"}`、`FormatLine` ✓/✗、`FormatLog`、`FormatSummary` 成功 / 失败统计）；新增 `ToolConversation.cs`（多轮 messages：system / user / assistant(`tool_calls`) / tool；`EffectiveCallId` 缺失 id 用 `call_N` 兜底；`arguments` 二次转义；`ToMessagesJson(systemPromptOverride)` 支持替换 system 用于强制总结）；新增 `ToolAgentPrompt.cs`（执行用 `SystemPrompt`：未完成继续调用工具、完成再总结；`SummaryInstruction`；`MaxToolRounds = 3`；确认框标题 / 按钮 / `FormatConfirmMessage` 与全部状态、日志文案）；新增 `ToolExecutor.cs`（唯一改场景入口：`create_object` 内置几何体或 `Assets/` 预制体、`rename_objects` 遍历激活场景（含未激活）按包含关键字加前缀并跳过已带前缀、`set_property` 13 项属性（布尔 / 标签 / 层 / 位置 / 旋转 / 缩放）、`add_component` 反射按类名查找组件且已存在不重复添加；每次调用 `IncrementCurrentGroup` + `CollapseUndoOperations` 合成一个 Undo 组，创建用 `RegisterCreatedObjectUndo`、改名 / 属性用 `RecordObject`、组件用 `Undo.AddComponent`；找不到对象 / 组件 / 预制体 / 标签或参数非法只报错不改场景）；`LLMClient` 抽出 `SendRequestWithRetryAsync` 共用重试循环，新增 `SendChatWithMessagesAsync` 与 `BuildMessagesRequestBody`（完整 messages + 可选 tools）；窗口「工具调用」区标题改「W5-04：确认后执行 + 结果回传」，新增「执行 AI 操作」按钮与 `RunToolAgentAsync`（每轮 `DisplayDialog` 确认 → `ToolExecutor.Execute` → `AddAssistantToolCalls` + `AddToolResult` 回传 → 继续 / 总结；到上限不带 tools 强制总结；保留「仅测试选择」），每条调用下方显示执行结果行，新增字段 `_lastToolResults` / `_isRunningToolAgent`；新增 `ToolInvocationTests` 25 + `ToolExecutionResultTests` 10 + `ToolConversationTests` 18 + `LLMClientTests` 5（累计 469）；记录见 `docs/practice/W5-04-tool-executor-notes.md` | `ToolArguments.cs`、`ToolInvocation.cs`、`ToolExecutionResult.cs`、`ToolConversation.cs`、`ToolAgentPrompt.cs`、`ToolExecutor.cs`、`LLMClient.cs`、`AIAssistantWindow.cs`、`LLMClientTests.cs`、`ToolInvocationTests.cs`、`ToolExecutionResultTests.cs`、`ToolConversationTests.cs`、`docs/practice/W5-04-tool-executor-notes.md` |
| `5bec679` | 12-31 16:50 | W5-05 | 端到端测试与失败护栏：`ToolAgentPrompt.SystemPrompt` 末尾补模糊 / 错误指令护栏（指令模糊、缺少对象名或工具做不了时不猜、不调用工具、直接请用户补充）；`FormatCompletedStatus` / `FormatCompletedLog` 新增可选 `failedCount`（有失败时状态行写「成功 X 个，失败 Y 个，失败调用未修改场景；成功的改动可 Ctrl+Z 撤销」，无失败保持原文案）；`AIAssistantWindow.RunToolAgentAsync` 统计 `failedCount` 并传入完成状态与日志；`ToolExecutor.Execute` 失败或异常时 `RollbackUndoGroup`（`Undo.RevertAllDownToGroup`）回滚本次 Undo 组（部分修改不残留、失败不留空撤销记录），异常文案改为「已回滚本次改动，场景未修改」；`ExecuteSetProperty` 的 `tag` 改为先用 `IsTagDefined`（`UnityEditorInternal.InternalEditorUtility.tags`）校验（Unity 2022 赋未定义 tag 不抛异常只打日志并静默不生效），保留 `UnityException` 兜底；新增 `ToolExecutorTests` 18 个（复用 EditMode 测试运行器打开的 untitled 临时场景真实调用 `ToolExecutor`：4 工具执行 / 失败不改场景 / `Undo.PerformUndo` 一次撤销 / 失败不留空 Undo 组；TearDown 只销毁测试新增根物体 + `Undo.ClearAll()`），`ToolConversationTests` 新增 2 个（累计 489）；真实接口 5 条指令 5/5；记录见 `docs/practice/W5-05-e2e-failure-notes.md` | `ToolAgentPrompt.cs`、`AIAssistantWindow.cs`、`ToolExecutor.cs`、`ToolConversationTests.cs`、`ToolExecutorTests.cs`、`ToolExecutorTests.cs.meta` |

| `23bd308` | 12-30 16:33 | W5-02 文档同步 | 同步 W5-02 生成脚本保存与界面修正文档：`docs/ARCHITECTURE.md`（头部 `e03757f` / 361 测试 / 第 5 周进行中、§2 保存能力、§3 目录树、§4 统计截至 `e03757f` 共 51 次、§6.16 保存与目录护栏、§7.24 `GeneratedScriptWriter`、§7.7 测试 361）；新增 `docs/practice/W5-02-save-guard-notes.md`；`README.md`；`AGENTS.md` v0.6（361 测试 + 已知坑「保存护栏与确认框」「窗口外层滚动 / 说明折叠 / 输出区固定高度与底部提示」） | `docs/ARCHITECTURE.md`、`docs/practice/W5-02-save-guard-notes.md`、`README.md`、`AGENTS.md` |
| `76d781d` | 12-30 17:02 | W5-03 文档同步 | 同步 W5-03 工具 Schema 与 `tool_calls` 解析文档：`docs/ARCHITECTURE.md`（头部 `60873b5` / 411 测试、§2 能力、§3 目录树、§4 统计截至 `60873b5` 共 52 次、§6.17 工具 Schema 与 tool_calls 选择、§7.25 ~ §7.27 三个新脚本、§7.7 测试 411、§8.2 请求体与响应示例）；新增 `docs/practice/W5-03-tool-schema-notes.md`；`README.md`；`AGENTS.md` v0.7（411 测试 + `tools` 字段拼接 / 响应 DTO 分离 / `tools.json` 同步 / 只选择不执行） | `docs/ARCHITECTURE.md`、`docs/practice/W5-03-tool-schema-notes.md`、`README.md`、`AGENTS.md` |
| `b105251` | 12-30 17:25 | W5-04 文档同步 | 同步 W5-04 本地工具执行器与多轮回调文档：`docs/ARCHITECTURE.md`（头部 `e70a9cf` / 469 测试、§2 能力、§3 目录树、§4 统计截至 `e70a9cf` 共 53 次、§6.18 本地工具执行与多轮回调、§7.28 ~ §7.33 六个新脚本、§7.7 测试 469、§8.2 多轮请求体示例、§8.3 工具执行日志）；新增 `docs/practice/W5-04-tool-executor-notes.md`；`README.md`；`AGENTS.md` v0.8（469 测试 + 已知坑：`ToolExecutor` 唯一改场景入口 + 每调用一个 Undo 组、多轮工具循环与确认框、`affected` 与 `tool_call_id` 配对） | `docs/ARCHITECTURE.md`、`docs/practice/W5-04-tool-executor-notes.md`、`README.md`、`AGENTS.md` |
| `54bc03b` | 12-31 16:52 | W5-05 文档同步 | 同步 W5-05 端到端测试与失败护栏文档：`docs/ARCHITECTURE.md`（头部 `5bec679` / 489 测试 / W5-01 ~ W5-05、§3 目录树、§4 统计截至 `5bec679` 共 57 次提交、§4.1 第 5 周 10 次、§4.8 W5-05 行、§5.1 / §5.2、§6.18 插入「W5-05 失败护栏（补充）」、§7.1 / §7.7 新增 `ToolExecutorTests` 18 并改 489 passed / §7.32 / §7.33、§8.3 完成日志两种文案与回滚失败 Warning、§10.1）；新增 `docs/practice/W5-05-e2e-failure-notes.md`；`README.md`（489 测试 + W5-05 段）；`AGENTS.md` v0.9（489 测试 + 4 条已知坑） | `docs/ARCHITECTURE.md`、`docs/practice/W5-05-e2e-failure-notes.md`、`README.md`、`AGENTS.md` |

> 文档同步提交（`docs/ARCHITECTURE.md`、`docs/practice/W5-05-e2e-failure-notes.md`、`README.md`、`AGENTS.md`）紧随 `5bec679` 之后（`54bc03b`），上方统计口径截至 `54bc03b`；W5-06 文档提交（`docs/weekly/week5.md`、`docs/demo/README.md`、`README.md` 功能清单 v1 草稿、`AGENTS.md` v1.0、`docs/ARCHITECTURE.md`）紧随其后，不计入该口径。

**这一阶段要解决什么**：第 5 周起从「读代码 / 评代码」走到「写工具」——用户一句需求就要得到一个**完整、可编译、带菜单入口、改东西先确认并支持撤销**的 Unity Editor 工具脚本。W5-01 只做前半段「生成 → 校验 → 显示 → 复制」，刻意不落盘：模型生成只是候选，先让用户看全、看明白、能复制出来编译，再在 W5-02 加保存确认与目录护栏。三个任务的输出契约完全不同，所以不复用 `SystemPrompt.Default`（三节 Markdown）或 `ReviewPrompt.System`（纯 JSON 数组），而是单独写 `ScriptGenerationPrompt.System`（只输出一个 ```csharp 代码块），并把 `AGENTS.md` 红线 3「不自动执行」写进 Prompt（确认框 + Undo）。解析侧 `GeneratedScriptParser` 与 `ReviewResultParser` 同一思路：模型输出只是候选，程序负责收卷——不管有没有围栏、带多少解释文字都能提出代码，按同一组 Prompt 规则做五项静态检查（using / `using UnityEngine;` / `using UnityEditor;` / `[MenuItem]` / 无占位符），类名与建议保存路径只接受合法 C# 标识符（防路径越界），失败 / 无 `class` / 大括号不配平都返回中文原因并保留原始回复。实现中遇到一个关键问题：默认 `max_tokens=1024` 时较长的工具脚本会在代码中间被截断（`finish_reason = "length"`），但旧代码仍按成功解析并显示，用户看到的是「显示不全、复制出来明显错误」的半截脚本——修正为：`LLMResult` 暴露 `FinishReason`、生成请求单独传 `max_tokens=4096`、截断或大括号不配平直接判失败不展示 / 不复制；同时把代码预览从「整段文字 + 固定估算高度」改为**逐行绘制**（每行高度由 IMGUI 按实际宽度计算），彻底避免窄窗口 / 中文折行时末尾被裁且滚不到。真实接口试跑 3 个需求（`BatchRenameTool` 89 行 / `CreateCommonFoldersTool` 88 行 / `MissingScriptScanner` 113 行）全部检查通过且离线编译 0 error / 0 warning；超长综合需求 `max_tokens=4096` 完整输出 371 行（`finish_reason=stop`），1024 时截断并按失败处理；测试 280 → 339。W5-02 再把「生成结果」变成「可用的工具文件」，同时守住红线 3：新增 `GeneratedScriptWriter` 作为生成流程**唯一写盘点**，`InspectTarget` 做两道目录护栏（字符串层拒绝绝对路径 / 盘符 / `..` / 子目录 / 非法文件名，`Path.GetFullPath` 解析层确认仍在 `Assets/Editor/Generated/` 下，越界路径连确认框都不弹），`TrySave` 在目标已存在且未显式允许覆盖时拒绝（不静默覆盖），UTF-8 无 BOM、末尾补换行、自动建目录；窗口「保存到 Assets/Editor/Generated」按「护栏 → `EditorUtility.DisplayDialog` 确认（同名文件提示覆盖不可撤销、主按钮「覆盖保存」）→ 落盘 → `AssetDatabase.Refresh()`」顺序执行，**不自动执行生成的脚本**，确认框与状态行都写明需从菜单手动运行。实现中按九思反馈修了两处界面问题：顶部约 1,200 字符的使用说明在 440 宽窗口占 500px+，把「脚本生成」区（含保存按钮）挤出可见范围 → 改为默认折叠的 `Foldout` + 一行流程提示，并给 `OnGUI` 整体套外层纵向滚动；底部「输出」区靠 `ExpandHeight` 分剩余高度，被上方内容压到接近 0 → 改用固定自适应高度 `Clamp(窗高 × 0.45, 240, 520)`（内部仍可滚动）并在末尾加「—— 已到最底部（输出共 N 行 / M 字符）——」提示。测试 339 → 361（`GeneratedScriptWriterTests` 19 + `AIAssistantWindowTests` 3）。W5-03 再往「Agent 循环」迈第一步，但**刻意只做「选择」不做「执行」**：Tool Calling 的本质是模型只返回「调用哪个工具 + 参数」的结构化 JSON，执行权在本地；先用 `EditorToolDefinition` / `EditorToolDefinitions` 把 4 个编辑器工具（`create_object` / `rename_objects` / `set_property` / `add_component`）写成中文 description + JSON Schema（`set_property` 的 `property` 用 13 项枚举约束、`position` 用固定 3 个 number 约束），并导出 `tools.json` 给人评审、用单测逐字符比对钉住代码与文件；`LLMClient` 侧只给非流式 `SendChatAsync` 加可选 `toolsJson`，请求体在闭合括号前拼 `"tools":[...],"tool_choice":"auto"`（不传时与旧请求体逐字节一致，测试锁定），响应解析把 `choices[0].message.tool_calls` 映射为 `ToolCall` 并跳过残缺项——踩点：`JsonUtility` 不支持嵌套原始 JSON 也不支持多态，所以 tools 字段用字符串拼接、响应 DTO 与请求 DTO 拆开（`ResponseMessage` 才有 `tool_calls`，`ChatMessage` 不能加字段）；模型返回的 `arguments` 是「JSON 字符串」，要再解析一次才是参数对象（留给 W5-04）；Tool Calling 响应 `content` 为空、`finish_reason = "tool_calls"`，成功判定不能依赖 `content` 非空。窗口「工具调用（只选择，不执行）」区把「模型选得对不对」做成可见验收：输入「把 Cube 改名」点「测试工具选择」显示 `1. rename_objects` 与参数 JSON，场景不变；真实接口两轮 5 条指令（含 5 个工具各至少一次）均 5/5 返回预期 tool call。测试 361 → 411（`EditorToolDefinitionsTests` 23 + `ToolCallTests` 17 + `LLMClientTests` 10）。W5-05 把「能跑」推进到「可交付」：先用 5 条真实自然语言指令（含模糊指令「把场景整理一下」与错误指令「把 Wall 的 static 设为 true」）在窗口里端到端试跑并逐条记录，再针对暴露出的缺口加护栏——System Prompt 末尾明确「指令模糊、缺少对象名或工具做不了时不要猜、不要调工具，直接请用户补充」；执行器失败或异常时用 `Undo.RevertAllDownToGroup` 回滚本次 Undo 组（异常前已做的部分修改不残留、失败调用不在撤销栈留下空记录）；完成状态行与日志在有失败调用时写明「成功 X 个，失败 Y 个，失败调用未修改场景」；`set_property` 的 `tag` 改为先用 `InternalEditorUtility.tags` 校验（Unity 2022 赋未定义 tag 不抛异常，只打日志并静默不生效，单靠 catch 会误报成功）。同时新增 `ToolExecutorTests` 18 个直接在 EditMode 测试运行器的临时场景里真实调用执行器：踩到「运行器先打开了未保存的 untitled 临时场景，再调 `EditorSceneManager.NewScene(..., Additive)` 会抛 `InvalidOperationException`」的坑，改为复用运行器场景并在 TearDown 只销毁测试新增物体 + `Undo.ClearAll()`；测试 469 → 489。

**W5-06 收尾（第 5 周复盘 + demo v1 脚本 + README 功能清单草稿）**：`docs/weekly/week5.md` 按 week4 格式记录 W5-01 ~ W5-06 的产出、提交、量化数据（5 条指令 5/5、3 个生成需求编译 0/0、4 轮真实接口试跑、测试 280 → 489）、卡点、第 6 周调整与验收对照；`docs/demo/README.md` 写好 60–90 秒 demo v1 的 3 句旁白、分镜时间轴（输入指令 → 每轮确认框 → 改名 / Static → `[AI 总结]` → Ctrl+Z 还原）、录制前准备、录制与剪辑步骤、检查清单（视频文件 `docs/demo/demo-v1.mp4` 需九思在 Unity 实机录制；12-31 九思决定暂时跳过，不阻塞第 6 周）；`README.md` 新增「功能清单（v1 草稿）」12 项功能表 + 适用对象 / 已知限制 / Roadmap，并把第 5 周学习进度改为完成态；`AGENTS.md` 升 v1.0。本周没有新的功能代码，测试仍为 489。

### 4.9 第 6 周：作品化 — 设置页状态提示、请求用量、项目叙事、技术文章与 v1.0 发布（2026-12-31 起）

| 提交 | 时间 | 任务 | 改动要点 | 影响脚本 / 文件 |
|---|---|---|---|---|
| `e7b9730` | 12-31 17:29 | W6-01 | 设置页请求参数与窗口状态条：新增 `LLMRequestSettings.cs`（EditorPrefs 存温度 0~2 / 最大 token 64~8192 / 超时 1~300 秒，默认 1.0 / 1024 / 30；`ClampTemperature` / `ClampMaxTokens` / `ClampTimeoutSeconds`、`ResetToDefaults`、`CreateClient(config)`、`FormatSummary`）；`LLMClient` 构造新增可选 `temperature`（`double?`，null 时请求体不带该字段）与 `defaultMaxTokens`（属性 `Temperature` / `DefaultRequestMaxTokens`），`BuildRequestBody` / `BuildMessagesRequestBody` 末尾可选 `temperature`（排在 tools 之前，`FormatTemperature` 不变文化格式），`SendChatStreamAsync` / `SendChatWithMessagesAsync` 的 `maxTokens` 默认改 0（用客户端默认值），三条请求日志第一行输出 `FormatRequestParamsLog`（`temperature=…，max_tokens=…，超时=…s`）；设置页新增「请求参数」区（温度滑块 / 最大 token / 超时 / 应用 / 恢复默认，越界钳制提示）；窗口顶部新增状态条 `HeaderStatusKind`（就绪 / 请求中…（操作）/ 出错：原因）与参数摘要（`OnEnable` / `OnFocus` 刷新），5 条请求链路改用 `CreateClient` 并接入状态，生成脚本 `max_tokens = max(设置值, 4096)`；新增 `LLMRequestSettingsTests` 11 + `LLMClientTests` +14 + `AIAssistantWindowTests` +5（测试 489 → 519）；记录见 `docs/practice/W6-01-request-settings-notes.md` | `LLMRequestSettings.cs`（+ `.meta`）、`LLMClient.cs`、`AIAssistantSettingsWindow.cs`、`AIAssistantWindow.cs`、`LLMRequestSettingsTests.cs`（+ `.meta`）、`LLMClientTests.cs`、`AIAssistantWindowTests.cs` |
| `be14e0f` | 12-31 17:31 | W6-01 文档 | 同步 W6-01 文档：`docs/ARCHITECTURE.md`（头部 / §2 / §3 / §4 统计截至 `e7b9730` 共 60 次提交 / §4.9 / §5 / §6.19 / §7.1 / §7.2 / §7.5 ~ §7.7 / §7.34 / §8.3 / §10.1）、`docs/practice/W6-01-request-settings-notes.md`（验收时「日志看不到参数」的排查与 `FormatRequestParamsLog` 修正）、`README.md`（功能清单第 13 项 / 测试 519 / 第 6 周进行中）、`AGENTS.md` v1.1（新增 4 条 W6-01 已知坑） | `docs/ARCHITECTURE.md`、`docs/practice/W6-01-request-settings-notes.md`、`README.md`、`AGENTS.md` |
| `849ee06` | 12-31 17:40 | W5-06 收尾 | demo v1 视频 12-31 决定暂时跳过：`docs/weekly/week5.md` 验收对照 demo 行划掉注「暂时跳过」、Excel 行按核对结果勾上；`docs/demo/README.md` 顶部状态；`README.md` / `AGENTS.md` / `docs/ARCHITECTURE.md` 目录与 §7.8 描述改为「暂时跳过，需要时按清单录制」 | `docs/weekly/week5.md`、`docs/demo/README.md`、`README.md`、`AGENTS.md`、`docs/ARCHITECTURE.md` |
| `b4a3b0f` | 01-01 19:25 | W6-02 | 请求用量统计、费用估算与请求日志：新增 `RequestUsageRecord.cs`（`UsageScenario` 五种场景；`Create` 优先服务端 usage、成功无 usage 按 `ContextPacker.EstimateTokens` 2 字符 / token 粗估并标 `TokensEstimated`、失败记 0 与 `ErrorKind`）、`RequestCostEstimator.cs`（DeepSeek 公开价目：`deepseek-chat` 输入 2 / 输出 8 元每百万 token、`deepseek-reasoner` 4 / 16，未知模型默认 2 / 8，`IsKnownModel`）、`RequestUsageLog.cs`（`FormatMetrics` / `FormatSummary` / `FormatConsoleLog` / `FormatDuration` / `FormatCost`（¥ 4 位小数）/ `BuildJsonLine`（无 Key / 请求头字段））、`RequestUsageWriter.cs`（`TryAppend` 追加写 `{项目根}/Logs/ai-assistant-requests.jsonl`，UTF-8 无 BOM，失败返回中文原因不抛异常）；`LLMResult` 新增 `DurationMilliseconds` 与 `WithDuration`（`WithAttempts` 保留耗时）；`LLMClient` 三个 `Send*` 用 `Stopwatch` 记录总耗时（流式重试循环抽取 `SendChatStreamWithRetryAsync`）；窗口新增 `_lastUsageSummary` / `RecordRequestUsage` / `DrawUsageFooter`（窗口底部固定显示最近一次请求的耗时 / token / 费用估算），五条链路 6 处接入（对话 / 审查 / 生成脚本 / 工具选择 / AI 操作每轮 + 强制总结轮）；新增 `RequestUsageLogTests` 26 + `RequestUsageWriterTests` 9 + `LLMClientTests` +2（测试 519 → 556）；记录见 `docs/practice/W6-02-usage-cost-notes.md` | `RequestUsageRecord.cs`（+ `.meta`）、`RequestCostEstimator.cs`（+ `.meta`）、`RequestUsageLog.cs`（+ `.meta`）、`RequestUsageWriter.cs`（+ `.meta`）、`LLMResult.cs`、`LLMClient.cs`、`AIAssistantWindow.cs`、`RequestUsageLogTests.cs`（+ `.meta`）、`RequestUsageWriterTests.cs`（+ `.meta`）、`LLMClientTests.cs` |
| `939a890` | 01-01 19:30 | W6-02 文档 | 同步 W6-02 文档：`docs/ARCHITECTURE.md`（头部 / §2 / §3 / §4 统计截至 `b4a3b0f` 共 63 次提交 / §4.1 / §4.9 / §5 / §6.20 / §7.1 ~ §7.7 / §7.35 ~ §7.38 / §8.1 / §8.3 / §10.1）、新建 `docs/practice/W6-02-usage-cost-notes.md`、`README.md`（功能清单第 14 项 / 556 测试 / 第 6 周 2/6）、`AGENTS.md` v1.2（新增 5 条 W6-02 已知坑：请求用量记录调用、耗时只在公开 `Send*` 统计、费用估算不是账单、请求日志 `Logs/` 不含密钥、窗口底部摘要固定可见） | `docs/ARCHITECTURE.md`、`docs/practice/W6-02-usage-cost-notes.md`、`README.md`、`AGENTS.md` |
| `b675f0e` | 01-01 21:20 | W6-05 发布材料 | 新增 MIT `LICENSE`（Copyright (c) 2027 StrangeHeart）与 `docs/release/v1.0.md`（GitHub Release 正文源稿，4,226 字符：能做什么 / 四道闸门 / 4 个可复现数字 / 三步上手 / 里程碑 / 已知限制 / 文档，链接用 GitHub 绝对地址）；`README.md`（版本行 v1.0 · MIT、Roadmap W6-05 ✅、文档导航加 `docs/release/v1.0.md` 与 `LICENSE`、目录结构加 `LICENSE`、新增「许可证」节、学习进度 5/6）；`AGENTS.md` v1.5（目录树 / 验收项「发版 / 改发布材料」/ 已知坑「发版与 Release」）；`docs/demo/README.md`（W6-05 复核仍不录）；`docs/ARCHITECTURE.md` 同步（头部 / §2 / §3 / §4 统计 / §4.1）；`docs/practice/W4-02-review-prompt-notes.md` 与 ARCHITECTURE 清理 3 处转义反引号残留；打 annotated tag `v1.0` 并转公开、发布 GitHub Release v1.0（id `506495973`）；无代码改动，测试仍 556 | `LICENSE`、`docs/release/v1.0.md`、`README.md`、`AGENTS.md`、`docs/demo/README.md`、`docs/ARCHITECTURE.md`、`docs/practice/W4-02-review-prompt-notes.md` |
| `5498522` | 01-01 19:55 | W6-03 文档 | 重写项目叙事 `README.md`（30 秒看懂 / 四道闸门 / 4 个可复现数字 / 4 张实机截图 / 功能清单 14 项 / Mermaid 架构图 / 三步安装与配置 / 4 个使用示例 / 10 条已知限制 / Roadmap / 文档导航 / 6 行学习进度）；新增 `docs/images/` 4 张实机截图（`01-main-window.png` / `02-tool-confirm.png` / `03-tool-summary.png` / `04-generate-script.png`）与 `docs/images/README.md`、`docs/practice/W6-03-readme-notes.md`；`docs/ARCHITECTURE.md` 同步（头部 / §2 / §3 / §4 / §4.1 / §4.9 补 `939a890` 行 + W6-03 阶段小结 / §10.1）；`AGENTS.md` v1.3（+3 条已知坑：README 图片命名固定按名引用、README 数字口径一致、架构图用 Mermaid） | `README.md`、`docs/ARCHITECTURE.md`、`docs/images/`（4 张 PNG + `README.md`）、`docs/practice/W6-03-readme-notes.md`、`AGENTS.md` |
| `本次 W6-06` | 01-01 21:45 | W6-06 文档 | 新增 `docs/weekly/week6.md`（第 6 周复盘：W6-01 ~ W6-06 产出与提交、关键数字、3 条收获、12 条卡点、发布数据快照（截至 2027-01-01 21:30：public / MIT、star 0 / fork 0 / watch 0 / open issue 0、1,830 KB / 210 文件、68 次提交、Release v1.0 id `506495973`、traffic 浏览 1 次 / clone 0、掘金阅读数待后台补录）、24h / 72h 观察口径、第 7 周决定「按原计划做 AI NPC 对话 Demo」与备选触发条件、验收对照）；`README.md`（学习进度 6/6、Roadmap W6-06、`docs/weekly/` 导航、第 7 周计划行）；`AGENTS.md` v1.6（目录树 / 验收项「写周复盘时」/ 已知坑「周复盘与发布数据口径」）；`docs/ARCHITECTURE.md` 同步（头部 / §2 / §3 / §4 / §4.1 / §4.9 / §10.1）；Excel「进度复盘」第 9 行写入（最大收获 227 字 / 主要卡点 221 字 / 下周调整 179 字，行高调为 384）；无代码改动，测试仍 556 | `docs/weekly/week6.md`、`README.md`、`AGENTS.md`、`docs/ARCHITECTURE.md` |

**W6-01 阶段小结**：第 6 周从「功能能用」进入「可配置、状态可见」。请求参数（温度 / 最大 token / 超时）不再写死——存 `EditorPrefs`、设置页可改、每次请求前 `CreateClient` 重新读取快照，改完不重启不重编译即生效；窗口顶部状态条统一承接五条请求链路的「就绪 / 请求中…（操作）/ 出错：原因」，并显示当前生效参数。验收时发现「Console 看不到 `"max_tokens":2048` / `"temperature":0.5`」并非代码丢参数，而是这两个字段位于长请求体（System Prompt 在前）的末尾、不展开滚动看不到：补充 `FormatRequestParamsLog` 把生效参数放到日志第一行，并新增设置 → 客户端 → 请求体的链路测试锁定；无头 Unity 验证 519/519 passed。W6-01 完成时测试 **519 个**；`AGENTS.md` 升 v1.1。

**W6-02 阶段小结**：第 6 周第二项把「用量可见」补齐。每次请求结束后窗口底部固定区显示 `最近一次请求：场景 · 模型 … · 耗时 X.XXs · 输入 … / 输出 … / 合计 … tokens（服务端 usage | 按字符粗估） · 费用约 ¥0.00xx`，Console 同步打印并把记录以 JSON Lines 追加到 `Logs/ai-assistant-requests.jsonl`（已 gitignore，**不放 Key / 请求头**）。实现上把「估算口径」拆成四个纯逻辑文件：`RequestUsageRecord`（usage 优先、无 usage 用 `ContextPacker.EstimateTokens` 2 字符 / token 粗估并标 `TokensEstimated`、失败记 0 + 错误类别）、`RequestCostEstimator`（DeepSeek 公开价目 chat 2 / 8、reasoner 4 / 16，未知模型默认 2 / 8 并标注）、`RequestUsageLog`（摘要 / Console / 耗时与费用格式 / JSON 行，不变文化、¥ 4 位小数）、`RequestUsageWriter`（唯一写文件处，UTF-8 无 BOM 追加，失败返回中文原因不抛异常）；`LLMResult` 加 `DurationMilliseconds` 与 `WithDuration`，`LLMClient` 三个 `Send*` 用 `Stopwatch` 记录整次调用总耗时（含重试与退避，流式重试循环抽成 `SendChatStreamWithRetryAsync`）；窗口 `RecordRequestUsage` 接入五条链路共 6 处（AI 操作每轮 + 强制总结轮），`DrawUsageFooter` 放外层滚动之外固定可见。验证：离线编译 0 / 0，无头 Unity 556 / 556 passed（+37），Unity 验收通过。测试 **556 个**；`AGENTS.md` 升 v1.2。

**W6-03 阶段小结**：第 6 周第三项把仓库首页从「学习日志 + 功能清单草稿」改成面向陌生人的项目叙事：`README.md` 先讲清「是什么 / 给谁用 / 解决什么问题」与四道闸门（只读先审、生成但不乱写、改场景先确认、用量透明），接四个可复现数字、4 张 Unity 实机截图（`docs/images/`，整屏 1920×1030 与确认框特写 454×209，人工复核无 Key / 无配置文件 / 无无关窗口）、功能清单 14 项、Mermaid 架构图与「一次执行 AI 操作怎么走」、三步安装与配置、4 个使用示例、10 条已知限制、Roadmap、文档导航与 6 行学习进度；截图清单与截法写在 `docs/images/README.md`，实现记录写在 `docs/practice/W6-03-readme-notes.md`。README 中的相对链接与 4 张截图文件逐一校验存在、数字与 `docs/practice/` 口径核对一致。本任务无代码改动，测试仍为 **556 个**；`AGENTS.md` 升 v1.3（新增 README 图片命名 / 数字口径 / Mermaid 架构图 3 条已知坑）。

**W6-04 阶段小结**：第 6 周第四项把作品从仓库推到公开平台。先在 `docs/articles/w6-04-technical-article.md` 写正文源稿（5 节：为什么做 / 架构的三个唯一入口 / SSE 字节级难点 / Tool Calling 确认与回滚闭环 / 评测、用量与三句收获；约 1,926 汉字，落在 1500–2500 字区间），配 3 张实机截图引用与 1 个架构代码块，并写 `docs/articles/w6-04-publish-guide.md`（主 / 备选标题、88 字摘要、标签、配图上传表、掘金 / 知乎 / 公众号步骤、发布前检查清单）。九思于 2027-01-01 约 21:00 在掘金发布《模型只提议，程序做动作：我在 Unity 编辑器里给 AI 装了四道闸门》<https://juejin.cn/post/7725440102507905051>；页面实际配图 2 张（01 主窗口 / 03 执行结果），草稿中的 02 确认框图未上传，满足验收「配 2 张图」；九思给的 `/spost/…` 是分享短链（桌面浏览器 404），规范链接为 `/post/7725440102507905051`，回填一律用后者。校验：正文数字与 README / `docs/practice/` 一致（556 测试、4 雷 5 轮 4/4、行号 20/20、误报 0、3 个生成脚本 89 / 88 / 113 行编译 0/0、单价 chat 2/8 与 reasoner 4/16）；规范链接可正常访问；无 Key / 本机路径入文；无代码改动，测试仍为 **556 个**。`AGENTS.md` 升 v1.4（新增技术文章链接与数字口径已知坑）。仓库已于 W6-05 转公开，文章文末 GitHub 链接对读者生效。

**W6-05 阶段小结**：第 6 周第五项把作品变成「公开可访问的 v1.0」，演示视频按九思决定暂不录。转公开前先做发布前扫描（`sk-` 密钥、本机路径、邮箱 0 命中；入库二进制仅 `docs/images/` 4 张截图；`Logs/` 等运行产物未入库），并清理文档里 3 处转义反引号残留。新增 MIT `LICENSE` 与 `docs/release/v1.0.md`（GitHub Release 正文源稿，4,226 字符；链接全部用 GitHub 绝对地址与 `raw.githubusercontent.com/.../v1.0/...` 图片），`README.md` 增加发布版本入口 / 许可证节与 5/6 进度，`AGENTS.md` 升 v1.5（发版验收项与「发版与 Release」已知坑）。发布：`b675f0e`（tag `v1.0` 指向它）推送 `main`，annotated tag `v1.0` 推送；九思确认「转公开并发布 Release」「MIT」后调用 GitHub REST API 把仓库改为 public 并创建 Release（id `506495973`，`2027-01-01T13:20:59Z` 发布，正文与源稿逐字符一致 4,226 / 4,226），未登录访问仓库首页 / Release / LICENSE / raw README / raw 图片 / raw 发布说明均 200，`v1.0` 是唯一发布 tag。无代码改动，测试仍为 **556 个**；演示视频暂缓（按 `docs/demo/README.md` 需要时补录，不移动 tag）。

**W6-06 阶段小结**：第 6 周最后一项把「作品化」收口成一份带数据的复盘。`docs/weekly/week6.md` 按 `_template.md` + `week5.md` 格式记录 W6-01 ~ W6-06 的产出与提交（本周 10 次提交，截至 `6cfe5c0` 共 68 次、含本次 69 次）、关键数字（测试 489 → 519 → 556、5 个新 Core 脚本、README 304 行 / 38 个本地链接、文章约 1,926 汉字、Release Notes 4,226 字符）、3 条收获、12 条卡点与解决、下周调整（3 条可执行）、验收对照；新增 §8 发布数据、反馈与第 7 周决定：数据快照截至 2027-01-01 21:30（仓库 public / MIT、star 0 / fork 0 / watch 0 / open issue 0、1,830 KB / 210 个文件、68 次提交、Release v1.0 id `506495973`、traffic 浏览 1 次 / clone 0、掘金阅读 / 点赞 / 收藏 / 评论前台不显示、待九思在创作中心 24h 后补录），明确「发布约 30 分钟 0 数据是样本不足，不是结论」，定下 24h / 72h 观察节点与阈值；九思 2027-01-01 21:30 确认**第 7 周按原计划做 AI NPC 对话 Demo**（备选方案保留触发条件：W7-01 ~ W7-03 自测未过验收线或连续两天无推进则止损转作品集 + STAR 话术 + 投递）。同步 `README.md`（学习进度 6/6、Roadmap W6-06、`docs/weekly/` 导航）、`AGENTS.md` 升 v1.6（验收项「写周复盘时」+ 已知坑「周复盘与发布数据口径」）、`docs/ARCHITECTURE.md`；Excel「进度复盘」第 9 行写入第 6 周最大收获 / 主要卡点 / 下周调整。第 1 ~ 6 周累计 36/36；无代码改动，测试仍为 **556 个**。

---

## 5. 架构与模块职责

### 5.1 分层

```
┌───────────────────────────── UI 层（UnityAiAssistant.Editor.UI）──────────────────────────────┐
│  AIAssistantWindow.cs                      AIAssistantSettingsWindow.cs                       │
│  菜单 Window/AI 助手                        菜单 Window/AI 助手设置                              │
│  输入 / 发送·停止 / 输出区 / 顶部状态条 / 底部用量  当前状态 / 请求参数（温度·token·超时） / 临时 Key / 路径 │
└───────────────┬────────────────────────────────────────────────┬──────────────────────────────┘
                │ 调用（读取配置、发请求、展示结果）                │ 调用（读取/修改配置）
                ▼                                                ▼
┌──────────────────────────── Core 层（UnityAiAssistant.Editor.Core）───────────────────────────┐
│  LLMConfig.cs                    LLMClient.cs                          LLMResult.cs           │
│  配置读取 / Key 优先级 / 校验      POST 请求 / 流式 SSE / 超时 / 重试     结果对象 / 错误分类   │
│  保存 / 删除 / 掩码 / 路径偏好     取消 / 解析 / 中文提示                                            │
│  LLMRequestSettings.cs（W6-01）  EditorPrefs 存温度 / 最大 token / 超时 + 钳制 + CreateClient      │
│                                  SseParser.cs          SseDownloadHandler.cs                  │
│                                  SSE 增量解析（纯逻辑）  DownloadHandlerScript 收字节并入队     │
│                                  SystemPrompt.cs                                               │
│                                  System Prompt 常量 + 输出结构校验（结论 / 代码 / 注意事项）    │
│                                  ContextPacker.cs                                              │
│                                  选中脚本读取 / 8k 预算截断 / token 粗估 / user message 拼接    │
│                                  CodeBlockParser.cs                                           │
│                                  按 ``` 围栏切分文本 / 代码块、语言名、标题与统计文案（纯逻辑）  │
│                                  ScriptReviewInput.cs                                         │
│                                  审查输入准备：选中 .cs 全文 / 带行号文本 / 行数与字符统计      │
│                                  ReviewPrompt.cs + CodeReviewResult.cs + ReviewResultParser.cs │
│                                  审查 Prompt / 结果模型与排序 / 容错 JSON 解析与失败降级        │
│                                  ReviewIssueLocator.cs                                        │
│                                  问题定位（行号钳制 / OpenAsset 跳行）与卡片 / 剪贴板 / 日志文案  │
│                                  ReviewReportBuilder.cs + ReviewReportWriter.cs               │
│                                  审查报告 Markdown 生成（清单表 / 修复前后对比）与项目根目录落盘  │
│                                  ScriptGenerationPrompt.cs                                     │
│                                  生成专用 System Prompt（单文件单类 / using / MenuItem / 安全底线）│
│                                  GeneratedScriptResult.cs + GeneratedScriptParser.cs          │
│                                  生成结果模型 / 代码与类名提取 / 五项检查 / 截断与括号配平判定   │
│                                  GeneratedScriptWriter.cs                                      │
│                                  生成脚本落盘：目录护栏 / 覆盖保护 / 确认与保存文案（唯一写盘点） │
│                                  EditorToolDefinition.cs + EditorToolDefinitions.cs            │
│                                  W5-03 工具参数 Schema / 4 个工具定义 / SystemPrompt / tools JSON │
│                                  ToolCall.cs                                                   │
│                                  W5-03 模型返回的工具调用模型（Id / Name / ArgumentsJson）与文案 │
│                                  ToolArguments.cs + ToolInvocation.cs                         │
│                                  W5-04 arguments JSON 解析 / 4 个工具参数校验（纯逻辑）         │
│                                  ToolExecutionResult.cs + ToolConversation.cs + ToolAgentPrompt.cs │
│                                  W5-04 结果与回传 JSON / 多轮 messages / 执行 Prompt 与文案      │
│                                  ToolExecutor.cs                                              │
│                                  W5-04 本地工具执行器：唯一改场景入口（4 工具 / Undo / 失败回滚） │
│                                  RequestUsageRecord.cs + RequestCostEstimator.cs（W6-02）      │
│                                  请求用量记录（usage 优先 / 字符粗估）/ 费用估算（单价表）       │
│                                  RequestUsageLog.cs + RequestUsageWriter.cs（W6-02）           │
│                                  用量摘要 / JSON 行（无 Key）/ 追加写 Logs/ai-assistant-…       │
└───────────────┬───────────────────────────────────────────────────────────────────────────────┘
                │ HTTPS POST {baseUrl}/chat/completions（Bearer 放请求头，不写日志）
                ▼
┌──────────────────────────── 外部依赖 ─────────────────────────────┐
│  DeepSeek 或任意 OpenAI 兼容接口    ｜    Unity 本地配置 / 环境变量   │
└───────────────────────────────────────────────────────────────────┘

测试层（UnityAiAssistant.Editor.Tests）：只引用 Core，纯逻辑不联网，用临时文件与静态方法验证。
```

**依赖规则**：

| 方向 | 允许 | 说明 |
|---|---|---|
| UI → Core | ✅ | 窗口只调用 Core 的公开 API；不直接拼 JSON 或发请求 |
| Core → UI | ❌ | Core 不引用任何 EditorWindow，便于单测 |
| Tests → Core | ✅ | 测试可访问 `internal` 静态方法（同程序集） |
| Core → UnityEditor | `LLMConfig` 用 `EditorPrefs`；`ContextPacker` 用 `Selection` / `AssetDatabase`；`ScriptReviewInput` 经 `ContextPacker.TryReadSelectedScriptText` 读选中脚本；`ReviewIssueLocator` 用 `AssetDatabase.LoadAssetAtPath` / `OpenAsset` 定位脚本；`LLMClient` / `SseDownloadHandler` 用 `UnityWebRequest`；`ReviewReportBuilder` / `ReviewReportWriter` 只用 `System.*`（不碰 Unity API）；`ScriptGenerationPrompt` / `GeneratedScriptResult` / `GeneratedScriptParser` / `GeneratedScriptWriter` 只用 `System.*`（不碰 Unity API；`AssetDatabase.Refresh` 由窗口在保存成功后调用）；`EditorToolDefinition` / `EditorToolDefinitions` / `ToolCall` 只用 `System.*`（W5-03 只定义 Schema 与解析结果，不执行任何场景操作）；`ToolArguments` / `ToolInvocation` / `ToolExecutionResult` / `ToolConversation` / `ToolAgentPrompt` 只用 `System.*`（W5-04 的纯逻辑部分，可离线单测）；**只有 `ToolExecutor` 调 Unity Editor API 改场景**（`Undo` / `GameObject` / `PrefabUtility` / `AssetDatabase.LoadAssetAtPath` / `EditorSceneManager.MarkSceneDirty` / 反射 `Type`）；W6-02 的 `RequestUsageRecord` / `RequestCostEstimator` / `RequestUsageLog` / `RequestUsageWriter` 只用 `System.*`（`Application.dataPath` 由窗口传给 `TryAppend`） | 整个程序集本就是 Editor-only，无需再拆 |

### 5.2 模块职责速查

| 模块 | 对外职责 | 不负责 |
|---|---|---|
| `LLMConfig` | 决定「用哪个 Key、哪个地址、哪个模型」；读写本地配置；校验 `baseUrl`；掩码 | 不发请求、不管重试、不碰 UI |
| `LLMClient` | 发请求（普通 / 流式 SSE；非流式可带可选 `toolsJson` 追加 `tools` + `tool_choice:"auto"`；W5-04 新增 `SendChatWithMessagesAsync` 用完整 messages 数组发多轮工具对话）、超时、重试、取消、解析成功/失败响应（含 `tool_calls`）、生成中文提示、打日志（W6-01：可选 `temperature` / `defaultMaxTokens`，请求体可选 `temperature`，请求日志第一行输出生效参数摘要；W6-02：三个 `Send*` 用 `Stopwatch` 把总耗时写入 `LLMResult.DurationMilliseconds`） | 不读写配置文件、不碰 EditorWindow、不保存历史、不执行工具 |
| `LLMRequestSettings` | W6-01：请求参数（温度 0~2 / 最大 token 64~8192 / 超时 1~300 秒）的 `EditorPrefs` 存取、钳制、恢复默认、`CreateClient(config)`（每次请求前读最新参数）、`FormatSummary` 单行摘要 | 不发请求、不管 Key / 模型 / baseUrl（仍在 `LLMConfig`）、不碰 UI |
| `RequestUsageRecord` | W6-02：一次请求的用量记录（`UsageScenario` + 模型 / token / `TokensEstimated` / 耗时 / 成功 / `ErrorKind` / `Attempts` / `CostCny`）；`Create` 纯函数：失败记 0，成功优先服务端 `usage`，无 `usage` 按字符粗估（2 字符 / token） | 不发请求、不写文件、不碰 UI；不持有 Key |
| `RequestCostEstimator` | W6-02：按 token 估算费用（元）——模型名包含匹配单价表（chat 2 / 8、reasoner 4 / 16、未知默认 2 / 8），`Estimate` / `ResolvePrice` / `IsKnownModel` | 不是账单、不读配置、不写文件、不碰 UI |
| `RequestUsageLog` | W6-02：用量文案与 JSON 行——`FormatMetrics` / `FormatSummary` / `FormatConsoleLog` / `FormatDuration` / `FormatCost` / `BuildJsonLine`（含 JSON 转义，字段固定、无密钥 / 请求头字段） | 不写文件（委托 `RequestUsageWriter`）、不碰 UI |
| `RequestUsageWriter` | W6-02：用量日志落盘（唯一写文件处）——`ResolveLogPath`（`{项目根}/Logs/ai-assistant-requests.jsonl`）、`TryAppend` 追加写（UTF-8 无 BOM、自动建目录、失败返回中文原因不抛异常） | 不生成内容（委托 `RequestUsageLog`）、不碰 UI |
| `LLMResult` | 承载一次调用的结果（成功内容 / token / `FinishReason` / `ToolCalls`（W5-03）/ 错误类别 / 尝试次数 / `DurationMilliseconds` 与 `WithDuration`（W6-02）） | 不做 I/O、不管状态机、不执行工具 |
| `SseParser` | 把任意切分的 SSE 字节流解析成 `Delta` / `Done` 事件，并收集 `usage` / `finish_reason` / 错误 | 不碰网络、不碰 UnityAPI 之外的线程或界面，不发回调 |
| `SseDownloadHandler` | `DownloadHandlerScript` 子类：`ReceiveData` 收字节 → 喂 `SseParser` → 事件入队（加锁）；保留前 4KB 原始文本供错误提取 | 不解析业务语义、不调用 UI |
| `SystemPrompt` | 定义 `Default`（角色 / 范围 / 硬约束 / 固定三节输出格式）、三节标题常量与 `FindMissingSections` 结构校验 | 不拼请求体、不调用 UI、不做网络请求 |
| `ContextPacker` | 读取 Project 当前选中的 `.cs` 脚本（`Selection` / `AssetDatabase` / 磁盘，全文读取 `TryReadSelectedScriptText` 同时供 W4-01 `ScriptReviewInput` 复用），按 8,000 字符预算截断（优先换行回退）、粗估字符 / token，并把「脚本说明 + csharp 代码块 + 问题」拼成 user message | 不改 `LLMClient`、不发请求、不碰 UI、不修改源文件 |
| `CodeBlockParser` | 把输出区文本按 ` ``` ` 围栏切成普通文本 / 代码块片段（含流式未闭合块），提供语言显示名、代码块标题与验收统计文案 | 不碰 UI / 剪贴板、不做语法高亮、不改写原文 |
| `ScriptReviewInput` | 审查输入准备（W4-01）：读取选中 `.cs` 全文（经 `ContextPacker.TryReadSelectedScriptText`），生成行号前缀文本（`N` + `\|` + 原文，右对齐、空行不带尾随空格），统计行数 / 字符数 / token 粗估，输出摘要 / Console 日志 / 预览文案 | 不截断、不发请求、不改源文件、不碰 UI；超过 8,000 字符只打超预算标记，截断 / 分段策略留给 W4-02 |
| `ReviewPrompt` | 审查专用 Prompt（W4-02）：`System`（角色 + 六类审查项 + 硬约束 + 纯 JSON 数组 Schema + 无答案泄漏样例）、`MaxIssues = 8`、字段名常量、`BuildUserMessage` 拼行号说明 + 路径 + 带行号全文 | 不发请求、不解析回复、不碰 UI；不复用 `SystemPrompt.Default`（格式冲突） |
| `CodeReviewResult` | 审查结果模型（W4-02）：`ReviewSeverity.Normalize` / `GetRank`（中英文别名归一为高 / 中 / 低）、`ReviewIssue` 四字段、`CodeReviewResult` 成功 / 降级结果、各严重度与异常条目计数、`GetSortedIssues()`（严重度 → 行号，稳定） | 不做 JSON 解析、不碰 UI、不改原始回复 |
| `ReviewResultParser` | 审查回复解析（W4-02）：剥 ` ``` ` 围栏 + 括号配对提取 JSON 数组、逐条字段校验与跳过、`line` 容错、`severity` 归一、`[]` 成功 0 条、失败返回降级结果（保留 `RawText` + 中文原因） | 不调模型、不碰 UI、不依赖 `JsonUtility` |
| `ReviewIssueLocator` | 审查问题定位与复制（W4-03）：行号解析与越界钳制（`ResolveTarget` / `LineTarget`）、卡片 / 剪贴板 / 状态 / Console 日志文案（纯函数）、`TryOpenAtLine` 用 `AssetDatabase.OpenAsset` 打开脚本并跳到对应行（失败返回原因不抛异常） | 不解析模型回复、不碰 UI、不修改脚本文件 |
| `ReviewReportBuilder` | 审查报告生成（W4-05）：`BuildReport` 生成 Markdown 报告（标题 / 元信息 / 概览 / 问题清单表 / 逐条修复前后对比），`BuildIssueList` 生成紧凑问题清单，时间戳文件名、统计摘要、导出 / 复制文案（全部纯函数） | 不写文件、不碰 UI、不调模型、不编造「修复前」代码 |
| `ReviewReportWriter` | 审查报告落盘（W4-05）：`TryExport` 写项目根目录 `review-report-yyyyMMdd-HHmmss.md` + `review-report.md`（UTF-8 无 BOM），失败返回中文原因不抛异常 | 不生成内容（委托 `ReviewReportBuilder`）、不碰 UI、不决定路径 |
| `ScriptGenerationPrompt` | 脚本生成专用 Prompt（W5-01）：`System`（角色 + 单文件单类 / using / `[MenuItem]` / 无占位符 / 确认框与 Undo 安全底线 + 只输出一个 ```csharp 代码块）、`GeneratedFolder`、`CodeFence`、`MaxTokens = 4096`、`BuildUserMessage` | 不发请求、不解析回复、不碰 UI；不复用 `SystemPrompt` / `ReviewPrompt`（输出契约不同） |
| `GeneratedScriptResult` | 生成结果模型（W5-01）：原始回复 / 规范化代码 / 类名 / 建议保存路径 / 行数与字符数 / 五项检查 / 占位符明细 / 失败原因 / `PassesChecks` / `FailedCheckCount` | 不做解析、不写文件、不碰 UI |
| `GeneratedScriptParser` | 生成回复解析（W5-01）：`Parse(reply, truncated)` 提取代码（优先 csharp 且含 class 的围栏块，兼容裸代码）、识别类名、`BuildSavePath` 防路径越界、五项检查（using / UnityEngine / UnityEditor / MenuItem / 无占位符）、截断与大括号配平判失败；检查清单 / 摘要 / 同名提醒 / 日志 / 输出区摘要 / 复制文案（纯函数） | 不写文件、不编译、不碰 UI、不调模型；不依赖 Unity API |
| `GeneratedScriptWriter` | 生成脚本落盘（W5-02）：`InspectTarget` 两道目录护栏（只允许 `Assets/Editor/Generated/{合法标识符}.cs`，字符串层 + `Path.GetFullPath` 前缀校验）、`TrySave` 覆盖保护 / UTF-8 无 BOM / 末尾补换行 / 自动建目录、`BuildFileContent`、确认框 / 保存 / 取消 / 拒绝 / 失败文案（纯函数） | 不弹确认框（窗口调 `EditorUtility.DisplayDialog`）、不刷新不编译不执行脚本、不碰 UI、不依赖 Unity API |
| `EditorToolDefinition` | 工具 Schema 基础类型（W5-03）：`ToolParameter`（参数名 / 类型 / 说明 / 是否必填 / 枚举 / 数组约束 + `String` / `EnumString` / `NumberArray` 工厂）与 `EditorToolDefinition`（工具名 / 说明 / 参数列表、重复参数名校验、`FindParameter` / `GetRequiredParameterNames`） | 不定义具体工具、不生成 JSON、不执行、不碰 UI |
| `EditorToolDefinitions` | 4 个编辑器工具定义（W5-03）：`create_object` / `rename_objects` / `set_property` / `add_component` 的中文说明与参数 Schema、`SetPropertyNames` 13 项枚举、`SystemPrompt`、`NamesText` / `Find`、`BuildToolsJson()` / `BuildToolsJson(pretty)` / `BuildToolsJsonFileContent()`、`EscapeJsonString` | 不执行工具、不发请求、不解析回复、不碰 UI；只定义 Schema |
| `ToolCall` | 模型返回的一次工具调用（W5-03）：`Id` / `Name` / `ArgumentsJson`（参数 JSON 字符串，未解析）+ `FormatInline` / `FormatCallsInline` / `FormatNames` / 选择状态 / 日志 / 输出区摘要 / 请求日志 / 无 tool call / 空指令文案（纯函数） | 不解析参数 JSON、不执行工具、不碰 UI |
| `ToolArguments` | W5-04 手写最小 JSON 解析（纯 `System.*`）：`TryParse` 解析顶层对象、`Contains`、`TryGetScalarString`（字符串 / 数字 / 布尔转文本）、`TryGetNumberArray`（固定长度、允许数字字符串）、`FormatNumber`；非法 JSON / 非对象 / 尾随内容返回中文原因 | 不校验业务参数、不执行、不碰 UI |
| `ToolInvocation` | W5-04 参数校验（纯 `System.*`）：`ToolKind` 枚举 + `TryParse(call, out invocation, out error)` 按 `EditorToolDefinitions` 同一套参数名与 13 项枚举校验 4 个工具，统一返回中文原因 | 不改场景、不发请求、不碰 UI；执行委托 `ToolExecutor` |
| `ToolExecutionResult` | W5-04 一次工具调用结果（纯 `System.*`）：`CallId` / `ToolName` / `Success` / `Message` / `Affected`、`Ok` / `Fail`、`ToToolMessageContent()`（回传模型的 tool 消息 JSON）、`FormatLine` ✓/✗、`FormatLog`、`FormatSummary` | 不改场景、不碰 UI |
| `ToolConversation` | W5-04 多轮工具对话 messages（纯 `System.*`）：`system` / `user` / `assistant(tool_calls)` / `tool` 消息拼接与转义、`EffectiveCallId` 兜底 id、`ToMessagesJson(systemPromptOverride)` 替换 system、`MessageCount` | 不发请求、不执行工具、不碰 UI |
| `ToolAgentPrompt` | W5-04 执行阶段文案（纯函数）：`SystemPrompt`（未完成继续调用工具、完成再总结）、`SummaryInstruction`、`MaxToolRounds = 3`、确认框标题 / 按钮 / `FormatConfirmMessage`、请求 / 轮次 / 待确认 / 取消 / 执行 / 上限 / 完成 / 无 tool call / 停止 / 空指令的状态与日志文案（W5-05：模糊指令护栏；`FormatCompletedStatus/Log` 支持 `failedCount` 失败计数） | 不发请求、不执行、不碰 UI |
| `ToolExecutor` | W5-04 本地工具执行器（**唯一改场景入口**）：`Execute(call)` 解析校验后分派 `create_object` / `rename_objects` / `set_property` / `add_component`；每次调用一个 Undo 组（`IncrementCurrentGroup` + `CollapseUndoOperations`）；找不到对象 / 组件 / 预制体 / 标签或参数非法只报错不改场景；不抛异常（W5-05：失败 / 异常时 `Undo.RevertAllDownToGroup` 回滚本次 Undo 组，`tag` 用 `InternalEditorUtility.tags` 预校验） | 不弹确认框（窗口调 `EditorUtility.DisplayDialog`）、不拼对话 messages（委托 `ToolConversation`）、不保存场景、不执行脚本、不碰 UI |
| `AIAssistantWindow` | 交互：输入、System Prompt 开关、附上选中脚本开关与状态提示、W6-01 顶部状态条（`HeaderStatusKind`：就绪 / 请求中…（操作）/ 出错：原因）与当前参数摘要（`OnEnable` / `OnFocus` 刷新）、审查输入区（W4-01：摘要 / 折叠预览 / 未选中提示）、「审查选中脚本」入口（W4-02：发起审查请求 + 解析 + 降级提示）、审查结果区（W4-03：可点击问题卡片 + 定位 / 复制 + 状态提示；W4-05：导出报告 / 复制报告 / 复制问题清单）、「生成脚本」入口与「脚本生成」结果区（W5-01：类名 / 建议保存路径 / 五项检查 / 逐行代码预览 / 复制脚本 / 同名提醒；W5-02：「保存到 Assets/Editor/Generated」确认后落盘 + 刷新编译）、工具调用区（W5-03：「仅测试选择」只展示模型返回的工具名与参数 JSON；W5-04：「执行 AI 操作」→ 每轮确认框 → `ToolExecutor` 执行 → 结果回传 → 多轮直到总结，最多 3 轮；W5-05：累计失败调用数并在完成状态行写明成功 / 失败个数）、主按钮状态机（发送 / 停止 / 正在停止…）、取消、输出区（文本 / 代码块等宽渲染 + 一键复制 + 底部「已到最底部」提示）、窗口整体外层滚动与顶部说明折叠、生命周期（关窗取消、取消选中事件与 update 订阅）、W6-02 窗口底部「请求用量与费用估算」（`RecordRequestUsage` / `DrawUsageFooter`） | 不解析 JSON、不拼请求体、不直接读脚本文件（委托 `ContextPacker` / `ScriptReviewInput`）、不手写围栏解析（委托 `CodeBlockParser`）、不手写审查解析（委托 `ReviewResultParser`）、不直接调 `OpenAsset`（委托 `ReviewIssueLocator`）、不拼报告 Markdown / 不直接 `File.WriteAllText`（委托 `ReviewReportBuilder` / `ReviewReportWriter`）、不手写生成解析（委托 `GeneratedScriptParser`）、生成脚本的落盘只经 `GeneratedScriptWriter`（窗口只做护栏调用 → 确认框 → 刷新）、不改场景（工具执行只经 `ToolExecutor`，窗口只做确认框 → 调用 → 回传消息 → 展示）、不直接 `new LLMClient`（W6-01 起统一 `LLMRequestSettings.CreateClient`）、不直接写请求日志 / 不拼日志 JSON（委托 `RequestUsageWriter` / `RequestUsageLog`） |
| `AIAssistantSettingsWindow` | 交互：展示配置状态与来源、输入 Key、保存/删除/迁移/改路径；W6-01 请求参数区（温度滑块 / 最大 token / 超时 / 应用 / 恢复默认） | 不直接读写文件（全部委托 `LLMConfig`）；请求参数存取委托 `LLMRequestSettings` |
| 测试 | 锁定请求体格式、解析、错误分类、提示文案、Key 优先级与磁盘行为 | 不发真实网络请求 |

---

## 6. 代码调用流程

### 6.1 发送一条消息：主链路

> W3-01 起窗口默认走**流式**（`SendChatStreamAsync`），流程见 [§6.6](#66-流式发送w3-01-起的主链路)；本节描述的 `SendChatAsync`（非流式）仍保留可用、有测试覆盖。W3-03 起两个入口都接受可选 `systemPrompt`（窗口流式传 `SystemPrompt.Default`；非流式入口留作兼容与测试）。W3-04 的上下文打包只影响 user message 的文本内容（窗口把打包后的字符串作为 `prompt` 传入），请求体结构不变，详见 [§6.9](#69-上下文打包w3-04)。W3-05 的输出区代码块渲染只改 `AppendOutput` 之后的分段与绘制，不影响请求链路，详见 [§6.10](#610-输出区代码块渲染与一键复制w3-05)。

```
[菜单 Window/AI 助手] → AIAssistantWindow.Open() → GetWindow<AIAssistantWindow>("AI 助手")
        │
        ▼
[OnGUI] 每帧重绘：DrawHeader → DrawInputArea → DrawActionBar → DrawOutputArea
        │  点击「发送」（输入非空且未在请求中才可点）
        ▼
Send() → 取 _inputText.Trim() → _ = SendAsync(question)        // 不等待，立即返回 OnGUI
        │
        ▼
SendAsync(question)
  1. LLMConfig config = LLMConfig.Load()
        ├─ !config.IsValid → AppendOutput("> 问题\n[配置错误] ...") 并 return（不置 _isSending）
        └─ 有效 → 继续
  2. _isSending = true；_requestCts = new CancellationTokenSource()；Repaint()
  3. new LLMClient(config).SendChatAsync(question, _requestCts.Token)
        ├─ prompt 为空 → 抛 ArgumentException（仅参数校验；窗口已保证非空）
        ├─ !config.IsValid → ConfigError（窗口入口已提前拦截）
        ├─ token 已取消 → Cancelled
        ├─ BuildRequestBody(model, prompt, 1024) → JSON 字符串
        ├─ Debug.Log 打印 POST 地址与请求体（不含 Key）
        └─ 重试循环 for attempt = 1 .. _maxRetries + 1（默认 1..3）
              │
              ├─ 每次先检查 token → 已取消直接返回 Cancelled
              ├─ try await SendOnceAsync(url, json, token)
              │     ├─ BuildRequest：POST + UploadHandlerRaw(UTF-8) + DownloadHandlerBuffer
              │     │                 + Content-Type + Authorization: Bearer <Key>
              │     │                 + redirectLimit = 0（禁止自动重定向）
              │     ├─ request.timeout = 30；request.SendWebRequest()
              │     ├─ while (!operation.isDone)          // 每帧让出主线程，不卡编辑器
              │     │     ├─ token 已取消 → request.Abort() → 返回 Cancelled
              │     │     ├─ Stopwatch 超过 30s → timedOut = true；Abort()；break
              │     │     └─ await Task.Yield()           // 续体回到 Unity 主线程
              │     ├─ 循环后再查取消 / timedOut
              │     └─ HandleResponse(request)
              │           ├─ Result.Success → ParseResponse(body)
              │           │     ├─ 解析 choices[0].message.content 与 usage → Success
              │           │     └─ 空 / 非法 JSON / 缺字段 → ParseError
              │           ├─ Result.ProtocolError → ClassifyHttpStatus + TryExtractErrorMessage
              │           │     → BuildHttpErrorMessage → Failure(kind, ...)
              │           └─ 其他（连接错误等）→ ClassifyNetworkError + BuildNetworkErrorMessage
              │                 → Failure(kind, ...)
              ├─ catch OperationCanceledException → Cancelled
              ├─ catch Exception → 记警告 → Failure(NetworkError, "请求发送失败（未预期异常）...")
              └─ 结束判定：
                    成功 / !IsRetryable(kind) / 已是最后一次 → return WithAttempts(attempt)
                    否则：打印「第 n/3 次请求失败…x 秒后重试」→ Task.Delay(1s, 2s，可被取消)
  4. 回到 UI（await 续体在主线程）：
        ├─ this == null → 窗口已关闭，直接 return
        ├─ 成功 → AppendOutput("> 问题\n回复\n（tokens: ...）")
        ├─ Cancelled → AppendOutput("> 问题\n[已取消] 请求已取消。")
        └─ 其他失败 → AppendOutput("> 问题\n[请求失败] 原因（共尝试 N 次，仅 N>1 时显示）")
  5. finally：销毁并置空 CTS；_isSending = false；Repaint()
```

**主链路涉及的方法一览**：

| 顺序 | 方法 | 所在脚本 | 作用 |
|---|---|---|---|
| 1 | `Open()` | `AIAssistantWindow` | 菜单入口，打开/聚焦窗口 |
| 2 | `Send()` | `AIAssistantWindow` | 校验未在发送且输入非空，启动异步发送 |
| 3 | `SendAsync()` | `AIAssistantWindow` | 读取配置、管理 `_isSending` 与 CTS、调用客户端、回写输出 |
| 4 | `LLMConfig.Load()` | `LLMConfig` | 选文件、选 Key、校验并返回配置 |
| 5 | `SendChatAsync()` | `LLMClient` | 校验、拼请求体、重试循环、返回 `LLMResult` |
| 6 | `SendOnceAsync()` | `LLMClient` | 单次请求：超时、逐帧等待、取消、超时中止、交给 `HandleResponse` |
| 7 | `BuildRequest()` | `LLMClient` | 构造 `UnityWebRequest`（请求头 / 禁止重定向） |
| 8 | `HandleResponse()` | `LLMClient` | 按 `UnityWebRequest.Result` 分流 |
| 9 | `ParseResponse()` | `LLMClient` | 成功响应 → 内容与 token |
| 10 | `AppendOutput()` | `AIAssistantWindow` | 追加输出并滚到底部、重绘 |

### 6.2 配置加载与 Key 优先级

```
LLMConfig.Load()
  │
  ├─ primaryPath = GetConfiguredConfigPath()
  │      = EditorPrefs["UnityAiAssistant.ConfigPath"]（非空）  或  %APPDATA%\UnityAiAssistant\ai-assistant.json
  ├─ legacyPath  = <项目根>/UserSettings/ai-assistant.local.json
  ├─ pathToRead  = primary 存在 ? primary : (legacy 存在 ? legacy : primary)
  │
  └─ LoadFrom(pathToRead, env = DEEPSEEK_API_KEY, session = SessionApiKey, sourcePath = pathToRead)
        1) 初始值 provider=deepseek、baseUrl=https://api.deepseek.com、model=deepseek-chat
        2) 文件不存在：
             没有 env 且没有 session → 直接报「未配置 API Key：缺少本地配置文件 ...」
             有 env 或 session → 用默认 baseUrl/model，继续
           文件存在：
             读 UTF-8 → JsonUtility.FromJson<LocalConfig>
             失败（IO/非 JSON/空内容）→ 写入对应 ValidationError 并返回
             成功 → 用文件里的 provider/baseUrl/model 覆盖默认值（有值才覆盖）
        3) Key 取值优先级（高 → 低）：
             DEEPSEEK_API_KEY（环境变量）
             → 设置页「临时使用」的 SessionApiKey（仅内存）
             → 文件中的 apiKey
             → 都没有：Key 为空，报「未配置 API Key（...）」
        4) ApiKey 非空 → ValidateBaseUrl(baseUrl)
             Uri 能构造（baseUrl 去尾斜杠 + /chat/completions）且 scheme ∈ {http, https}
             否则写入中文 ValidationError；通过则 ValidationError = null（IsValid = true）
        5) 返回 LLMConfig（不可变，仅 private set）
```

**Key 来源对照**：

| 优先级 | 来源 | 存放位置 | 何时失效 | 适合场景 |
|---|---|---|---|---|
| 1 | 环境变量 `DEEPSEEK_API_KEY` | 系统环境变量 | 取消变量后 | CI / 本机临时切换 |
| 2 | 设置页临时 Key | 进程内存（`static _sessionApiKey`） | 脚本重编译 / 关 Unity | 不想落盘的临时验证 |
| 3 | 本地配置文件 | 默认 `%APPDATA%\UnityAiAssistant\ai-assistant.json`（仓库外） | 删除文件 | 日常使用 |
| 回退 | 旧版 `UserSettings/ai-assistant.local.json` | 项目内，但被 `.gitignore` 忽略 | 迁移/删除 | 兼容 W1-05 旧配置 |

**注意**：`LLMConfig.LoadFromFile(path)` 是纯文件读取，**不叠加**环境变量与会话 Key，供测试与「迁移旧版配置」使用；环境/临时 Key 只在 `Load()` 与 `LoadFrom(...)` 中生效。

### 6.3 错误分类与重试决策

| 触发情形 | `ErrorKind` | 可重试？ | 最终展示（摘要） |
|---|---|---|---|
| 未配置 Key / 配置非法 / 读取失败 | `ConfigError` | ❌ | 含「未配置 API Key」或具体校验原因，指引设置页 |
| JSON 解析失败 / 响应为空 / 缺 `choices[0].message` | `ParseError` | ❌ | 解析失败原因 |
| HTTP 401 | `AuthError` | ❌ | 认证失败，去 `Window/AI 助手设置` 检查 Key 来源 |
| HTTP 402 | `InsufficientBalance` | ❌ | 余额不足，去开放平台充值 |
| HTTP 429 | `RateLimited` | ✅ | 被限流，稍后自动重试 |
| HTTP 5xx | `ServerError` | ✅ | 服务端错误，自动重试 |
| 其他 HTTP（400 / 404 / 422 / 3xx 等） | `HttpError` | ❌ | 参数有误 / 重定向提示 / 通用失败；附接口 `error.message` |
| 底层文本含 timeout / timed out / time out | `Timeout` | ✅ | 请求超时（超过 30 秒） |
| 其他网络层错误（DNS / TLS / 连接失败 / 重置等） | `NetworkError` | ✅ | 按关键字翻译成中文并保留原始错误 |
| 用户取消 / 关窗 | `Cancelled` | ❌ | 请求已取消 |
| 发送阶段未预期异常（W2-05 兜底） | `NetworkError` | ✅（按网络错误进入重试） | 请求发送失败（未预期异常）：异常消息 |

**重试节奏**：总尝试次数 = `MaxRetries + 1` = 3。第 1 次失败后延迟 `1000ms × 2^0 = 1s`，第 2 次失败后延迟 `1000ms × 2^1 = 2s`；等待过程可被 `CancellationToken` 取消。`LLMResult.Attempts` 记录实际尝试次数（首次成功 = 1）。

**网络错误文案分支**（`BuildNetworkErrorMessage`，保留 `（原始错误：...）`）：

| 关键字（小写匹配） | 中文提示 |
|---|---|
| 空字符串 | 未返回具体原因，请检查网络连接 |
| timeout / timed out / time out | 请求超时（超过 N 秒） |
| redirect | 接口返回重定向，改 `baseUrl` 为最终地址 |
| cannot resolve host / could not resolve / name or service not known / no such host | 无法解析域名 |
| ssl / certificate / tls | HTTPS 证书校验失败（代理/防火墙） |
| failed to connect / could not connect / cannot connect / connection refused | 无法连接到服务器 |
| reset / closed / broken pipe / aborted | 连接被中断 |
| 其他 | 网络请求失败，请检查网络连接 |

### 6.4 取消流程

```
请求进行中（主按钮显示「停止」）：
  用户点「停止」→ RequestStop()
        ├─ _stopRequested = true；_stopStopwatch = Stopwatch.StartNew()
        ├─ Debug.Log "[AI 助手] 用户点击停止，正在中止请求…"
        ├─ _requestCts.Cancel()        // 置位取消令牌；下一帧 OnGUI 按钮显示「正在停止…」并禁用
        └─ Repaint()
  （或关闭窗口 → OnDisable() → _requestCts?.Cancel()，不打「用户点击停止」日志）
        │
        ▼
  LLMClient 主线程逐帧循环检测 cancellationToken.IsCancellationRequested
        ├─ 流式等待阶段（SendStreamOnceAsync）：request.Abort() → Debug.Log "[LLMClient] 流式请求已取消：…已中止 UnityWebRequest（发起后 X.XX 秒）。" → Cancelled
        ├─ 非流式等待阶段（SendOnceAsync）：Debug.Log "请求已取消。" → request.Abort() → Cancelled
        ├─ 重试等待 Task.Delay 阶段：抛 OperationCanceledException → Catch → Cancelled
        └─ 循环结束后 / 每次重试开始前的预检查：直接 Cancelled
        │
        ▼
  窗口 SendAsync 收到 Cancelled → AppendOutput("[已停止] 请求已中止，已保留已输出内容（N 字符）。")
  finally：记录停止耗时 → _isSending / _stopRequested 复位、CTS 置空并 Dispose
           → 用户点过停止则 Debug.Log "[AI 助手] 请求已停止：点击停止到结束耗时 X ms，已保留 N 字符，按钮已恢复为「发送」。"
           → Repaint() 恢复「发送」；若窗口已销毁（this == null）则不写 UI
```

**设计要点**：

- 取消动作**不在回调线程里执行**；`CancellationToken` 只被读取，`Abort()` 与 UI 更新都在 Unity 主线程（`await Task.Yield()` 之后）。
- 等待最多延迟 1 帧（编辑器下一帧），即可感知取消；`Abort()` 会断开底层连接，服务端随之停止生成，不会继续消耗 token。
- 取消后保留已输入的问题与已有输出，主按钮恢复为「发送」可立即再次发送；点击停止后按钮先切到「正在停止…」并禁用，避免连点。
- 流式（W3-01 / W3-02）：同一套「主线程逐帧检查」；窗口已通过 `onDelta` 显示的内容**不回滚**，只在末尾追加 `[已停止]`；Console 的「点击停止到结束耗时 X ms」是验收「1 秒内结束」的直接依据（流程见 §6.6，交互见 §6.7）。

### 6.5 设置页操作流程（`Window/AI 助手设置`）

```
Open() → GetWindow → ReloadFields()  // 读 LLMConfig.Load() 回填 baseUrl/model，清空 Key 输入框，回填当前路径与请求参数（W6-01）
OnEnable() → ReloadFields()
OnGUI() → DrawCurrentState → DrawEditorFields → DrawRequestSettings（W6-01）→ DrawKeyActions → DrawPathSettings → 可选状态提示
```

| 操作 | 窗口方法 | 调用的 Core API | 效果 |
|---|---|---|---|
| 应用请求参数（W6-01） | `ApplyRequestSettings()` | `ClampTemperature/ClampMaxTokens/ClampTimeoutSeconds` → `LLMRequestSettings.Temperature/MaxTokens/TimeoutSeconds = …` | 钳制后写 `EditorPrefs`；状态提示「已应用请求参数：…。无需重启，下一次请求立即生效。」，越界追加「已自动钳制到允许范围」 |
| 恢复默认请求参数（W6-01） | 按钮内联 | `LLMRequestSettings.ResetToDefaults()` → `ReloadFields()` | 写回默认 1.0 / 1024 / 30，状态提示已恢复 |
| 临时使用（仅本次会话） | `UseTemporarily()` | `SetSessionApiKey(input)` | 写入静态内存；清空输入框；不写磁盘 |
| 清除临时 Key | 按钮内联 | `ClearSessionApiKey()` | 清内存中的会话 Key |
| 保存到本地配置（仓库外） | `SaveToLocalConfig()` | `SaveToLocalConfig(baseUrl, model, key)` → `SaveToFile` | 写 UTF-8 无 BOM JSON 到当前生效路径（自动建目录）；清空临时 Key；环境变量来源且输入为空时提示需重新粘贴 |
| 删除本地配置… | `DeleteLocalConfigs()` | `DeleteLocalConfig(primary)`、`DeleteLocalConfig(legacy)`、`ClearSessionApiKey()` | 先弹确认框列出要删路径；删除生效路径与旧版路径；清临时 Key；环境变量不受影响 |
| 应用路径 | `ApplyConfigPath()` | `SetConfiguredConfigPath(path)` | 绝对路径写入 EditorPrefs；拒绝相对路径；留空等价恢复默认 |
| 恢复默认路径 | 按钮内联 | `SetConfiguredConfigPath("")` | 删除 EditorPrefs 覆盖项 |
| 迁移旧版配置 | `MigrateLegacyConfig()` | `LoadFromFile(legacy)` → `SaveToFile(target)` → `DeleteLocalConfig(legacy)` → `ClearSessionApiKey()` | 校验旧文件合法、目标路径不同 → 确认框 → 写新文件并删旧文件 |

### 6.6 流式发送（W3-01 起的主链路）

```
[Window/AI 助手] 点「发送」→ Send() → _ = SendAsync(question)
        │
        ▼
SendAsync(question)（AIAssistantWindow.cs）
  1. LLMConfig.Load() → 无效则输出 [配置错误] 并 return
  2. systemPrompt = _useSystemPrompt ? SystemPrompt.Default : null    // W3-03：请求前快照
  2.5 W3-04：若 _attachSelectedScript：
        ContextPacker.TryReadSelectedScript(out script, out contextError)   // 发送时重新读盘
          ├─ 成功 → prompt = ContextPacker.BuildUserMessage(script, question)   // 脚本正文在问题前
          └─ 失败 → prompt = question（不阻塞发送，输出区写「[上下文] 未附带脚本：原因」）
  3. _isSending = true；_stopRequested = false；_stopStopwatch = null
     _requestCts = new CancellationTokenSource()
     AppendOutput("> 问题\n")；若附带脚本再 AppendOutput("[上下文] …\n")；Repaint()
  4. await client.SendChatStreamAsync(prompt, delta => AppendOutput(delta), token, systemPrompt)
        │
        ▼
SendChatStreamAsync(prompt, onDelta, ct, systemPrompt)（LLMClient.cs）
  1. prompt 空 → ArgumentException；配置无效 → ConfigError；已取消 → Cancelled
  2. BuildRequestBody(model, prompt, 1024, stream: true, systemPrompt) → JSON
        ├─ systemPrompt 空白 → messages = [user]                     // 与 W3-03 前请求体逐字节一致
        └─ 非空 → messages = [system, user]                          // system 排在最前
        （W3-04：附带脚本时 prompt 是打包后的整段文本，其余流程不变）
  3. 重试循环 attempt = 1..3（1s / 2s 退避）
        ├─ await SendStreamOnceAsync(url, json, wrappedDelta, token)
        │     ├─ handler = new SseDownloadHandler()；BuildRequest(..., handler)
        │     ├─ request.timeout = 0（关闭总时长超时，改用空闲超时）
        │     ├─ SendWebRequest()；Stopwatch 开始
        │     ├─ while (!operation.isDone)                  // 逐帧，主线程
        │     │     ├─ DispatchStreamEvents(handler, onDelta, content, ref deltaCount)
        │     │     │     └─ handler.DrainEvents() → 同帧多个 Delta 合并成一次 onDelta
        │     │     ├─ handler.ReceivedBytes 有增长 → 记录 lastActivitySeconds
        │     │     ├─ ct 已取消 → request.Abort() → Debug.Log(FormatStreamCancelLog) → Cancelled
        │     │     ├─ 距上次收到新字节 ≥ 30s → timedOut → Abort() → break
        │     │     └─ await Task.Yield()
        │     ├─ 循环后再 DispatchStreamEvents 一次（补 [DONE] / usage 所在帧）
        │     └─ HandleStreamResponse(request, handler, content, deltaCount)
        │           ├─ Success 且 HasError → IsApiError ? ServerError : ParseError
        │           ├─ Success 且（IsDone 或 FinishReason 非空）→ 成功
        │           │     有内容但未完成 → ParseError（已保留内容）
        │           │     无内容且未完成 → NetworkError
        │           ├─ ProtocolError → ClassifyHttpStatus + TryExtractErrorMessage → 中文提示
        │           └─ 其他 → ClassifyNetworkError + BuildNetworkErrorMessage
        ├─ catch OperationCanceledException → Cancelled
        ├─ catch Exception → 记警告 → Failure(NetworkError)
        └─ 结束判定：成功 / 不可重试 / 已是最后一次 / anyDeltaDelivered（已向界面输出过内容）
              → return WithAttempts(attempt)；否则退避后重试
        │
        ▼
  5. 回到 SendAsync（续体在主线程）
        ├─ this == null → 窗口已关闭，return
        ├─ 成功 → SystemPrompt.FindMissingSections 校验三节 →
        │          Debug.Log "[AI 助手] System Prompt：已启用/未启用；输出结构检查：完整 / 缺少或顺序不对：…"
        │          （W3-04 附带脚本时再 Debug.Log "[AI 助手] 上下文打包：{路径}；截断情况；整条请求估算；usage.prompt_tokens"）
        │          （W3-05 再 Debug.Log "[AI 助手] 输出区代码块：{CodeBlockParser.DescribeCodeBlocks(result.Content)}。"）
        │          → 追加「（tokens: prompt=..., completion=..., total=...）」+ 空行
        ├─ Cancelled → 追加「[已停止] 请求已中止，已保留已输出内容（N 字符）。」（已输出文本保留）
        └─ 其他失败 → 追加「[请求失败] 原因（共尝试 N 次）」
  6. finally：记录停止耗时；_requestCts 置空并 Dispose；_isSending / _stopRequested 复位
     用户点过停止则 Debug.Log "[AI 助手] 请求已停止：点击停止到结束耗时 X ms，已保留 N 字符，按钮已恢复为「发送」。"；Repaint()
```

**流式相关的方法 / 类型**：

| 顺序 | 方法 / 类型 | 所在脚本 | 作用 |
|---|---|---|---|
| 1 | `SendChatStreamAsync()` | `LLMClient` | 流式主入口：拼 `stream:true` 请求体、重试循环、包装 `onDelta` 记录是否已输出 |
| 2 | `SendStreamOnceAsync()` | `LLMClient` | 单次流式请求：`timeout = 0`、逐帧收事件、空闲超时、取消、Abort、交给 `HandleStreamResponse` |
| 3 | `DispatchStreamEvents()` | `LLMClient` | 取事件队列，同帧增量合并成一次 `onDelta`，同时累加 `content` 与 `deltaCount` |
| 4 | `HandleStreamResponse()` | `LLMClient` | 按结果分流：成功 / 接口 error / 非法 JSON / 截断 / HTTP / 网络 |
| 5 | `SseDownloadHandler` | `SseDownloadHandler` | `ReceiveData` → `SseParser.Feed` → 事件入队；`CompleteContent` → `Complete()`；`DrainEvents()` 取走 |
| 6 | `SseParser.Feed` / `Complete` | `SseParser` | 字节缓冲按 `\n` 切行、UTF-8 整行解码、解析 `data:` 行；处理 `[DONE]`、`usage`、`error` 块 |
| 7 | `AppendOutput(delta)` | `AIAssistantWindow` | 每个增量块直接追加到输出区并重绘 |
| 8 | `RequestStop()` / `GetPrimaryButtonState()` | `AIAssistantWindow` | 点击停止：置位取消令牌 + 计时；主按钮状态机（发送 / 停止 / 正在停止…） |
| 9 | `ContextPacker.TryReadSelectedScript` → `BuildUserMessage` | `ContextPacker`（W3-04） | 发送时读取选中的 `.cs` 脚本，截断并拼成最终 `prompt`（脚本正文在 `【问题】` 前） |
| 10 | `CodeBlockParser.Parse` → `DrawCodeBlock` / `CopyCodeBlock` | `CodeBlockParser` / `AIAssistantWindow`（W3-05） | 每次 `AppendOutput` 后重新把输出区切成文本 / 代码块片段；绘制时等宽折行显示，点击「复制代码」写剪贴板（见 §6.10） |

**流式下的超时 / 重试 / 取消规则**：

- **空闲超时**：只统计「多久没收到新字节」，默认 30 秒；长回答只要持续有数据就不会被切断。
- **重试条件**：成功、不可重试错误、最后一次、**或已向界面输出过任意增量** → 不再重试，避免半截回答重复。
- **取消**：与 §6.4 相同的主线程逐帧检查；取消时 `Abort()` 并返回 `Cancelled`，`LLMClient` 打印取消日志，窗口保留已输出内容再追加 `[已停止]`（交互见 §6.7）。
- **截断判定**：连接正常关闭但没有 `[DONE]` 也没有 `finish_reason` → 有内容按 `ParseError` 提示且保留，无内容按 `NetworkError`。

### 6.7 停止按钮与取消交互（W3-02）

主按钮（操作栏右侧，位于「设置…」与「清空」之间）由 `GetPrimaryButtonState(isSending, stopRequested, hasInput)` 计算，三态切换：

| 状态 | 条件 | 文案 | 可点 | 点击动作 |
|---|---|---|---|---|
| 空闲 | `!_isSending` | 发送 | 输入非空时可点 | `Send()` → `SendAsync(question)` |
| 请求中 | `_isSending && !_stopRequested` | 停止 | 始终可点（输入为空也能停） | `RequestStop()` |
| 正在停止 | `_isSending && _stopRequested` | 正在停止… | 禁用（防连点） | — |

```
点击「停止」→ RequestStop()
  1. _stopRequested = true；_stopStopwatch = Stopwatch.StartNew()
  2. Debug.Log "[AI 助手] 用户点击停止，正在中止请求…"
  3. _requestCts.Cancel() → Repaint()           // 界面立刻显示「正在停止…」并禁用
  4. 下一帧：LLMClient 逐帧循环发现取消 → request.Abort()
       → Debug.Log "[LLMClient] 流式请求已取消：已收到 N 个增量块、M 字符，已中止 UnityWebRequest（发起后 X.XX 秒）。"
  5. SendAsync 收到 Cancelled → 追加 "[已停止] 请求已中止，已保留已输出内容（N 字符）。"
       （尚未收到任何内容时文案为「请求已中止（尚未收到回复内容）。」）
  6. finally：计算耗时 → 复位状态 → Debug.Log "[AI 助手] 请求已停止：点击停止到结束耗时 X ms，已保留 N 字符，按钮已恢复为「发送」。"
       → Repaint()：主按钮恢复「发送」，输入框内容保留，可直接再次发送
```

**验收口径（2026-12-25 Unity 窗口实测通过）**：

- 点击「停止」后请求在下一帧结束（Console 的「点击停止到结束耗时 X ms」应远小于 1000 ms），且 `[LLMClient]` 日志确认 `UnityWebRequest` 已中止。
- 已输出内容保留，末尾追加 `[已停止]` 说明；按钮恢复为「发送」，可立即再次发送。
- 关闭窗口（`OnDisable`）仍会自动取消请求，但不打印「用户点击停止」相关日志。
- 纯逻辑（按钮三态、停止文案）由 `AIAssistantWindowTests` 7 个测试覆盖；真实网络中断需在 Unity 窗口中手工验收。

### 6.8 System Prompt 与输出结构约定（W3-03）

```
窗口开关 _useSystemPrompt（默认 true；EditorPrefs "UnityAiAssistant.UseSystemPrompt"；请求中禁用）
        │
        ▼
SendAsync(question)
  1. LLMConfig.Load() → 无效直接输出 [配置错误] 并 return
  2. systemPrompt = _useSystemPrompt ? SystemPrompt.Default : null     // 请求前快照
  3. LLMClient.SendChatStreamAsync(question, onDelta, token, systemPrompt)
        └─ BuildRequestBody(model, prompt, 1024, stream: true, systemPrompt)
              ├─ 空白 → messages = [user]
              └─ 非空 → messages = [system(SystemPrompt.Default 643 字符), user]
  4. 请求日志：[LLMClient] POST {url}（流式，已使用 System Prompt 643 字符 / 未使用 System Prompt）
  5. 成功后：SystemPrompt.FindMissingSections(result.Content)
        ├─ 空   → "[AI 助手] System Prompt：已启用；输出结构检查：完整（结论 → 代码 → 注意事项）。"
        └─ 非空 → "[AI 助手] System Prompt：已启用；输出结构检查：缺少或顺序不对：代码、注意事项。"
        → 输出区保持模型原文，不额外插入结构说明；随后追加 tokens 行
```

**固定输出结构（`SystemPrompt.Default` 约定）**：

| 顺序 | 标题常量 | 要求 |
|---|---|---|
| 1 | `SystemPrompt.ConclusionHeading` = `## 结论` | 1-3 句话直接给出结论或方案 |
| 2 | `SystemPrompt.CodeHeading` = `## 代码` | 完整代码放在一个 csharp 代码块（`SystemPrompt.CodeFence`）内；无代码写「无代码：<一句话原因>」 |
| 3 | `SystemPrompt.NotesHeading` = `## 注意事项` | 2-4 条，每条一行：依赖 / 风险 / 版本差异 / 边界 |

**设计要点**：

- System Prompt 是长期人设与硬约束，user message 是本次任务；两者分开后，换问题不用改人设，改人设不用动问题（对应第 1 周四要素模板 T1）。
- 不勾选开关时请求体与 W3-03 之前**逐字节一致**（只有 user 消息），对比实验没有隐藏变量；窗口最多只多发 1 条 system 消息。
- 标题用常量集中定义，`FindMissingSections` 同时服务 Console 日志与测试；W3-05 做代码块高亮 / 一键复制时按同一组常量切分，不重复写字符串。
- 实测对比见 `docs/practice/W3-03-system-prompt-compare.md`：未勾选 → `缺少或顺序不对：结论、代码、注意事项`；勾选 → `完整（结论 → 代码 → 注意事项）`。

### 6.9 上下文打包（W3-04）

```
选中变化 / 窗口打开：
  Selection.selectionChanged → OnSelectionChanged() → RefreshSelectedScript()
  ContextPacker.TryReadSelectedScript(out script, out error)   // 仅用于窗口展示
        ├─ Selection.activeObject == null        → error「当前没有选中任何资源…」
        ├─ AssetDatabase.GetAssetPath == ""      → error「选中的是「X」（GameObject），不在 Project 资源目录里…」
        ├─ IsValidFolder(assetPath)              → error「选中的是文件夹「Assets/…」…」
        ├─ !IsCSharpScriptPath(assetPath)        → error「选中的不是 .cs 脚本：「…」」
        ├─ File.ReadAllText(fullPath, UTF8) 失败 → error「读取脚本失败…」
        └─ 成功 → ContextPacker.Pack(assetPath, source, 8000)
              ├─ 原文 ≤ 8000：原样保留，Truncated = false
              └─ 原文 > 8000：截到 8000 以内；在 [0, cut-1] 找最后一个 '\n'，
                    位置 ≥ 4000 则截到换行之后（保留整行、不切半行），否则截到 8000
  → 窗口在输入区下方显示：路径 / FormatUsage / 截断警告（黄色）/ 整条请求 token 估算

点击「发送」→ SendAsync(question)
  1. prompt = question；若 _attachSelectedScript：重新 TryReadSelectedScript（读磁盘最新内容）
        └─ 成功 → prompt = ContextPacker.BuildUserMessage(script, question)
  2. 输出区：`> 问题` 后追加 `[上下文] 已附带脚本：{路径}；{FormatUsage}` 或 `[上下文] 未附带脚本：{原因}`
  3. LLMClient.SendChatStreamAsync(prompt, onDelta, token, systemPrompt)（请求链路不变）
  4. 成功后：Debug.Log(FormatContextLog(...))
        └─ "[AI 助手] 上下文打包：{路径}；未截断（原文 N 字符全部发送）/ 已截断，原文 N 字符，仅发送前 M 字符（K 字符未发送）；
            脚本约 T tokens；System Prompt 643 字符；整条请求估算约 E tokens（含问题 Q 字符），服务端 usage.prompt_tokens=P。"
```

**拼接后的 user message 结构（`BuildUserMessage`）**：

````text
以下是选中的 Unity 脚本，请结合它的真实实现回答问题；引用时使用脚本中真实存在的类名、方法名与字段名。
【选中脚本】Assets/Editor/UI/AIAssistantWindow.cs（7,955 / 8,000 字符，约 3,978 tokens；原文 21,297 字符，已截断 13,342 字符（只发送开头部分，后续内容未提供））
```csharp
（脚本正文：原文前 7,955 字符）
// ...（已截断：仅发送前 7,955 字符，剩余 13,342 字符未发送）
```

【问题】
（用户输入的问题）
````

**设计要点**：

- **预算与截断**：单文件上限 `ContextPacker.MaxScriptChars = 8000`（建议 ≤ 8k）；截断只在内存中取前缀，不改源文件；截断信息同时出现在窗口警告、输出区 `[上下文]` 行、发给模型的 Prompt（头部 + 代码块末尾注释）与 Console 日志里，避免模型误以为看到了完整文件。
- **换行回退**：在预算内回退到最近换行，不切断一行代码；回退不越过预算的一半（`maxChars / 2`），防止文件只有开头有换行时内容被截得过短。
- **发送时重新读盘**：窗口展示用的 `_selectedScript` 是随选中事件刷新的缓存；`SendAsync` 在发送前再读一次，保证发送的是磁盘最新内容（不复用可能过期的缓存）。
- **失败不阻塞**：选不中 / 不是 `.cs` / 读取失败只提示原因，仍可发送（本次不带脚本）；不会弹阻塞对话框。
- **token 粗估**：`EstimateTokens(chars) = ceil(chars / 2)`（`CharsPerToken = 2`）；只用于窗口预算提示与 Console 对照，不参与截断；实际以服务端 `usage.prompt_tokens` 为准。
- **不改 `LLMClient`**：打包结果就是一段普通 `prompt` 字符串，流式、超时、重试、取消、System Prompt 全部复用现有链路。

**实测（2026-12-25，详见 `docs/practice/W3-04-context-pack-notes.md`）**：

| 场景 | 日志关键数据 |
|---|---|
| 选中 `AIAssistantWindow.cs`（System Prompt 未启用） | 原文 21,297 字符 → 发送 7,955 字符（换行处截断，13,342 字符未发送）；脚本估算 3,978 tokens、整条请求估算 4,007 tokens；服务端 `usage.prompt_tokens=2409`（粗估约为实际的 1.66 倍，偏保守） |
| 未附带脚本（开关关闭） | `未附带脚本（未启用）`；服务端 `usage.prompt_tokens=25` |

**边界**：截断只保留文件开头，超长文件后半部分方法模型看不到（回答「未见某方法」属预期）；仅支持单个选中的 `.cs` 文件，多选 / 场景对象 / 其他资源类型不自动解析；不做相关性筛选（选中什么发什么）。纯逻辑（截断、拼接、估算、日志文案）由 `ContextPackerTests` 24 个 + `AIAssistantWindowTests` 3 个测试覆盖，真实选中与读盘需在 Unity 窗口中手工验收。

### 6.10 输出区代码块渲染与一键复制（W3-05）

```
AppendOutput(text)：_outputText += text → _outputSegments = CodeBlockParser.Parse(_outputText) → 滚到底部 + Repaint()
OnEnable：同样 Parse 一次（重开窗口恢复分段）；订阅 EditorApplication.update 供复制提示回退
Clear()：清空 _outputText / _outputSegments / _copiedCodeIndex / _copiedFlashUntil

DrawOutputArea()（每帧 OnGUI）
  ├─ _outputSegments 为空 → 「（尚无输出）」
  └─ 按片段顺序遍历：
       ├─ 普通文本段 → text = Content.Trim('\n')；非空则 LabelField(text, wordWrappedLabel)
       └─ 代码块段（codeIndex 从 1 递增）→ DrawCodeBlock(codeIndex, segment)
             │
             ├─ helpBox VerticalScope
             ├─ 标题行 HorizontalScope：
             │     ├─ LabelField(CodeBlockParser.FormatCodeBlockTitle(index, block), miniBoldLabel)
             │     │    例：`C# 代码块 #1 · 7 行 · 128 字符`；未闭合 → `… · 未闭合`
             │     ├─ copied = _copiedCodeIndex == index && timeSinceStartup < _copiedFlashUntil
             │     └─ 按钮「复制代码」/「已复制 ✓」（宽 88；无正文时 DisabledScope 禁用）
             │           └─ 点击 → CopyCodeBlock(index, block)
             ├─ 无正文 → LabelField(IsClosed ? "（空代码块）" : "（代码尚未输出）", miniLabel)
             └─ 有正文：
                   displayCode = Content.Replace("\t", "    ")       // 仅显示对齐
                   availableWidth = Max(120, EditorGUIUtility.currentViewWidth - 96)
                   codeHeight = GetCodeStyle().CalcHeight(displayCode, availableWidth) + 10
                   LabelField(displayCode, codeStyle, GUILayout.Height(codeHeight))

CopyCodeBlock(index, block)
  ├─ Content 为空 → return
  ├─ EditorGUIUtility.systemCopyBuffer = block.Content        // 写原始代码正文（不含 ``` 围栏与语言标记）
  ├─ _copiedCodeIndex = index；_copiedFlashUntil = timeSinceStartup + 1.5
  ├─ Debug.Log(FormatCopyLog(index, block))
  └─ Repaint()

OnEditorUpdate()（EditorApplication.update）
  └─ _copiedCodeIndex >= 0 且 timeSinceStartup >= _copiedFlashUntil
        → 清除 _copiedCodeIndex / _copiedFlashUntil 并 Repaint()（按钮文案恢复「复制代码」）
```

**解析规则（`CodeBlockParser.Parse`）**：

| 规则 | 行为 |
|---|---|
| 起始围栏 | 行 `Trim()` 后以 ` ``` ` 开头（允许缩进）；其后剩余内容去空白作为 `Language`（如 `csharp`、`cs`、空） |
| 结束围栏 | 代码块内整行 `Trim()` 后**恰好等于** ` ``` ` 才闭合；` ```说明 ` 这类带尾随文字的行按代码内容处理，不误切 |
| 未闭合块 | 起始围栏后直到文本结束都没有结束围栏 → 代码段 `IsClosed = false`（流式输出中、停止 / 截断时保留已收到部分；`FormatCodeBlockTitle` 标 ` · 未闭合`） |
| 行内反引号 | 行内出现的 ` ``` `（如说明文字「放在 ` ```csharp ` 代码块中」）不触发围栏，普通文本原样保留 |
| 换行与 CRLF | 每行去掉末尾 `\r`；代码正文用 `\n` 连接、无末尾换行；纯文本段保留原始换行；无 `\n` 的最后一行也参与解析 |
| 空块 | 只有起始围栏（刚输出围栏或未闭合空块）→ `Content = ""`、`LineCount = 0`；空闭合块 `IsClosed = true` |
| 语言显示名 | `GetLanguageDisplayName`：`cs` / `c#` / `csharp` → `C#`，`json` → `JSON`，`js` → `JavaScript`，`ts` → `TypeScript`，`sh` / `bash` / `shell` → `Shell`，`hlsl` / `shader` / `cg` → `Shader`，空 → `代码`，其余原样 |
| 统计文案 | `DescribeCodeBlocks(reply)`：`未发现代码块` / `共 N 个代码块（均已闭合）` 或 `共 N 个代码块（其中 M 个未闭合）`，后接 `，共 X 字符` |

**渲染与交互要点**：

- **等宽字体**：`GetCodeStyle()` 首次绘制时创建并缓存样式：`Font.CreateDynamicFontFromOSFont(new[]{ "Consolas", "Cascadia Mono", "Menlo", "Monaco", "DejaVu Sans Mono", "Courier New" }, 12)`（进程级静态缓存 `_monospaceFont`）；字号 12、`wordWrap = true`、`richText = false`（防止代码里的 `<...>` 被当富文本）、`clipping = TextClipping.Clip`、按 `EditorGUIUtility.isProSkin` 设浅 / 深文字色；取字体失败只记 Warning 并回退 `EditorStyles.label.font`，不影响复制。
- **长行自动折行**：按可用宽度 `currentViewWidth - 96` 用 `CalcHeight` 预先算高（额外 + 10 余量），不在外层 Output ScrollView 里再嵌套 ScrollView（见下方踩坑）。
- **空代码块**：显示 `（空代码块）` 或 `（代码尚未输出）` 并禁用复制按钮。
- **复制反馈**：点击后按钮 1.5 秒内显示 `已复制 ✓`，由 `EditorApplication.update` 回调到期清理（只在有提示时工作，不空转重绘）；`OnDisable` 取消 `update` 订阅。
- **清空与重开**：`Clear()` 清空分段与复制状态；`OnEnable` 重新解析已有输出，窗口关闭再打开后代码块仍按分段渲染。
- **验收日志**：回复成功时 Console 输出 `[AI 助手] 输出区代码块：共 1 个代码块（均已闭合），共 N 字符。`；复制时输出 `[AI 助手] 已复制代码块 #1（C#，N 字符）到剪贴板。`（无语言显示 `代码`）。

**踩坑（验证期修复）**：初版在 `DrawCodeBlock` 内嵌套 `EditorGUILayout.BeginScrollView` 做横向滚动，把 `GUIStyle.none` 传给横向滚动条槽位、把 `GUI.skin.horizontalScrollbar` 传给纵向槽位；长行触发滚动条时 DarkSkin 查找派生样式 `horizontalscrollbardownbutton` 失败，Layout / Repaint 每帧刷 `Unable to find style 'horizontalscrollbardownbutton' in skin 'DarkSkin' repaint`。修复为删除嵌套 ScrollView（及 `_codeScrollPositions` / `CodeBlockParser.FindLongestLine`），改用等宽自动折行；**外层已有纵向 ScrollView 时，不要在内部再嵌套自定义样式的 ScrollView**。

**边界**：不做语法高亮；只识别三反引号围栏（`~~~`、嵌套围栏不支持）；长行折行显示不保留行内列对齐（复制仍为原文）；测试（`CodeBlockParserTests` 18 个 + `AIAssistantWindowTests` 复制日志 2 个）只覆盖纯逻辑，字体渲染 / 复制按钮 / 剪贴板需在 Unity 窗口手工验收（记录见 `docs/practice/W3-05-code-block-notes.md`）。

---

### 6.11 审查输入准备（W4-01）

W4-01 时窗口操作栏「审查选中脚本」按钮或菜单 `Tools/AI 助手/审查选中脚本` 只读盘与展示、**不发请求**；W4-02 起按钮 / 菜单改为发起审查请求（见 [§6.12](#612-审查请求与结果解析w4-02)），原 `PrepareReviewInput()` 由 `ReviewSelectedScript()` 取代，`RefreshReviewInput()` 仍随 `OnEnable` / `Selection.selectionChanged` / 审查前刷新。以下流程保留 W4-01 的输入准备链路供对照：

```
[窗口: Window/AI 助手 → Open() → OpenWindow()] 或 [菜单: Tools/AI 助手/审查选中脚本 → ReviewSelectedScriptFromMenu() → OpenWindow().PrepareReviewInput()]

OnEnable / Selection.selectionChanged / PrepareReviewInput()
  └─ RefreshSelectedScript()
        ├─ ContextPacker.TryReadSelectedScript(out script, out error)    // W3-04 上下文打包缓存（截断后）
        │      └─ ContextPacker.TryReadSelectedScriptText(...)             // 共用：校验选中项 → 读盘全文
        └─ RefreshReviewInput()                                            // W4-01 审查输入缓存（全文、不截断）
              └─ ScriptReviewInput.TryReadSelectedScript(out review, out error)
                    ├─ ContextPacker.TryReadSelectedScriptText(...)         // 同一套校验与中文错误文案
                    └─ ScriptReviewInput.Prepare(assetPath, source)
                          ├─ NormalizeNewLines(source)                      // \r\n / \r → \n
                          ├─ CountLines(content)                            // 空 0 行；末尾换行不加行
                          ├─ BuildNumberedContent(content)                  // 每行 "N | 原文"（右对齐；空行 "N |"）
                          └─ new ReviewInput(path, fileName, content, numbered, lineCount)

OnGUI()
  ├─ DrawReviewInputArea()
  │     ├─ 有 _reviewInput → HelpBox(FormatSummary)（ExceedsBudget 用 Warning）+ Foldout「预览带行号文本（前 10 行）」
  │     │       展开时显示 BuildPreview(_reviewInput)
  │     └─ 无 → HelpBox("审查输入：" + _reviewError, Warning)
  └─ DrawActionBar() →「审查选中脚本」按钮 → PrepareReviewInput()
        ├─ 成功：Debug.Log(ScriptReviewInput.FormatLog(_reviewInput))
        └─ 失败：Debug.LogWarning("[AI 助手] 无法准备审查输入：" + _reviewError)
```

**行号与行数口径**（`ScriptReviewInput`，全部经 `NormalizeNewLines` + `SplitNormalizedLines`）：

| 规则 | 行为 |
|---|---|
| 换行 | `\r\n` 与单独 `\r` 统一为 `\n`；原文 `Content` 也保存归一化后的版本 |
| 行数 | 空文本 0 行；末尾换行不额外算一行（`"a\nb\n"` → 2 行）；中间空行照常算（`"a\n\nb"` → 3 行）；`"\n"` → 1 行 |
| 行号前缀 | 第 i 行（1 起）写成 `N \| 原文`；行号按总行数位数右对齐（1~9 行宽 1，10~99 行宽 2）；空行只写 `N \|`（无尾随空格）；保留 Tab 与缩进，不改写代码 |
| 统计 | `CharCount` = 归一化后原文字符数；`NumberedCharCount` = 带行号文本长度；`EstimatedTokens = ContextPacker.EstimateTokens(NumberedCharCount)`（2 字符 ≈ 1 token） |
| 预算提示 | `ExceedsBudget = NumberedCharCount > ContextPacker.MaxScriptChars (8,000)`；**不截断**，只在窗口（Warning）与日志追加提示；截断 / 分段策略在 W4-02 定 |
| 错误原因 | 未选中 / 场景对象 / 文件夹 / 非 `.cs` / 读取失败 → 复用 `ContextPacker.TryReadSelectedScriptText` 的中文文案，不抛异常、不弹模态框 |

**验收日志**（点击按钮 / 菜单后 Console）：

- `[AI 助手] 审查输入：Assets/Scripts/Test/BadExample.cs；文件名 BadExample.cs；总行数 33 行；字符数 1,072 字符；带行号后 1,231 字符（约 616 tokens）。`
- 超过预算时追加：`已超过上下文打包预算（8,000 字符），未截断。`
- 失败：`[AI 助手] 无法准备审查输入：{中文原因}`（Warning）

**边界**：不做截断、不分段、不含「去掉雷 N 注释」等清洗（W4-04 评测时再处理——`BadExample.cs` 注释会泄露答案）；不缓存跨窗口（每次 `OnEnable` / 选中变化 / 点击都重新读盘）；纯逻辑由 `ScriptReviewInputTests` 30 个覆盖，`Selection` 读盘与界面展示需在 Unity 窗口手工验收（记录见 `docs/practice/W4-01-review-input-notes.md`）。

---

### 6.12 审查请求与结果解析（W4-02）

点「审查选中脚本」或菜单 `Tools/AI 助手/审查选中脚本` 发起审查请求；请求固定使用 `ReviewPrompt.System`（不受窗口「使用 System Prompt」开关影响），结束解析为结构化结果或降级纯文本。

```
DrawActionBar()「审查选中脚本」按钮 / 菜单 ReviewSelectedScriptFromMenu()
  └─ ReviewSelectedScript()                         // _isSending 时忽略重复点击
        └─ ReviewSelectedScriptAsync()
              ├─ _reviewInput == null → Debug.LogWarning("[AI 助手] 无法审查选中脚本：" + _reviewError)，结束（不发请求）
              ├─ LLMConfig.Load() 无效 → 输出区写 [配置错误]，结束
              ├─ ReviewPrompt.BuildUserMessage(input)        // 行号说明 + 文件路径 + 带行号全文（不截断）
              ├─ 置 _isSending / 新 CTS；清空 _lastReviewResult；_lastReviewedInput = input
              ├─ Debug.Log(ScriptReviewInput.FormatLog(input))          // 与 W4-01 同口径的审查输入日志
              ├─ Debug.Log(FormatReviewRequestLog(input, userMessage))  // Prompt / user message 字符数与估算 tokens
              ├─ 输出区："> [审查] 路径（N 行）" + "[审查] 使用审查 System Prompt（1,145 字符），要求返回 JSON 数组：line / severity / issue / suggestion。"
              └─ await LLMClient.SendChatStreamAsync(userMessage, delta, token, ReviewPrompt.System)
                    │  delta → AppendOutput(delta)（原始回复流式显示；窗口关闭则忽略）
                    ├─ 成功：ReviewResultParser.Parse(result.Content, input.LineCount)
                    │     ├─ _lastReviewResult = review；_sortedReviewIssues = review.GetSortedIssues()（缓存给 W4-03 列表）
                    │     ├─ Debug.Log(FormatReviewResultLog(review))
                    │     ├─ AppendOutput(FormatReviewOutputNotice(review))   // [审查结果] 成功统计 / [降级显示] 原因
                    │     └─ AppendOutput("（tokens: prompt=…, completion=…, total=…）")
                    ├─ Cancelled → "[已停止] " + FormatStoppedMessage(receivedChars)
                    └─ 其他失败 → "[请求失败] " + ErrorMessage（重试过才标尝试次数）
              finally：恢复 _isSending / 释放 CTS；用户点过停止则 Debug.Log("[AI 助手] 审查请求已停止：点击停止到结束耗时 X ms，已保留 N 字符，按钮已恢复为「发送」。")；Repaint
```

**解析规则**（`ReviewResultParser.Parse(reply, maxLine)`）：

| 输入形态 | 结果 |
|---|---|
| 字段齐全的 JSON 数组 | 成功：每条 → `ReviewIssue(line, Normalize(severity), issue.Trim(), suggestion.Trim())`；保持模型输出顺序 |
| 包在 ` ```json ` 围栏 / 前后有说明文字 | 先剥第一个围栏（围栏内有 `[` 时），再按括号配对（跳过字符串与转义）取第一个完整数组 → 成功 |
| 数组里混入非对象 / 缺字段 / `line` 非正或非整数 / 字段空白 | 该条丢弃并计入 `InvalidItemCount`，其余照常 |
| 数组非空但**全部**不合格 | 降级：`JSON 数组中没有字段齐全的问题条目（需要 line / severity / issue / suggestion）` |
| `[]` | 成功、0 条（`IsSuccess = true`） |
| 空 / 全空白回复 | 降级：`回复为空` |
| 找不到 `[` | 降级：`未找到 JSON 数组（应以 [ 开头）` |
| 数组未闭合（回复被截断） | 降级：`JSON 数组未闭合（可能回复被截断）` |
| 语法错误 / 数组后有多余内容 | 降级：`JSON 解析失败：…` |
| 合法数组 + 部分越界 | 成功；`line > maxLine` 的条目**保留**并计入 `LineOutOfRangeCount`（`maxLine = 0` 不校验） |

**字段容错**（`JsonCursor.TryReadIssue`）：`line` 接受整数、值为整数的浮点（`19.0` / `1.9e1`）与数字字符串（`"19"`），`19.5` / `"abc"` / `0` / 负数视为非法；`severity` 经 `ReviewSeverity.Normalize` 归一（`高/中/低`、`high/critical/severe/blocker`、`medium/moderate/warning/warn`、`low/minor/info/suggestion/建议` 等，未知保留原文并计入 `UnknownSeverityCount`）；未知字段与嵌套值用 `SkipValue` 跳过；对象 / 数组末尾多余逗号被容忍；字符串支持全部标准转义与 `\uXXXX`。

**验收日志**（审查流程，Console）：

- 请求前：`[AI 助手] 审查输入：Assets/Scripts/Test/BadExample.cs；文件名 BadExample.cs；总行数 33 行；字符数 1,072 字符；带行号后 1,231 字符（约 616 tokens）。`
- 请求前：`[AI 助手] 审查请求：Assets/Scripts/Test/BadExample.cs；带行号脚本 1,231 字符；审查 System Prompt 1,145 字符；user message 1,328 字符；整条请求估算约 1,237 tokens。`
- 成功：`[AI 助手] 审查结果：解析成功，共 N 条问题（高 X / 中 Y / 低 Z）；原始回复 K 字符。`（有跳过 / 越界 / 未识别严重度时追加对应分句）
- 降级：`[AI 助手] 审查结果：结构化解析失败（原因），已降级为纯文本显示；原始回复 K 字符。`
- 未选中：`[AI 助手] 无法审查选中脚本：{中文原因}`（Warning，不发请求）
- 停止：`[AI 助手] 审查请求已停止：点击停止到结束耗时 X ms，已保留 N 字符，按钮已恢复为「发送」。`

**边界**：不校验问题是否属于六类审查项（类别只写在 Prompt 里）；解析器只覆盖 JSON 子集（不支持注释、单引号字符串、`NaN` 等非标准扩展）；`max_tokens` 仍为 1024，长 JSON 被截断会走降级（保留原文 + 提示），Prompt 用「最多 8 条 + 每条 ≤ 80 字」降低概率；审查不使用 `CodeBlockParser` 的 `## 结论` 三节结构检查；纯逻辑由 `ReviewPromptTests` 8 + `ReviewResultParserTests` 48 + `AIAssistantWindowTests` 9 覆盖，真实请求需在 Unity 窗口手工验收（记录见 `docs/practice/W4-02-review-prompt-notes.md`）。结果展示与定位见 [§6.13](#613-审查结果列表与点击定位w4-03)。

---

### 6.13 审查结果列表与点击定位（W4-03）

审查成功解析后，`_sortedReviewIssues` 保存按严重度排序的问题列表；`OnGUI` 在操作栏与输出区之间绘制「审查结果（W4-03）」区，点击卡片 / 「定位」打开脚本跳行，「复制」写入剪贴板。

```
[筛选/排序] ReviewSelectedScriptAsync 成功分支
  └─ _lastReviewResult = review
  └─ _sortedReviewIssues = review.IsSuccess ? review.GetSortedIssues() : new List<ReviewIssue>()
        （高 → 中 → 低、同行号升序；只在结果到达时排序一次，OnGUI 不重复排序/分配）

OnGUI → DrawReviewResultArea()
  ├─ _lastReviewResult == null → _isReviewing ? "（正在审查…）" : "（尚无审查结果…）"
  ├─ IsFallback → 黄色 HelpBox「结构化解析失败（原因），已按纯文本显示在下方输出区…」
  ├─ _sortedReviewIssues.Count == 0 → 蓝色 HelpBox「审查完成：{文件名} 未发现问题（模型返回空数组 []）。」
  └─ 有 N 条：标题（文件名 / 条数 / 排序口径 / 操作提示）
        └─ VerticalScope(helpBox) → BeginScrollView(_reviewIssueScroll, Height(Clamp(N*84+8, 100, 260)))
              └─ 每条 DrawReviewIssueItem(index, issue)
                    ├─ 左侧 GUILayout.Button(cardText, _issueCardStyle, Height(CalcHeight + 12))
                    │     cardText = ReviewIssueLocator.FormatIssueCardText(issue, LineCount)
                    │                = "【高】第 9 行\n问题：…\n建议：…"（越界追 "（超出脚本范围，共 L 行）"）
                    │     └─ 点击 → LocateIssue(issue)
                    └─ 右侧 68px：「定位」→ LocateIssue(issue)；「复制」→ CopyIssue(index, issue)

LocateIssue(issue)      // 用 _lastReviewedInput 快照（路径 / 总行数），不随当前选中变化
  └─ ReviewIssueLocator.TryOpenAtLine(assetPath, issue.Line, _lastReviewedInput.LineCount, out target, out error)
        ├─ ResolveTarget(issue.Line, LineCount) → LineTarget（越界钳制：> 总行数 → 最后一行；< 1 → 第 1 行；0 行 → CanLocate=false）
        ├─ AssetDatabase.LoadAssetAtPath<MonoScript>(assetPath) → null → error = 找不到脚本资源
        ├─ AssetDatabase.OpenAsset(script, target.TargetLine) → false → error = 编辑器未能打开脚本
        └─ 成功 true
  ├─ opened == true  → _lastLocateStatus = FormatLocateStatus(path, target)（含钳制说明）
  │                    Debug.Log(FormatLocateLog(path, target))
  └─ opened == false → systemCopyBuffer = FormatLocation(path, target 可定位 ? TargetLine : issue.Line)  // 兜底
                       _lastLocateStatus = "定位失败：{error}；已把位置 {path:line} 复制到剪贴板。"
                       Debug.LogWarning(FormatLocateFailedLog(path, line, error))
  └─ Repaint()

CopyIssue(index, issue)
  └─ systemCopyBuffer = ReviewIssueLocator.FormatIssueClipboardText(path, issue)
        = "Assets/…/BadExample.cs:9 【高】\n问题：…\n建议：…"
  └─ _copiedIssueIndex = index；_copiedIssueFlashUntil = now + 1.5s；Debug.Log(FormatCopyIssueLog(path, issue))
  └─ OnEditorUpdate：过期后清 _copiedIssueIndex 并 Repaint（同时处理代码块复制提示）

[新审查 / 清空] ResetReviewResultState()：清 _lastReviewResult / _lastReviewedInput / _sortedReviewIssues / 滚动 / 定位提示 / 复制提示
```

**状态与容错**：

| 场景 | 表现 |
|---|---|
| 解析成功且 N > 0 | 卡片按 `GetSortedIssues()` 顺序展示；列表高度随条数自适应并封顶 260px，超出在列表内滚动 |
| 解析成功 0 条 | 蓝色 HelpBox「审查完成：{文件名} 未发现问题（模型返回空数组 []）。」 |
| 解析降级（`IsFallback`） | 黄色 HelpBox 提示原因并指向下方输出区原文；不生成卡片 |
| 尚无结果 / 审查中 | 灰色小字提示；请求进行中显示「正在审查，完成后在此显示问题列表…」 |
| 行号越界 | `FormatIssueCardText` 追加 `（超出脚本范围，共 L 行）`；定位时钳制到最后一行并在状态 / 日志注明原行号 |
| 脚本为空（0 行） | `TryOpenAtLine` 返回 false（`脚本总行数为 0，无法定位`），不调用 `OpenAsset` |
| 脚本被删 / 改名 / 编辑器打不开 | 状态提示失败原因，`路径:行号` 写入剪贴板兜底，Console 打 Warning |
| 问题复制 | 剪贴板为三行文本；按钮 1.5 秒显示「已复制 ✓」；Console 打 `已复制问题到剪贴板` |

**验收日志**（W4-03，Console）：

- 定位成功：`[AI 助手] 已定位问题：Assets/Scripts/Test/BadExample.cs:9（第 9 行），已调用 AssetDatabase.OpenAsset 在外部脚本编辑器打开。`
- 越界钳制：`[AI 助手] 已定位问题：请求第 44 行超出脚本总行数 33，已改为第 33 行（Assets/Scripts/Test/BadExample.cs:33），已调用 AssetDatabase.OpenAsset 在外部脚本编辑器打开。`
- 定位失败：`[AI 助手] 定位问题失败：{原因}（Assets/…/BadExample.cs:12）；已把位置复制到剪贴板，可手动跳转。`
- 复制：`[AI 助手] 已复制问题到剪贴板：Assets/…/BadExample.cs:9 【高】（N 字符）。`

**边界**：跳行依赖 `Preferences > External Tools` 配置的外部脚本编辑器支持行号参数（VS / Rider / VS Code 支持）；不支持时脚本仍会打开但不跳行，位置可从状态提示 / 复制内容获取；问题列表固定按严重度 → 行号排序，不提供筛选 / 自定义排序；`TryOpenAtLine` 不在 EditMode 单测中调用（单测覆盖 `ResolveTarget` 与全部文案），真实跳行需在 Unity 窗口手工验收（记录见 `docs/practice/W4-03-review-list-notes.md`）。

---

### 6.14 审查报告导出与一键复制（W4-05）

审查成功且有 N 条问题时，结果列表下方出现「导出报告 (.md)」「复制报告」「复制问题清单」按钮行。报告文本全部由 `ReviewReportBuilder` 纯函数生成（写入时间戳 / 模型名来自 `_lastReviewModel`），写文件只经 `ReviewReportWriter.TryExport`。

```
[导出入口] DrawReviewResultArea() 有 N 条（非降级、非 0 条）时 → DrawReviewExportBar()
  ├─ 「导出报告 (.md)」→ ExportReviewReport()
  │     ├─ now = DateTime.Now
  │     ├─ report = ReviewReportBuilder.BuildReport(_lastReviewResult, _lastReviewedInput, now, _lastReviewModel)
  │     │     标题 "# 代码审查报告：{文件名}" + 元信息行（生成时间 ｜ 脚本 ｜ 行数 ｜ 模型）
  │     │     + "## 概览"（脚本行数 / 字符数 / 审查结果统计 / 排序 / 解析提示[有跳过或越界时] / 说明）
  │     │     + "## 问题清单"（| # | 严重度 | 行号 | 问题 | 修复建议 |，单元格转义 | 与换行）
  │     │     + "## 修复前后对比"（逐条：位置 / 问题 / 建议 + 修复前原文行 + 修复后（建议方向））
  │     ├─ report 为空（异常情况）→ 状态行 "导出失败：没有可导出的审查问题。" + Warning 日志
  │     ├─ projectRoot = GetProjectRoot()（Application.dataPath 的上一级）
  │     └─ ReviewReportWriter.TryExport(projectRoot, report, now, out 时间戳路径, out 最新路径, out error)
  │            ├─ 成功 → File.WriteAllText 写 review-report-yyyyMMdd-HHmmss.md 与 review-report.md（UTF-8 无 BOM）
  │            │        → 状态行 FormatExportStatus + Debug.Log(FormatExportLog)
  │            └─ 失败（根目录空 / 报告空 / 写入异常）→ 状态行 "导出失败：{error}" + Debug.LogWarning(FormatExportFailedLog)
  ├─ 「复制报告」→ CopyReviewReport()
  │     └─ 同样调 BuildReport(...DateTime.Now...) → systemCopyBuffer = report
  │        → 按钮 1.5 秒「已复制 ✓」+ 状态行「已复制审查报告到剪贴板（N 字符）。」+ Debug.Log(FormatCopyReportLog)
  └─ 「复制问题清单」→ CopyReviewIssueList()
        └─ BuildIssueList(result, input)（标题文件名 + 统计；每条 `1. 【高】路径:行号` + 问题 / 建议）
           → systemCopyBuffer → 按钮 1.5 秒「已复制 ✓」+ 状态行 + Debug.Log(FormatCopyIssueListLog)

[重置] ResetReviewResultState()：连同 _lastReviewModel / _lastReviewExportStatus / _copiedExportKind / _copiedExportFlashUntil 一并清空
[过期重绘] OnEditorUpdate()：_copiedExportKind != None 且到期 → 重置并 Repaint（恢复「复制报告」/「复制问题清单」文案）
```

**报告结构（`BuildReport` 输出骨架）**：

````markdown
# 代码审查报告：BadExample.cs

> 生成时间：2026-12-29 17:45:30 ｜ 脚本：`Assets/Scripts/Test/BadExample.cs` ｜ 26 行 ｜ 模型：`deepseek-chat`

## 概览

- 脚本：`Assets/Scripts/Test/BadExample.cs`（26 行 / 673 字符）
- 审查结果：共 4 条问题（高 1 / 中 2 / 低 1）
- 排序：高 → 中 → 低，同行号升序
- 说明：「修复前」取自脚本原文对应行；「修复后」是模型给出的建议方向（文字要点），不是可直接套用的完整改写，请人工核对后再改代码。

## 问题清单

| # | 严重度 | 行号 | 问题 | 修复建议 |
|---|---|---|---|---|
| 1 | 【高】第 14 行 | 空引用风险 | … | … |

## 修复前后对比

### 1. 【高】第 14 行

- 位置：`Assets/Scripts/Test/BadExample.cs:14`
- 问题：…
- 建议：…

**修复前**（`BadExample.cs` 第 14 行）：

```csharp
        Vector3 targetPosition = _target.position;
```

**修复后**（建议方向）：

…
````

**状态与容错**：

| 场景 | 表现 |
|---|---|
| 解析成功且 N > 0 | 按钮行显示；导出写两份文件并提示 `已导出：review-report-…md（同时更新 review-report.md）；共 N 条问题；X 字符。` |
| 解析降级 / 0 条 / 尚无结果 / 审查中 | 按钮行不显示（无内容可导出） |
| 问题行号越界 | 「修复前」不输出代码，写 `第 N 行超出脚本范围（脚本共 L 行），无法提取对应源码。`；清单表照常列出该行号 |
| 问题行为空行 | 「修复前」写 `第 N 行为空行，无对应源码。` |
| 缺脚本原文（`input` / `Content` 为空） | 「修复前」写 `缺少脚本原文，无法提取对应源码。`；文件名 / 路径用占位名 |
| 脚本文件名 / 路径缺失 | 标题与位置用 `（未知脚本）`；`模型` 为空白时元信息省略模型段 |
| 问题 / 建议含竖线字符或换行 | 表格单元格内折成单行、竖线转义为 `\|`；对比小节与清单折成单行 |
| 根目录为空 / 报告为空 / 写入异常 | `TryExport` 返回 false + 中文原因；状态行 `导出失败：{原因}`，Console 打 Warning，不抛异常 |
| 重复导出 | 时间戳文件各自保留；`review-report.md` 每次覆盖为最新一份 |

**验收日志**（W4-05，Console）：

- 导出成功：`[AI 助手] 已导出审查报告：F:\…\review-report-20261229-174530.md（同时更新 F:\…\review-report.md）；共 4 条问题；2,345 字符。`
- 导出失败：`[AI 助手] 导出审查报告失败：{原因}。`
- 复制报告：`[AI 助手] 已复制审查报告到剪贴板：BadExample.cs，共 4 条问题（2,345 字符）。`
- 复制问题清单：`[AI 助手] 已复制问题清单到剪贴板：BadExample.cs，共 4 条问题（312 字符）。`

**边界**：「修复后」只是模型给出的文字建议方向（审查 Schema 没有改后代码字段），报告里明确标注「不是可直接套用的完整改写」，不自动改脚本；导出写到项目根目录而非 `Assets/`（不触发 Unity 资源导入），产物由 `.gitignore` 的 `/review-report*.md` 忽略；项目根目录取 `Application.dataPath` 的上一级（取不到时退回 `dataPath`）；导出的时间戳用本地时间 `yyyyMMdd-HHmmss`，同一秒内重复导出会覆盖同名时间戳文件；报告不含 API Key、不含渲染后的完整 Prompt 原文；纯逻辑由 `ReviewReportBuilderTests` 28 + `ReviewReportWriterTests` 5 覆盖，文件落盘与按钮交互需在 Unity 窗口手工验收（记录见 `docs/practice/W4-05-export-report-notes.md`）。

---

### 6.15 自然语言生成 Editor 脚本与截断检测（W5-01）

**目标**：输入框写需求 → 点「生成脚本」→ 用生成专用 Prompt 流式请求 → 解析代码 / 类名 / 建议保存路径 + 五项静态检查 → 窗口「脚本生成」区完整显示代码并支持复制；生成阶段**不写任何文件**（保存确认与目录护栏见 [§6.16](#616-生成脚本保存与目录护栏w5-02)）。

**流程**：

```
操作栏「生成脚本」按钮（_isSending 时禁用）
  └─ GenerateScript() ── _isSending 直接返回；否则 _ = GenerateScriptAsync()
       ├─ requirement = _inputText.Trim()；为空 → _lastGenerateStatus = FormatEmptyRequirementStatus() + Debug.LogWarning(FormatEmptyRequirementLog())，不发请求
       ├─ ResetGeneratedScriptState()（清 _lastGeneratedScript / 滚动 / 状态 / 复制提示）
       ├─ LLMConfig.Load() 无效 → 状态行「生成失败：…」+ 输出区 [配置错误]，不发请求
       ├─ userMessage = ScriptGenerationPrompt.BuildUserMessage(requirement)
       ├─ _isSending = true; _isGenerating = true; 新 CTS
       ├─ Debug.Log(FormatGenerateRequestLog(requirement, userMessage))
       ├─ 输出区：`> [生成脚本] {需求}` + `[生成] 使用脚本生成 System Prompt（1,076 字符），max_tokens=4096…生成后先显示，点「保存到 Assets/Editor/Generated」确认后才写入`
       ├─ LLMClient.SendChatStreamAsync(userMessage, delta→AppendOutput, token, ScriptGenerationPrompt.System, ScriptGenerationPrompt.MaxTokens)
       │     └─ 流式成功：LLMResult.FinishReason = handler.FinishReason（流式） / response.choices[0].finish_reason（非流式）
       ├─ 成功分支：
       │     truncated = string.Equals(result.FinishReason, "length", OrdinalIgnoreCase)
       │     generated = GeneratedScriptParser.Parse(result.Content, truncated)
       │     _lastGeneratedScript = generated
       │     成功 → Debug.Log(FormatParseLog)；失败 → Debug.LogWarning(FormatFallbackLog)（RawText 保留）
       │     输出区追加 FormatOutputNotice(generated) 与 （tokens: …, finish_reason=…）
       ├─ 取消分支：[已停止] FormatStoppedMessage(receivedChars)
       └─ 失败分支：[请求失败] result.ErrorMessage（重试过附尝试次数）
      finally：_isSending = false; _isGenerating = false; 释放 CTS；用户停止时打生成停止日志；Repaint()
```

**`GeneratedScriptParser.Parse` 判定顺序**：

| 顺序 | 条件 | 结果 |
|---|---|---|
| 1 | `truncated = true`（`finish_reason = "length"`） | 失败：`模型回复达到 max_tokens 上限被截断（finish_reason = length），脚本不完整；请重试或把需求拆小` |
| 2 | 提取代码并规范化后为空（空回复 / 空代码块 / 无围栏且无 `class`） | 失败：`模型没有返回可用的脚本内容` |
| 3 | 找不到 `class` 声明 | 失败：`未在生成的代码中找到 class 声明（无法确定类名与保存路径）` |
| 4 | `HasBalancedBraces(code) == false`（忽略注释 / 字符串 / 字符字面量后括号不配平，或 `}` 多于 `{`） | 失败：`生成的代码大括号不匹配，脚本不完整（可能回复被截断或输出中断）；请重试` |
| 5 | 其余 | 成功：类名（优先 `public class`）→ `SavePath = Assets/Editor/Generated/{类名}.cs`（非法标识符为空串）→ 行数 / 字符数 → 五项检查与占位符明细 |

**代码提取优先级**（`ExtractCode`，复用 `CodeBlockParser.ExtractCodeBlocks`）：

1. 语言为 `csharp` / `cs` / `c#` 且含 `class` 声明的代码块（取第一个）；
2. 任意含 `class` 声明的代码块；
3. 第一个非空代码块；
4. 没有任何围栏但整段含 `class` 声明 → 整段当代码；否则提取失败。

**窗口显示状态**（`DrawGenerateResultArea`，位于操作栏与审查结果区之间）：

| 状态 | 显示 |
|---|---|
| `_lastGeneratedScript == null` 且 `_isGenerating` | `（正在生成脚本，完成后在此显示类名、保存路径、检查清单与代码预览…）` + 状态行（若有） |
| `_lastGeneratedScript == null` 且未在生成 | `（尚无生成结果：在上方输入框写需求（如「批量给选中的物体加前缀」），点操作栏「生成脚本」；生成后确认保存到 Assets/Editor/Generated）` + 状态行（若有） |
| 解析失败（含截断 / 无 class / 括号不配平） | Warning HelpBox `脚本解析失败（{Error}），原始回复已保留在下方输出区；可重试或手动检查。` + 状态行（若有）；不显示检查清单、复制按钮与预览 |
| 成功 | HelpBox `FormatSummary`（类名 / `保存路径：…` / `N 行 / M 字符 ｜ 检查全部通过` 或 `检查有 K 项未通过（见下方清单）`；同名文件存在时追加「保存时会弹覆盖确认」并转 Warning）+ 五行 `✓ / ✗` 检查清单 + 按钮行「保存到 Assets/Editor/Generated」（W5-02，196 宽，带 tooltip）与「复制脚本 / 已复制 ✓」+ 提示行「保存前会弹确认框；只允许写入 Assets/Editor/Generated，保存后刷新编译，不会自动执行生成的脚本。」+ 状态行 + 逐行等宽代码预览 + 底部 `共 N 行：上方预览区已完整绘制全部代码（可滚动查看），点「复制脚本」得到同样完整的代码。` |
| 点击「复制脚本」 | `systemCopyBuffer = Code`（不含 ``` 围栏、未替换 Tab）；`_copiedGeneratedScript = true`、1.5 秒计时；状态行 `已复制脚本 {类名} 到剪贴板（N 字符）。`；Console 打 `[AI 助手] 已复制生成的脚本：…`；`OnEditorUpdate` 到期清除并重绘 |

**代码预览逐行绘制**（W5-01 修正，解决显示不全）：Tab 按 4 空格显示后 `Split('\n')`，每行 `GUILayout.Label(line, codeStyle)` 由 IMGUI 按实际可用宽度计算高度并自动折行（空行显示为一个空格）；外层 `VerticalScope(helpBox)` + 默认样式 `BeginScrollView(..., GUILayout.Height(previewHeight))`，`previewHeight = Clamp(EstimateCodePreviewHeight(...), 140, max(300, position.height × 0.55))`；内容多于滚动区时可滚动查看末尾，不会裁掉。输出区代码块同样改为逐行 `LabelField`。

**截断 / 文本格式细节**：`finish_reason` 在 `LLMResult.Success` 写入；非流式 `ChatResponse.Choice` 新增 `finish_reason` 字段；流式成功日志追加 `finish_reason={handler.FinishReason}`，请求日志追加 `max_tokens={maxTokens}`。`HasBalancedBraces` 跳过 `//` 行注释、`/* */` 块注释、普通字符串（含转义）、`@""` 逐字字符串（`""` 转义）、`$@"` / `@$"` 插值逐字字符串、`'c'` 字符字面量。

**验收日志**（Console）：

- 请求前：`[AI 助手] 生成请求：需求 N 字符；生成 System Prompt 1,076 字符；user message M 字符；整条请求估算约 T tokens。`
- 解析成功：`[AI 助手] 生成结果：解析成功，类名 BatchRenameTool；保存路径 Assets/Editor/Generated/BatchRenameTool.cs（仅生成，尚未保存）；89 行 / 2,898 字符；检查全部通过；原始回复 K 字符。`
- 解析失败：`[AI 助手] 生成结果：脚本解析失败（{原因}），已按纯文本保留原始回复，未生成保存路径；原始回复 K 字符。`（Warning）
- 复制：`[AI 助手] 已复制生成的脚本：BatchRenameTool（2,898 字符）到剪贴板。`
- 输入为空：`[AI 助手] 无法生成脚本：输入框为空，请先填写需求。`（Warning）

**边界**：生成阶段不写文件、不调用 `AssetDatabase.Refresh`、不编译生成脚本（保存与编译验收见 §6.16）；五项检查只是静态提示，不等于编译通过；`PassesChecks` 为 false 仍可复制（由用户决定是否修改）；同名文件只提醒不拦截；`SavePath` 只校验类名合法性（防 `..` / 路径分隔符越界），不检查类是否重名。纯逻辑由 `ScriptGenerationPromptTests` 12 + `GeneratedScriptParserTests` 47 覆盖，窗口生成 / 预览 / 复制交互需在 Unity 手工验收（记录见 `docs/practice/W5-01-gen-script-notes.md`）。

---

### 6.16 生成脚本保存与目录护栏（W5-02）

**目标**：用户在「脚本生成」区点「保存到 Assets/Editor/Generated」→ 护栏校验 → 模态确认 → 落盘 → 刷新编译；只允许固定目录、不静默覆盖、**不自动执行**生成的脚本。

**流程**：

```
「脚本生成」区按钮「保存到 Assets/Editor/Generated」（196×22，带 tooltip）
  └─ SaveGeneratedScript()
       ├─ _lastGeneratedScript == null 或 !IsSuccess → 直接返回
       ├─ projectRoot = GetProjectRoot()
       ├─ GeneratedScriptWriter.InspectTarget(projectRoot, script.SavePath, out fullPath, out exists, out error)
       │     失败 → _lastGenerateStatus = "保存被拒绝：" + error；Debug.LogWarning(FormatRefusedLog)；Repaint()
       │              （不弹确认框、不创建目录 / 文件）
       ├─ EditorUtility.DisplayDialog(ConfirmTitle,
       │        FormatConfirmMessage(script, exists),          // 新文件 / 同名覆盖（不可撤销）+ 类名 / 行数 / 字符数 + 未通过项提醒 + 不自动执行
       │        FormatConfirmOkButton(exists),                // 「保存」/「覆盖保存」
       │        ConfirmCancelButton)                          // 「取消」
       │     取消 → _lastGenerateStatus = FormatCancelledStatus；Debug.Log(FormatCancelledLog)；Repaint()
       ├─ GeneratedScriptWriter.TrySave(projectRoot, script, exists, out fullPath, out error)
       │     失败 → _lastGenerateStatus = "保存失败：" + error；Debug.LogWarning(FormatSaveFailedLog)；Repaint()
       └─ AssetDatabase.Refresh()                              // 触发导入与编译；不执行脚本
          _lastGenerateStatus = FormatSavedStatus(script, script.SavePath)
          Debug.Log(FormatSavedLog(script, script.SavePath))
          Repaint()
```

**`GeneratedScriptWriter.InspectTarget` 两道护栏**：

| 层 | 规则 | 失败示例（中文原因） |
|---|---|---|
| 字符串层 | 空白拒绝；`\` 归一为 `/`；拒绝以 `/` 开头或含 `:`；必须以 `Assets/Editor/Generated/` 开头；逐段拒绝空段 / `.` / `..`；必须正好一层且文件名匹配 `^[A-Za-z_][A-Za-z0-9_]*\.cs$` | `只允许项目内的相对路径（拒绝绝对路径 / 盘符 / 盘符流）：…`、`只允许保存到 Assets/Editor/Generated/ 目录内，已拒绝：…`、`保存路径包含非法路径段（空段 / . / ..），已拒绝：…`、`保存路径必须形如 Assets/Editor/Generated/{合法类名}.cs（不允许子目录或非法文件名）：…` |
| 路径层 | `Path.GetFullPath` 解析根目录 / 允许目录 / 候选路径，候选必须以「允许目录 + 分隔符」为前缀（Windows 忽略大小写，防 `GeneratedX` 前缀混淆） | `解析后的路径越出允许目录 Assets/Editor/Generated，已拒绝：…` |

**落盘约定**：`TrySave` 在目标已存在且 `overwriteExisting == false` 时拒绝（`目标文件已存在且未确认覆盖：…`）；自动 `Directory.CreateDirectory` 允许目录；`File.WriteAllText(…, new UTF8Encoding(false))` 写 UTF-8 无 BOM；`BuildFileContent` 统一 `\n` 并在末尾补一个换行；失败一律返回 false + 中文原因，不抛异常；**不调用 `AssetDatabase.Refresh`、不执行脚本**（刷新由窗口在成功后调用）。

**验收日志**（Console）：

- 保存成功：`[AI 助手] 已保存生成的脚本：Assets/Editor/Generated/BatchRenameTool.cs（类名 BatchRenameTool，89 行 / 2,898 字符）；已触发 AssetDatabase.Refresh，未自动执行脚本。`
- 取消：`[AI 助手] 已取消保存生成的脚本：Assets/Editor/Generated/BatchRenameTool.cs（未写入文件）。`
- 护栏拒绝：`[AI 助手] 拒绝保存生成的脚本（…）：{原因}。`（Warning）
- 写盘失败：`[AI 助手] 保存生成的脚本失败：{原因}。`（Warning）

**边界**：不检查生成脚本能否编译（由 Unity 导入后完成）；五项检查未通过仍允许保存（确认框有提醒）；不提供自定义文件名 / 目录；不生成 `.meta`（Unity 导入时自动创建）；`Assets/Editor/Generated/` 已在 `.gitignore`。纯逻辑由 `GeneratedScriptWriterTests` 19 覆盖，确认框与落盘交互需在 Unity 手工验收（记录见 `docs/practice/W5-02-save-guard-notes.md`）。

---

### 6.17 工具 Schema 与 `tool_calls` 选择（W5-03）

**目标**：把「4 个编辑器工具能做什么」用 JSON Schema 告诉模型，让模型对中文指令返回「调用哪个工具 + 参数」的结构化 `tool_calls`；**本步只展示、不执行**（执行器与两轮回调在 W5-04）。

**流程**：

```
窗口「工具调用（W5-03：只选择，不执行）」区「测试工具选择」（112×22，_isSending 时禁用）
  └─ SelectTool() → SelectToolAsync()
       ├─ instruction = _inputText.Trim()
       │     为空 → _lastToolCallStatus = FormatEmptyInstructionStatus()；Debug.LogWarning(FormatEmptyInstructionLog())；返回（不发请求）
       ├─ ResetToolCallState()                                   // 清上次结果与状态
       ├─ LLMConfig.Load() 无效 → 状态行「工具选择失败：…」+ 输出区 [配置错误]；返回
       ├─ toolsJson = EditorToolDefinitions.BuildToolsJson()     // 紧凑单行，4 个 function
       ├─ 置 _isSending / _isSelectingTool / 新 CTS；Debug.Log(FormatSelectionRequestLog)
       ├─ 输出区写 > [工具选择] 指令 + [工具] 附带 4 个工具定义（…）；不执行任何场景操作。
       ├─ LLMClient.SendChatAsync(instruction, token, EditorToolDefinitions.SystemPrompt, toolsJson)
       │     └─ BuildRequestBody 追加 "tools":[...],"tool_choice":"auto"；ParseResponse 解析 tool_calls → LLMResult.ToolCalls
       ├─ 成功且 ToolCalls.Count > 0：
       │     _lastToolCalls = result.ToolCalls；状态行 FormatSelectionStatus；Debug.Log(FormatSelectionLog)；输出区追加 FormatSelectionOutputNotice
       ├─ 成功但没有 tool call：
       │     状态行 / Warning / 输出区 FormatNoToolCall*(finish_reason)；模型原始回复（若有）追加到输出区
       ├─ 取消 / 失败 / 未预期异常：与普通发送同路径（保留已输出内容、按钮恢复「发送」）
       └─ finally 复位 _isSending / _isSelectingTool，释放 CTS，Repaint()
```

**工具集与 Schema**（`EditorToolDefinitions.All`，顺序即 `tools` 数组顺序）：

| 工具 | 参数（全部必填） | 约束 |
|---|---|---|
| `create_object` | `prefabName`(string) / `name`(string) / `position`(array) | `position`：`items.type = number`、`minItems = maxItems = 3` |
| `rename_objects` | `keyword`(string) / `prefix`(string) | `keyword` 为区分大小写的包含匹配；未给前缀时模型填 `Renamed_` |
| `set_property` | `name`(string) / `property`(string, enum) / `value`(string) | `property` 枚举 13 项：`active` / `static` / `tag` / `layer` / `position.x~z` / `rotation.x~z` / `localScale.x~z`；`value` 一律字符串 |
| `add_component` | `name`(string) / `component`(string) | 组件类名不含命名空间；已存在不重复添加 |

**请求体与响应**（详见 §8.2）：

- 传入 `toolsJson` 时请求体在 `max_tokens` 之后追加 `"tools":[...],"tool_choice":"auto"`；`toolsJson` 为 null / 空白时与旧请求体逐字节一致（测试锁定）。
- 响应 `choices[0].message.tool_calls[i] = { id, type, function: { name, arguments } }`（`arguments` 是 **JSON 字符串**）；`content` 通常为空、`finish_reason = "tool_calls"`；`MapToolCalls` 跳过 null / 缺 `function` / 空工具名的残缺项。

**验收日志**（Console / 输出区）：

- 请求前：`[工具选择] 请求：附带 4 个工具定义（tools JSON N 字符），指令：把 Cube 改名`
- 有 tool call：`[工具选择] 模型返回 1 个 tool call：rename_objects({"keyword":"Cube","prefix":"Renamed_"})`；窗口状态行 `模型选择了 1 个工具调用（W5-03 仅展示，不执行）：…`
- 无 tool call：`[工具选择] 模型没有返回 tool call（finish_reason=stop）。`（Warning）；输出区 `[工具选择] 模型没有返回 tool call（finish_reason=stop），以下为模型原始回复：`
- 空指令：`[AI 助手] 工具选择：输入框为空，未发起请求。`（Warning）
- 请求成功日志（`LLMClient`）追加 `，tool_calls=1（rename_objects）`

**边界**：不执行任何工具 / 场景操作；不校验模型填的参数是否合法（只展示）；不处理多工具并行执行；流式不支持 `tool_calls` 增量（本步工具选择轮走非流式）；工具定义由 `EditorToolDefinitionsTests` 23 个 + `ToolCallTests` 17 个 + `LLMClientTests` 新增 10 个覆盖（记录见 `docs/practice/W5-03-tool-schema-notes.md`）。

### 6.18 本地工具执行与多轮回调（W5-04）

**目标**：模型只决定「调哪个工具 + 参数」，**执行权在本地**——每轮 tool_calls 先弹确认框，确认后由 `ToolExecutor` 改场景（注册 Undo），再把结果作为 `role:"tool"` 消息回传，模型据此继续调用或总结；多操作指令允许最多 3 轮工具调用。

**流程**：

```
窗口「工具调用（W5-04：确认后执行 + 结果回传）」区「执行 AI 操作」（112×22，_isSending 时禁用）
  └─ RunToolAgent() → RunToolAgentAsync()
       ├─ instruction = _inputText.Trim()；为空 → 状态行 + Warning，返回
       ├─ ResetToolCallState()；LLMConfig.Load() 无效 → 状态行 + [配置错误]，返回
       ├─ toolsJson = EditorToolDefinitions.BuildToolsJson()；conversation = new ToolConversation(ToolAgentPrompt.SystemPrompt, instruction)
       ├─ 置 _isSending / _isRunningToolAgent / 新 CTS；Debug.Log(FormatRequestLog)；输出区 > [AI 操作] 指令 + [工具] 说明
       └─ while (round < MaxToolRounds)：
            round++
            SendChatWithMessagesAsync(conversation.ToMessagesJson(), token, toolsJson)
              ├─ 失败：取消 → FormatStoppedStatus + 输出区停止提示（已执行改动保留）；其他 → 状态行 + [请求失败]；break
              ├─ 无 tool call：第 1 轮 → FormatNoToolCall* + 原始回复；第 2 轮起 → 输出区 [AI 总结] + FormatCompletedStatus；break
              └─ 有 tool call：
                   ├─ _lastToolCalls = calls；状态行 FormatPendingConfirmStatus；Debug.Log(FormatToolCallsLog)；输出区 [模型第 R 轮] 请求调用 N 个工具
                   ├─ EditorUtility.DisplayDialog(ConfirmTitle, FormatConfirmMessage(calls, round), ConfirmOkButton, ConfirmCancelButton)
                   │     取消 → 状态行 FormatConfirmCancelledStatus + 输出区 [已取消]；break（场景不变）
                   └─ 确认：
                        conversation.AddAssistantToolCalls(result.Content, calls)
                        for i in calls：
                          exec = ToolExecutor.Execute(call)
                            ├─ ToolInvocation.TryParse 失败 → Fail(原因 + （未做任何修改）)
                            └─ 通过 → IncrementCurrentGroup → 分派 4 个工具（Undo 注册）→ finally CollapseUndoOperations
                          _lastToolResults.Add(exec)
                          conversation.AddToolResult(EffectiveCallId(call, i), exec.ToToolMessageContent())
                          executedCount++；Debug.Log(exec.FormatLog(i+1))；输出区 [执行 #i] ✓/✗
                        状态行「第 R 轮已执行 N 个工具调用（成功 X 个，失败 Y 个），正在回传结果…」；Debug.Log(FormatExecutedLog)
       循环跑满仍未结束（round == MaxToolRounds 且模型仍要调工具）：
         状态行 FormatRoundLimitStatus + Debug.Log(FormatRoundLimitLog) + 输出区 [轮次上限]
         SendChatWithMessagesAsync(conversation.ToMessagesJson(SystemPrompt + "\n" + SummaryInstruction), token, toolsJson: null)
           → 成功：[AI 总结] + FormatCompletedStatus；取消 / 失败同口径提示
       finally 复位 _isSending / _isRunningToolAgent / _stopRequested，释放 CTS，用户停止时打日志，Repaint()
```

**两轮消息结构**（`ToolConversation.ToMessagesJson` 输出，见 §8.2 示例）：

1. `{"role":"system","content":"…（ToolAgentPrompt.SystemPrompt）"}`（强制总结轮替换为 `SystemPrompt + SummaryInstruction`）
2. `{"role":"user","content":"给所有 Cube 加 Prop_ 前缀并标记 static"}`
3. `{"role":"assistant","content":"","tool_calls":[{"id":"call_xxx","type":"function","function":{"name":"rename_objects","arguments":"{\"keyword\":\"Cube\",\"prefix\":\"Prop_\"}"}}]}`
4. `{"role":"tool","tool_call_id":"call_xxx","content":"{\"ok\":true,\"tool\":\"rename_objects\",\"message\":\"…\",\"affected\":[\"Prop_Cube\"]}"}`
5. …下一轮 `assistant(tool_calls)` + `tool`，直到模型返回纯文本总结

**确认框与 Undo**：

- 每轮 tool_calls 弹一次 `EditorUtility.DisplayDialog`，标题 `确认执行 AI 操作`，正文列出 `1. 工具名` 与 `参数：{…}`，末尾提示「执行后会修改当前场景，可用 Ctrl+Z 撤销。」；按钮「执行」/「取消」；
- 取消 → 整个流程终止（本轮及后续都不执行），状态行 `已取消执行：未对场景做任何修改。`；
- 每次 `ToolExecutor.Execute` 用 `Undo.IncrementCurrentGroup` + `Undo.CollapseUndoOperations` 合成一个 Undo 组（组名 `AI 操作：{工具名}`），批量改名等一次 Ctrl+Z 整体回退；创建物体用 `Undo.RegisterCreatedObjectUndo`，改名 / 改属性用 `Undo.RecordObject`，加组件用 `Undo.AddComponent`；改动后 `EditorSceneManager.MarkSceneDirty`。

**W5-05 失败护栏（补充）**：

- **失败 / 异常回滚**：`ToolExecutor.Execute` 在工具返回失败或抛异常时调用 `RollbackUndoGroup(undoGroup)` → `Undo.RevertAllDownToGroup(undoGroup)`，异常前已做的部分修改被恢复，完全没改的调用也不在撤销栈留下空的「AI 操作：…」记录；回滚本身出错只打 Warning，不抛异常；
- **失败不误报成功**：`set_property` 改 `tag` 前先用 `IsTagDefined`（`InternalEditorUtility.tags`）检查标签是否已在 Tag Manager 定义（Unity 2022 赋未定义 tag 只打日志、不抛异常，旧 catch 兜不住）；`layer` / 布尔 / 数字等校验都在 `RecordObject` 之前完成；
- **失败计数**：窗口 `RunToolAgentAsync` 统计 `failedCount`，传给 `FormatCompletedStatus(modelRounds, executedCount, failedCount)` 与 `FormatCompletedLog`——有失败时状态行 / 日志写「成功 X 个，失败 Y 个，失败调用未修改场景；成功的改动可 Ctrl+Z 撤销」，无失败保持 W5-04 原文案；
- **模糊 / 错误指令**：`SystemPrompt` 末尾要求「指令模糊、缺少对象名或工具做不了时不要猜测、不要调用工具，直接用中文请用户补充明确信息」；真实接口试跑「把场景整理一下」不返回 tool call、直接追问，错误指令由工具返回失败原因、模型如实说明；
- **测试**：`ToolExecutorTests` 18 个在 EditMode 测试运行器打开的临时场景（未保存的 untitled 场景，直接复用、不再新建 Additive 场景）里真实调用 `ToolExecutor`，TearDown 只销毁测试新增物体并 `Undo.ClearAll()`。

**验收日志**（Console / 输出区）：

- 请求前：`[AI 操作] 请求：附带 4 个工具定义（tools JSON N 字符），最多 3 轮工具调用，指令：…`
- 每轮：`[AI 操作] 第 R 轮请求模型（messages N 条）…`；`[AI 操作] 第 R 轮模型返回 tool call：rename_objects({…})`
- 执行：`[AI 操作] 执行 #1 rename_objects ✓：已将 1 个物体改名：Cube → Prop_Cube。`；`[AI 操作] 第 R 轮执行完成：成功 1 个，失败 0 个。`
- 取消：`[AI 操作] 用户取消执行（第 R 轮），场景未修改。`
- 上限：`[AI 操作] 已达到工具调用轮次上限（3 轮），不再执行新的工具调用，改为强制总结。`
- 完成：`[AI 操作] 完成：共 R 轮模型请求，执行 N 个工具调用。`
- 无 tool call（第 1 轮）：`[AI 操作] 模型没有返回 tool call（finish_reason=stop）。`（Warning）
- 空指令：`[AI 助手] AI 操作：输入框为空，未发起请求。`（Warning）

**边界**：只操作当前激活场景、不保存场景、不执行脚本、不碰 Project 资源（仅读取 `Assets/` 预制体用于实例化）；找不到对象 / 组件 / 预制体 / 标签或参数非法只报错不改场景；`rename_objects` 跳过已带前缀物体防重复叠加；工具轮全部非流式；多工具顺序执行不并行；纯逻辑由 `ToolInvocationTests` 25 + `ToolExecutionResultTests` 10 + `ToolConversationTests` 18 + `LLMClientTests` 5 覆盖，`ToolExecutor` 与窗口交互需在 Unity 手工验收（记录见 `docs/practice/W5-04-tool-executor-notes.md`）。

### 6.19 请求参数设置与窗口状态条（W6-01）

```
设置页「应用请求参数」→ ApplyRequestSettings()
  → ClampTemperature/ClampMaxTokens/ClampTimeoutSeconds
  → LLMRequestSettings.Temperature / MaxTokens / TimeoutSeconds（写 EditorPrefs）
  → 状态提示「已应用请求参数：温度 0.5 · 最大 2048 tokens · 超时 60s。无需重启，下一次请求立即生效。」

窗口发请求（5 条链路任一）
  → LLMRequestSettings.CreateClient(config)          // 每次请求前读最新 EditorPrefs → 快照进 LLMClient
  → SetHeaderStatus(Busy, "发送 / 审查 / 生成脚本 / 工具选择 / AI 操作")
  → LLMClient.SendChatStreamAsync / SendChatAsync / SendChatWithMessagesAsync(maxTokens 默认 0 → _defaultMaxTokens)
      → BuildRequestBody / BuildMessagesRequestBody(..., temperature: _temperature)
      → Debug.Log：第一行含 FormatRequestParamsLog(_temperature, maxTokens, _timeoutSeconds) + 换行「请求体: {json}」
  → ApplyResultHeaderStatus(result)                   // 成功 / Cancelled → 就绪；失败 → 出错：原因
  → finally ResetBusyHeaderStatus()                   // 兜底把「请求中」恢复为「就绪」
```

| 项 | 约定 |
|---|---|
| 参数默认值 | 温度 `1.0`（0~2，两位小数）、最大 token `1024`（64~8192）、超时 `30` 秒（1~300）；与 W6-01 之前的行为一致 |
| 存储 | `EditorPrefs`：`UnityAiAssistant.Request.Temperature` / `.MaxTokens` / `.TimeoutSeconds`（与窗口开关同一套，不写仓库 / 项目文件） |
| 生效时机 | 窗口每次请求前 `CreateClient` 读取并快照；已发出的请求不受影响，下一次请求立即生效（无需重启 / 重编译） |
| 请求体字段 | `temperature` 追加在 `max_tokens` 之后、`tools` 之前，用不变文化格式输出（`0.5`、`1`）；客户端 `temperature == null` 时请求体与旧版逐字节一致（测试锁定） |
| 生成脚本 | `max_tokens = max(LLMRequestSettings.MaxTokens, ScriptGenerationPrompt.MaxTokens)`（≥ 4096），避免长脚本被调小后的设置截断 |
| 状态条 | `HeaderStatusKind { Ready, Busy, Error }`；文案 `就绪` / `请求中…（操作）` / `出错：原因`（原因为空显示「未知错误」）；`GetHeaderStatusMessageType`：Busy → Info、Error → Error、Ready → None |
| 参数摘要行 | `当前参数：模型 {model} · 温度 0.5 · 最大 2048 tokens · 超时 60s（在「设置…」中修改，下一次请求立即生效）`；只在 `OnEnable` / `OnFocus` 刷新（不在 `OnGUI` 每帧读配置 / 文件），从设置页切回窗口即更新 |

**验收日志**（Console）：

- 请求首行：`[LLMClient] POST https://…（流式，temperature=0.5，max_tokens=2048，超时=60s，已使用 System Prompt N 字符）`；非流式 `（temperature=…，max_tokens=…，超时=…s，已使用 / 未使用 System Prompt …）`；多轮 `（多轮消息，temperature=…，max_tokens=…，超时=…s，已附带工具定义（N 字符）| ，不带 tools（总结轮））`
- 请求体第二行仍为 `请求体: {…}`，末尾为 `…,"max_tokens":2048,"temperature":0.5}`（带 tools 时 temperature 在 tools 之前）
- 排查：首行显示 `temperature=1，max_tokens=1024，超时=30s` 说明设置未点「应用请求参数」；首行没有 `temperature=` 说明 Unity 未编译到 W6-01 代码

**边界**：超时对非流式是总时长、对流式是空闲超时（沿用 W3-01）；温度 / 最大 token / 超时不影响 `LLMConfig` 的 Base URL / 模型名 / Key；不做日志文件与成本统计（W6-02）。测试：`LLMRequestSettingsTests` 11 + `LLMClientTests`（temperature 请求体 / 格式 / 构造校验 / `FormatRequestParamsLog` 14 个）+ `AIAssistantWindowTests`（`FormatHeaderStatus` / `GetHeaderStatusMessageType` 5 个）；记录见 `docs/practice/W6-01-request-settings-notes.md`。

### 6.20 请求用量、费用估算与请求日志（W6-02）

```
窗口发请求（5 条链路任一）
  → LLMClient.Send*：Stopwatch 包住重试循环 → result.WithDuration(耗时)
  → 窗口 RecordRequestUsage(场景, config.Model, result, 请求文本, 回复文本)
      → RequestUsageRecord.Create(场景, 模型, result, 请求文本, 回复文本, DateTime.Now)
          // 失败 → token / 费用 0，留 ErrorKind 与耗时；成功 → 服务端 usage 优先，无 usage 按 2 字符 / token 粗估
      → _lastUsageSummary = RequestUsageLog.FormatSummary(record)      // 窗口底部（外层滚动之外）显示
      → RequestUsageWriter.TryAppend(Application.dataPath, record, out logPath, out writeError)
          // 追加写 {项目根}/Logs/ai-assistant-requests.jsonl（UTF-8 无 BOM，一行一条 JSON）
      → Debug.Log / Debug.LogWarning(RequestUsageLog.FormatConsoleLog(record, logPath, writeError))
  → ApplyResultHeaderStatus(result) / 更新输出区
```

| 项 | 约定 |
|---|---|
| 记录范围 | 对话（`Chat`）/ 审查（`Review`）/ 生成脚本（`GenerateScript`）/ 工具选择（`ToolSelect`）/ AI 操作每一轮与强制总结轮（`ToolOperation`） |
| token 来源 | 优先 `LLMResult.PromptTokens` / `CompletionTokens` / `TotalTokens`（服务端 `usage`，流式取结束前的 `usage`）；成功但都为 0 → `ContextPacker.EstimateTokens(字符数)` 粗估并置 `TokensEstimated`（摘要 / 日志标「按字符粗估」「按粗估 token」） |
| 耗时 | `LLMResult.DurationMilliseconds`：整次 `Send*` 从开始到返回（含重试与退避等待），由 `Stopwatch` 测量后 `WithDuration` 写入 |
| 费用估算 | `RequestCostEstimator.Estimate(model, prompt, completion)`：`deepseek-chat` 输入 2 / 输出 8 元每百万 token、`deepseek-reasoner` 4 / 16、未知模型默认 2 / 8（标「默认单价」）；仅供参考，不是账单，不进配置 |
| 失败 / 取消 | token 与费用记 0，保留 `ErrorKind`（`LLMResult.Kind` 名称）、`Attempts` 与耗时；摘要显示 `失败（Timeout）`，不显示费用 |
| 窗口底部 | `DrawUsageFooter()` 位于外层 `ScrollView` 之外固定可见：标题「请求用量与费用估算」+ `FormatSummary` + `HintText`；只显示最近一次请求，历史看 jsonl |
| 日志文件 | `{项目根}/Logs/ai-assistant-requests.jsonl`（`Logs/` 已在 `.gitignore`，不入库）；UTF-8 无 BOM、追加写、目录不存在自动创建；写失败只打 Warning，不影响请求结果 |
| JSON 字段 | `time`（`yyyy-MM-dd HH:mm:ss`）/ `scenario` / `model` / `promptTokens` / `completionTokens` / `totalTokens` / `tokensEstimated` / `durationMs` / `attempts` / `success` / `errorKind` / `costCny`；**没有 Key / 请求头字段** |

**验收日志**（Console + 窗口底部 + 日志文件）：

- 窗口底部：`最近一次请求：对话 · 模型 deepseek-chat · 耗时 1.23s · 输入 1,422 / 输出 286 / 合计 1,708 tokens（服务端 usage） · 费用约 ¥0.0051`
- Console：`[AI 助手] 请求用量：对话 · 模型 deepseek-chat · 耗时 1.23s · 输入 1,422 / 输出 286 / 合计 1,708 tokens（服务端 usage） · 费用约 ¥0.0051；已追加到请求日志 F://Projects//unity-ai-editor-assistant//Logs//ai-assistant-requests.jsonl`
- 日志一行：`{"time":"2027-01-01 19:10:02","scenario":"对话","model":"deepseek-chat","promptTokens":1422,"completionTokens":286,"totalTokens":1708,"tokensEstimated":false,"durationMs":1234,"attempts":1,"success":true,"errorKind":"","costCny":0.005132}`
- 排查：出现「按字符粗估」说明该次响应没有 `usage`（兜底，属正常）；产物在 `Logs/` 下，`git status` 不应看到它。

**边界**：不做跨请求汇总 / 预算告警 / 按天统计；单价表写死在 `RequestCostEstimator` 常量里（改价要改代码 + 测试）；不改请求体、响应解析与重试逻辑。

---

## 7. 脚本说明

### 7.1 索引

| 脚本 | 层 | 命名空间 | 行数 | 职责 | 测试数 |
|---|---|---|---|---|---|
| `Assets/Editor/Core/LLMClient.cs` | Core | `UnityAiAssistant.Editor.Core` | 1071 | LLM 请求（普通 / 流式 SSE / W5-04 多轮 messages）、超时、重试、取消、system 消息、可选 `maxTokens`、`finish_reason` 回填、可选 `toolsJson`（W5-03：追加 `tools` + `tool_choice:"auto"`）、响应解析（含 `tool_calls`）与错误文案；W6-01：可选 `temperature`（`double?`）/ `defaultMaxTokens`、请求体可选 `temperature`、默认 `maxTokens=0` 用客户端值、请求日志首行 `FormatRequestParamsLog`；W6-02：三个 `Send*` 用 `Stopwatch` 记录总耗时（`WithDuration`），流式重试循环抽成 `SendChatStreamWithRetryAsync` | 42 |
| `Assets/Editor/Core/LLMRequestSettings.cs` | Core | `UnityAiAssistant.Editor.Core` | 147 | W6-01：请求参数设置（温度 0~2 / 最大 token 64~8192 / 超时 1~300 秒；`EditorPrefs` 存取、钳制、`ResetToDefaults`、`CreateClient(config)`、`FormatSummary`） | 11（`LLMRequestSettingsTests`） |
| `Assets/Editor/Core/RequestUsageRecord.cs` | Core | `UnityAiAssistant.Editor.Core` | 178 | W6-02：请求用量记录（`UsageScenario` 五种场景、模型 / token / `TokensEstimated` / 耗时 / 成功 / `ErrorKind` / `Attempts` / 费用）；`Create` 优先服务端 usage，成功无 usage 按字符粗估（2 字符 / token），失败记 0 | 覆盖于 `RequestUsageLogTests` |
| `Assets/Editor/Core/RequestCostEstimator.cs` | Core | `UnityAiAssistant.Editor.Core` | 84 | W6-02：费用估算（元）——`ResolvePrice` 单价表（chat 2 / 8、reasoner 4 / 16、未知默认 2 / 8）、`Estimate`、`IsKnownModel` | 覆盖于 `RequestUsageLogTests` |
| `Assets/Editor/Core/RequestUsageLog.cs` | Core | `UnityAiAssistant.Editor.Core` | 224 | W6-02：用量文案与 JSON 行——`DescribeScenario` / `FormatDuration` / `FormatCost` / `FormatMetrics` / `FormatSummary` / `FormatConsoleLog` / `BuildJsonLine`（字段固定、无 Key / 请求头） | 26（`RequestUsageLogTests`） |
| `Assets/Editor/Core/RequestUsageWriter.cs` | Core | `UnityAiAssistant.Editor.Core` | 93 | W6-02：用量日志落盘——`ResolveLogPath`（`Logs/ai-assistant-requests.jsonl`）、`TryAppend` 追加写（UTF-8 无 BOM、自动建目录、失败返回原因不抛异常） | 9（`RequestUsageWriterTests`） |
| `Assets/Editor/Core/LLMConfig.cs` | Core | `UnityAiAssistant.Editor.Core` | 369 | 配置读取/保存/校验、Key 优先级、掩码、路径 | 3 + 14 |
| `Assets/Editor/Core/LLMResult.cs` | Core | `UnityAiAssistant.Editor.Core` | 171 | 调用结果不可变对象、错误枚举、重试判定、`FinishReason`（W5-01）、`ToolCalls` / `HasToolCalls`（W5-03）、`DurationMilliseconds` / `WithDuration`（W6-02） | 覆盖于上述测试 |
| `Assets/Editor/Core/SseParser.cs` | Core | `UnityAiAssistant.Editor.Core` | 323 | SSE 增量解析（字节缓冲、Delta/Done 事件、usage、错误块） | 12 |
| `Assets/Editor/Core/SseDownloadHandler.cs` | Core | `UnityAiAssistant.Editor.Core` | 143 | `DownloadHandlerScript`：收字节 → 喂解析器 → 事件入队；保留前 4KB 原文 | 间接（经 `SseParserTests` / `LLMClient`） |
| `Assets/Editor/Core/SystemPrompt.cs` | Core | `UnityAiAssistant.Editor.Core` | 95 | System Prompt 常量（角色 / 范围 / 约束 / 固定三节输出）、标题常量、结构校验 | 6 |
| `Assets/Editor/Core/ContextPacker.cs` | Core | `UnityAiAssistant.Editor.Core` | 333 | 选中 `.cs` 读取（全文读取 `TryReadSelectedScriptText` 与 W4-01 共用）、8,000 字符预算截断（换行回退）、token 粗估、user message 拼接与用量文案 | 24 |
| `Assets/Editor/Core/ScriptReviewInput.cs` | Core | `UnityAiAssistant.Editor.Core` | 333 | W4-01：审查输入准备——读取选中 `.cs` 全文、生成带行号文本、统计行数 / 字符数 / token 粗估、摘要 / 日志 / 预览文案 | 30 |
| `Assets/Editor/Core/ReviewPrompt.cs` | Core | `UnityAiAssistant.Editor.Core` | 102 | W4-02：审查专用 System Prompt（六类审查项 + 硬约束 + JSON 数组 Schema + 样例）、字段常量、`BuildUserMessage` | 8 |
| `Assets/Editor/Core/CodeReviewResult.cs` | Core | `UnityAiAssistant.Editor.Core` | 274 | W4-02：`ReviewSeverity` 归一与排序权重、`ReviewIssue`、`CodeReviewResult`（成功 / 降级、统计、`GetSortedIssues`） | 覆盖于解析器测试 |
| `Assets/Editor/Core/ReviewResultParser.cs` | Core | `UnityAiAssistant.Editor.Core` | 746 | W4-02：审查回复容错 JSON 解析——剥围栏 / 提取数组 / 逐条校验 / 行号与 severity 容错 / 失败降级（含最小 JSON 游标） | 48 |
| `Assets/Editor/Core/ReviewIssueLocator.cs` | Core | `UnityAiAssistant.Editor.Core` | 294 | W4-03：审查问题定位与复制——`ResolveTarget` 行号钳制、`LineTarget`、卡片 / 剪贴板 / 状态 / 日志文案、`TryOpenAtLine`（`AssetDatabase.OpenAsset` 跳行） | 36 |
| `Assets/Editor/Core/ReviewReportBuilder.cs` | Core | `UnityAiAssistant.Editor.Core` | 379 | W4-05：审查报告生成——`BuildReport`（概览 / 清单表 / 修复前后对比）、`BuildIssueList`、时间戳文件名、统计与导出 / 复制文案（纯函数） | 28（同测于 `ReviewReportBuilderTests`） |
| `Assets/Editor/Core/ReviewReportWriter.cs` | Core | `UnityAiAssistant.Editor.Core` | 68 | W4-05：审查报告落盘——`TryExport` 写项目根目录时间戳文件 + `review-report.md`（UTF-8 无 BOM，失败返回原因） | 5（`ReviewReportWriterTests`） |
| `Assets/Editor/Core/ScriptGenerationPrompt.cs` | Core | `UnityAiAssistant.Editor.Core` | 81 | W5-01：脚本生成专用 System Prompt（1,076 字符）、`GeneratedFolder`、`CodeFence`、`MaxTokens = 4096`、`BuildUserMessage` | 12（`ScriptGenerationPromptTests`） |
| `Assets/Editor/Core/GeneratedScriptResult.cs` | Core | `UnityAiAssistant.Editor.Core` | 166 | W5-01：生成结果模型——代码 / 类名 / 建议保存路径 / 行数与字符数 / 五项检查 / 占位符明细 / `PassesChecks` / `FailedCheckCount` | 覆盖于 `GeneratedScriptParserTests` |
| `Assets/Editor/Core/GeneratedScriptParser.cs` | Core | `UnityAiAssistant.Editor.Core` | 657 | W5-01：生成回复解析——代码提取、类名与 `BuildSavePath`、五项检查、截断与 `HasBalancedBraces` 判失败、检查清单 / 摘要 / 同名提醒 / 日志 / 复制文案（W5-02 同步「尚未保存 / 保存时会弹覆盖确认」口径） | 47（`GeneratedScriptParserTests`） |
| `Assets/Editor/Core/GeneratedScriptWriter.cs` | Core | `UnityAiAssistant.Editor.Core` | 327 | W5-02：生成脚本落盘——`InspectTarget` 两道目录护栏、`TrySave` 覆盖保护 / UTF-8 无 BOM / 末尾补换行 / 自动建目录、`BuildFileContent`、确认框 / 保存 / 取消 / 拒绝 / 失败文案 | 19（`GeneratedScriptWriterTests`） |
| `Assets/Editor/Core/EditorToolDefinition.cs` | Core | `UnityAiAssistant.Editor.Core` | 191 | W5-03：`ToolParameter` 参数 Schema（`String` / `EnumString` / `NumberArray` 工厂、枚举与数组约束）与 `EditorToolDefinition`（工具名 / 说明 / 参数列表、重复参数名校验、`FindParameter` / `GetRequiredParameterNames`） | 覆盖于 `EditorToolDefinitionsTests` |
| `Assets/Editor/Core/EditorToolDefinitions.cs` | Core | `UnityAiAssistant.Editor.Core` | 401 | W5-03：4 个编辑器工具定义（`create_object` / `rename_objects` / `set_property` / `add_component`）、`SetPropertyNames` 13 项枚举、`SystemPrompt`、`NamesText` / `Find`、`BuildToolsJson()` / `BuildToolsJson(pretty)` / `BuildToolsJsonFileContent()`、`EscapeJsonString` | 23（`EditorToolDefinitionsTests`） |
| `Assets/Editor/Core/ToolCall.cs` | Core | `UnityAiAssistant.Editor.Core` | 164 | W5-03：工具调用模型（`Id` / `Name` / `ArgumentsJson`）+ 内联 / 列表 / 名称文案、选择状态 / 日志 / 输出区摘要 / 请求日志 / 无 tool call / 空指令文案 | 17（`ToolCallTests`） |
| `Assets/Editor/Core/ToolArguments.cs` | Core | `UnityAiAssistant.Editor.Core` | 544 | W5-04：手写最小 JSON 解析（对象 / 数组 / 转义 / 数字 / 布尔）+ `TryGetScalarString`（标量转文本）/ `TryGetNumberArray`（固定长度、允许数字字符串）/ `FormatNumber` | 覆盖于 `ToolInvocationTests` |
| `Assets/Editor/Core/ToolInvocation.cs` | Core | `UnityAiAssistant.Editor.Core` | 204 | W5-04：4 个工具参数解析与校验（`ToolKind` + `TryParse`；未知工具 / 缺参 / 空值 / 类型错误 / `position` 三元组 / `property` 13 项枚举） | 25（`ToolInvocationTests`） |
| `Assets/Editor/Core/ToolExecutionResult.cs` | Core | `UnityAiAssistant.Editor.Core` | 128 | W5-04：一次工具调用结果（`Ok` / `Fail` / `Affected`）+ `ToToolMessageContent`（tool 消息 JSON）/ `FormatLine` ✓✗ / `FormatLog` / `FormatSummary` | 10（`ToolExecutionResultTests`） |
| `Assets/Editor/Core/ToolConversation.cs` | Core | `UnityAiAssistant.Editor.Core` | 153 | W5-04：多轮工具对话 messages（system / user / assistant(`tool_calls`) / tool）拼接与转义、`EffectiveCallId` 兜底、`ToMessagesJson(systemPromptOverride)`、`MessageCount` | 18（`ToolConversationTests`） |
| `Assets/Editor/Core/ToolAgentPrompt.cs` | Core | `UnityAiAssistant.Editor.Core` | 215 | W5-04：执行用 `SystemPrompt`（未完成继续调用、完成再总结）、`SummaryInstruction`、`MaxToolRounds = 3`、确认框标题 / 按钮 / `FormatConfirmMessage` 与全部状态 / 日志文案；W5-05：模糊 / 错误指令护栏、`FormatCompletedStatus/Log` 的 `failedCount` 失败计数 | 20（`ToolConversationTests`） |
| `Assets/Editor/Core/ToolExecutor.cs` | Core | `UnityAiAssistant.Editor.Core` | 678 | W5-04：本地工具执行器（唯一改场景入口）——`create_object` / `rename_objects` / `set_property` / `add_component`；每次调用一个 Undo 组；找不到对象 / 组件 / 预制体 / 标签或参数非法只报错不改场景；W5-05：失败 / 异常 `RevertAllDownToGroup` 回滚本次 Undo 组、`tag` 预校验 | 18（`ToolExecutorTests` 真实调用；纯逻辑在 `ToolInvocation` 等） |
| `Assets/Editor/Core/CodeBlockParser.cs` | Core | `UnityAiAssistant.Editor.Core` | 260 | 按 ` ``` ` 围栏切分文本 / 代码块、流式未闭合块、语言显示名、标题与统计文案（纯逻辑） | 18 |
| `Assets/Editor/UI/AIAssistantWindow.cs` | UI | `UnityAiAssistant.Editor.UI` | 2796 | 聊天窗口：输入、System Prompt / 附上选中脚本开关与状态提示、W6-01 顶部状态条（就绪 / 请求中…（操作）/ 出错：原因）与当前参数摘要（`OnEnable` / `OnFocus` 刷新）、审查输入区与「审查选中脚本」入口（W4-02 发起审查请求 + 解析 + 降级提示）、审查结果区（W4-03 可点击问题卡片 + 定位 / 复制；W4-05 导出报告 / 复制报告 / 复制问题清单）、「生成脚本」入口与脚本生成结果区（W5-01 类名 / 建议保存路径 / 五项检查 / 逐行代码预览 / 复制脚本 / 同名提醒；W5-02 保存确认 + 刷新编译）、工具调用区（W5-03「仅测试选择」只展示；W5-04「执行 AI 操作」确认后执行 + 结果回传 + 多轮直到总结；W5-05 失败计数）、发送/停止主按钮、流式输出区（代码块等宽逐行渲染 + 一键复制 + 底部提示）、窗口外层滚动与顶部说明折叠、W6-02 窗口底部「请求用量与费用估算」（`RecordRequestUsage` / `DrawUsageFooter`） | 29（纯逻辑） |
| `Assets/Editor/UI/AIAssistantSettingsWindow.cs` | UI | `UnityAiAssistant.Editor.UI` | 460 | 设置窗口：Key 状态与来源、临时 Key、保存/删除/迁移/路径；W6-01 请求参数区（温度滑块 / 最大 token / 超时 / 应用 / 恢复默认） | — |
| `Assets/Tests/Editor/LLMClientTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 548 | 请求体拼装（含 `stream:true`、system 消息、W5-03 `tools` + `tool_choice`、W5-04 `BuildMessagesRequestBody` 多轮 messages、W6-01 `temperature` 位置 / 格式 / 与 tools 顺序 / null 时旧请求体一致）、响应解析（含 `tool_calls` 单 / 多 / 残缺）、错误体提取、W6-01 `FormatRequestParamsLog` 与构造参数校验；W6-02 `WithDuration` 与 `WithAttempts` 保留耗时 | 42 |
| `Assets/Tests/Editor/LLMConfigTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 73 | 本地配置文件读取与校验 | 3 |
| `Assets/Tests/Editor/LLMErrorHandlingTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 181 | 状态码映射、中文提示、网络错误翻译、重试判定、构造参数 | 16 |
| `Assets/Tests/Editor/LLMConfigSecurityTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 266 | Key 优先级、保存/删除、掩码、`baseUrl` 协议、路径偏好 | 14 |
| `Assets/Tests/Editor/SseParserTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 226 | SSE 单块/跨块/跨行/汉字 UTF-8 跨块、`[DONE]`、usage、error 块、非法 JSON、CRLF | 12 |
| `Assets/Tests/Editor/SystemPromptTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 79 | Prompt 要素、三节标题顺序、`FindMissingSections` 完整 / 缺节 / 乱序 / 空值 | 6 |
| `Assets/Tests/Editor/AIAssistantWindowTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 313 | 主按钮状态机（5）、停止提示文案（2）、上下文打包日志 `FormatContextLog`（3）、复制日志 `FormatCopyLog`（2）、审查日志与提示文案（9）、输出区底部提示 `FormatOutputBottomMarker`（3，W5-02）、W6-01 顶部状态条 `FormatHeaderStatus` / `GetHeaderStatusMessageType`（5） | 29 |
| `Assets/Tests/Editor/ContextPackerTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 199 | 路径判断、token 估算、8,000 字符截断（恰好 / 超限 / 换行回退 / 换行过早）、空值、非法参数、message 拼接与截断提示、用量文案 | 24 |
| `Assets/Tests/Editor/CodeBlockParserTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 264 | 围栏分段、多代码块顺序、未闭合 / 空块、CRLF、缩进围栏、行内反引号、结束围栏带文字、语言显示名、标题与统计文案 | 18 |
| `Assets/Tests/Editor/ScriptReviewInputTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 237 | 换行归一化、行数口径、带行号文本（对齐 / 空行 / Tab）、`Prepare` 统计、预算边界、摘要 / 日志 / 预览文案 | 30 |
| `Assets/Tests/Editor/ReviewPromptTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 112 | 审查 Prompt 角色 / 六类审查项 / 四个 Schema 字段 / 不猜 / 行号规则 / `[]` / 条数上限 / 样例可被解析器解析、`BuildUserMessage` | 8 |
| `Assets/Tests/Editor/ReviewResultParserTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 454 | 正常数组 / 围栏 / 说明文字 / `[]` / 各类降级 / 缺字段丢弃 / 行号容错 / severity 别名 31 组 / 转义 / trim / 排序与计数 | 48 |
| `Assets/Tests/Editor/ReviewIssueLocatorTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 311 | 行号钳制（范围内 / 越界末行 / 0 与负数首行 / 空脚本 / 首末行边界）、位置 / 严重度标记 / 卡片文本 / 剪贴板文本 / 复制日志 / 定位状态与日志 / 失败日志 | 36 |
| `Assets/Tests/Editor/ReviewReportBuilderTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 401 | 时间戳文件名、报告全文精确比较、模型段省略、解析提示、排序、表格转义、越界 / 空行 / 缺原文、降级与 0 条返回空、紧凑清单、统计与导出 / 复制文案 | 28 |
| `Assets/Tests/Editor/ReviewReportWriterTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 137 | 双文件落盘与内容一致、UTF-8 无 BOM、固定名覆盖、时间戳文件保留、空报告 / 空目录 / 非法目录失败原因 | 5 |
| `Assets/Tests/Editor/ScriptGenerationPromptTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 134 | 生成 Prompt 角色 / 单文件单类 / using / `[MenuItem]` / 无占位符 / 确认框与 Undo / 真实 API 与不联网 / 只输出一个 csharp 代码块、`GeneratedFolder` / `CodeFence` / `MaxTokens`、`BuildUserMessage` | 12 |
| `Assets/Tests/Editor/GeneratedScriptParserTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 660 | 代码提取（围栏 / 别名 / 裸代码 / 多块）、类名（修饰符 / 泛型 / 非 public）、`BuildSavePath`、五项检查与占位符明细、各类失败原因、截断与大括号配平、全部文案（W5-02 同步「尚未保存 / 保存时会弹覆盖确认」） | 47 |
| `Assets/Tests/Editor/GeneratedScriptWriterTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 458 | W5-02：`InspectTarget` 合法与越界路径（绝对 / 盘符 / `..` / 子目录 / 非法文件名 / 前缀混淆 / 反斜杠归一）、`TrySave` 新建落盘 + 无 BOM + 末尾换行 + 自动建目录 / 覆盖保护 / 覆盖替换 / 失败分支、`BuildFileContent`、确认框 / 按钮 / 保存 / 取消 / 拒绝 / 失败文案 | 19 |
| `Assets/Tests/Editor/EditorToolDefinitionsTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 316 | W5-03：4 个工具顺序与 snake_case 名、`Find` / `NamesText` / `SystemPrompt`、每个工具的参数名 / 必填 / 类型、`position` 数组约束、`set_property` 13 项枚举、description 清晰度、紧凑 JSON 单行 4 个 function 与 `required` / 枚举值、缩进版格式、文件内容末尾单换行、`EscapeJsonString`、`tools.json` 与定义逐字符比对、构造与工厂参数校验 | 23 |
| `Assets/Tests/Editor/ToolCallTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 175 | W5-03：构造 null 归一、`FormatInline` / `FormatCallsInline` / `FormatNames`、空列表与空项占位、选择状态 / 日志 / 输出区摘要 / 请求日志、无 tool call 文案（含空 `finish_reason`）、空指令文案 | 17 |
| `Assets/Tests/Editor/ToolInvocationTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 299 | W5-04：4 个工具参数解析（`position` 数字字符串、布尔 / 数字转文本、trim、忽略多余参数、字符串转义）、null / 未知 / 空工具名、空参数 / 非法 JSON / 非对象 / 尾随内容、缺参 / 空文本 / null 值 / 类型不符、`position` 长度 / 非数组 / 元素非数字带下标、`property` 非法枚举、空组件名 | 25 |
| `Assets/Tests/Editor/ToolExecutionResultTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 138 | W5-04：`ToToolMessageContent`（带 / 不带 `affected`、失败 `ok:false` 无 `affected`、转义）、构造 null 归一、`FormatLine` 前缀、`FormatLog`、`FormatSummary`（计数 / 空 / null / 跳过 null 项） | 10 |
| `Assets/Tests/Editor/ToolConversationTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 262 | W5-04：system + user 顺序、空白 system 省略、assistant 消息与 `tool_calls` 数组（多调用保序、空 arguments → `{}`、null 调用占位）、tool 消息 id 与转义、`EffectiveCallId`、`ToMessagesJson` 替换 system、完整两轮角色顺序、`Quote` 转义、`SystemPrompt` 关键词、`FormatConfirmMessage`、状态与日志文案一致性；W5-05：模糊指令 Prompt 护栏、完成状态 / 日志带失败个数 | 20 |
| `Assets/Tests/Editor/ToolExecutorTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 408 | W5-05：在测试运行器临时场景真实调用 `ToolExecutor`——`rename_objects` / `set_property` / `add_component` / `create_object` 正常与失败路径、失败不改场景、`Undo.PerformUndo` 一次撤销整个调用、失败不留空 Undo 组 | 18 |
| `Assets/Tests/Editor/LLMRequestSettingsTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 202 | W6-01：温度 / 最大 token / 超时钳制与摘要文案、默认值与 `LLMClient` 常量一致、`EditorPrefs` 存取与越界钳制、`ResetToDefaults`、`CreateClient` 读取设置、设置 0.5 / 2048 / 60 → 客户端 → 两条请求体含 `"max_tokens":2048,"temperature":0.5}` + 日志首行摘要 | 11 |
| `Assets/Tests/Editor/RequestUsageLogTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 372 | W6-02：单价表（chat / reasoner / 未知 / 含前后缀 / 空）、`Estimate` 与负数钳制、`RequestUsageRecord.Create`（服务端 usage / 无 usage 粗估 / 失败记 0 / 空模型 / null 抛异常）、场景标签、`FormatDuration` / `FormatCost`、`FormatMetrics`（成功 / 重试 / 未知模型 / 粗估 / 失败）、`FormatSummary`（null 占位）、`FormatConsoleLog`（路径 / 写失败）、`BuildJsonLine` 字段 / 失败 / 转义 / 无密钥字段 | 26 |
| `Assets/Tests/Editor/RequestUsageWriterTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 171 | W6-02：`ResolveLogPath`（正常 / 空）、`TryAppend` 建目录落盘 / 追加两条保序 / UTF-8 无 BOM / 文件无密钥字段 / 空记录与空路径失败 / 目录被占时返回失败不抛异常 | 9 |
| `Assets/Scripts/Test/BadExample.cs` | 测试素材 | `UnityAiAssistant.Test` | 26 | W4-01/W4-04 代码审查评测用埋雷脚本（4 雷：`public float moveSpeed` L8、`_target` 未判空 L14、每帧 `new List` L16、每帧 `GetComponent` L19；W4-04 已去掉答案注释；运行时程序集，不进入 Editor 测试） | — |
| `tools.json`（仓库根） | 数据文件 | — | 114 | W5-03：4 个工具 Schema 的缩进版导出（由 `EditorToolDefinitions.BuildToolsJsonFileContent()` 生成，5,416 字节 / 4,026 字符；`EditorToolDefinitionsTests` 逐字符比对防漂移） | 覆盖于 `EditorToolDefinitionsTests` |
| `docs/practice/w1-05-ask.ps1` / `.sh` | 练习脚本 | — | — | W1-05 手动 curl 测试（不参与 Unity 编译） | — |
| `docs/practice/W1-04-review-sample.cs` | 练习素材 | — | — | W1-04 审查练习用坏代码（不参与编译） | — |

> 行数为 2027-01-01 统计；脚本改动后可在更新本文档时顺手更新数字（或删掉行数列，避免过期）。

### 7.2 `LLMClient.cs`（核心请求客户端）

- **位置 / 命名空间**：`Assets/Editor/Core/LLMClient.cs`，`UnityAiAssistant.Editor.Core`
- **类**：`public sealed class LLMClient`
- **职责**：一条用户消息 → 一次或多次 HTTP 尝试（普通 JSON 或流式 SSE）→ 统一的 `LLMResult`。对外承诺：除 `prompt` 为空抛 `ArgumentException` 外，网络/HTTP/解析/发送异常**不向外抛**，都转为 `LLMResult`。
- **依赖**：`UnityEngine`、`UnityEngine.Networking`、`System.Threading`、`System.Threading.Tasks`、`System.Collections.Generic`、`System.Text`（`StringBuilder`）、同层 `SseDownloadHandler` / `SseParser`；不依赖 UI 与配置文件读写（构造时接收 `LLMConfig`）。

**常量与构造**：

| 成员 | 值 / 说明 |
|---|---|
| `DefaultMaxTokens` | `1024` |
| `DefaultTimeoutSeconds` | `30` |
| `DefaultMaxRetries` | `2`（总尝试 3 次） |
| `DefaultRetryBaseDelayMilliseconds` | `1000`（退避基数） |
| `TimeoutSeconds` / `MaxRetries` | 只读属性，便于窗口与测试读取 |
| `Temperature` / `DefaultRequestMaxTokens` | W6-01：只读属性——请求体里的 `temperature`（`double?`，null 表示不带该字段）与调用方未显式指定 `maxTokens` 时使用的默认值（属性名与常量 `DefaultMaxTokens` 区分，避免重名） |
| 构造函数 | `LLMClient(LLMConfig config, int timeoutSeconds = 30, int maxRetries = 2, int retryBaseDelayMilliseconds = 1000, double? temperature = null, int defaultMaxTokens = DefaultMaxTokens)`；`config` 为 null、超时 ≤ 0、重试 < 0、间隔 < 0、温度越界（含 NaN）、`defaultMaxTokens` ≤ 0 抛参数异常 |

**方法**：

| 方法 | 可见性 | 说明 |
|---|---|---|
| `SendChatAsync(string prompt, CancellationToken, string systemPrompt = null, string toolsJson = null)` | public async | 主入口（非流式）：参数/配置/预取消检查 → 拼请求体（可带 system；W5-03 可带 `toolsJson`）→ 打日志 → 重试循环 → 返回带 `Attempts` 的 `LLMResult`（含 `ToolCalls`）；W6-02：`Stopwatch` 测量总耗时写入 `DurationMilliseconds` |
| `SendChatWithMessagesAsync(string messagesJson, CancellationToken, string toolsJson = null, int maxTokens = 0)` | public async | W5-04：用完整 messages JSON 数组（`ToolConversation.ToMessagesJson()` 生成）发起非流式请求；`messagesJson` 空抛 `ArgumentException`、`maxTokens < 0` 抛 `ArgumentOutOfRangeException`；W6-01：`maxTokens == 0`（默认）时用客户端的 `_defaultMaxTokens`；`toolsJson` 传入时继续附带工具定义，null / 空白时不发 tools（强制总结轮）；请求日志 `POST {url}（多轮消息，temperature=…，max_tokens=…，超时=…s，已附带工具定义（N 字符）| ，不带 tools（总结轮））`；重试 / 取消 / 解析与 `SendChatAsync` 共用 `SendRequestWithRetryAsync`；W6-02：`Stopwatch` 测量总耗时写入 `DurationMilliseconds` |
| `SendRequestWithRetryAsync(url, requestJson, token)` | private async | W5-04：`SendChatAsync` 与 `SendChatWithMessagesAsync` 共用的重试循环（按 `IsRetryable` 退避、取消即返回 `Cancelled`、失败不抛异常） |
| `SendChatStreamAsync(string prompt, Action<string> onDelta, CancellationToken, string systemPrompt = null, int maxTokens = 0)` | public async | W3-01 流式主入口：`stream:true` 请求体（W3-03 可带 system；W5-01 可传 `maxTokens`，W6-01 起默认 0 = 用客户端 `_defaultMaxTokens`，< 0 抛 `ArgumentOutOfRangeException`）；包装 `onDelta` 记录 `anyDeltaDelivered`；重试循环（**已输出过内容后不再重试**）；返回最终 `LLMResult`（`Content` 为完整文本，`FinishReason` 回填自 SSE `finish_reason`）；请求日志第一行含 `FormatRequestParamsLog`，成功日志标注 `finish_reason=…`；W6-02：`Stopwatch` 测量总耗时（含重试）写入 `DurationMilliseconds`，重试循环在 `SendChatStreamWithRetryAsync` |
| `SendChatStreamWithRetryAsync(url, requestJson, onDelta, token)` | private async | W6-02：从 `SendChatStreamAsync` 抽出的流式重试循环（仅尚未输出任何内容前失败才重试；已输出后直接返回失败），让外层公开入口只统计一次耗时；请求体 / 解析 / 错误分类未改 |
| `SendStreamOnceAsync(url, json, onDelta, token)` | private async | 单次流式请求：`SseDownloadHandler` + `timeout = 0`；逐帧 `DispatchStreamEvents` → 检测新字节 → 取消 / 空闲超时 → `Abort()` / `await Task.Yield()`；取消时 `Abort()` 后打取消日志；最后 `HandleStreamResponse` |
| `DispatchStreamEvents(handler, onDelta, content, ref deltaCount)` | private static | 取出队列事件；把同帧多个 `Delta` 合并成一次 `onDelta`，同时累加 `content` 与 `deltaCount` |
| `FormatStreamCancelLog(deltaCount, contentLength, elapsedSeconds)` | private static | W3-02：流式取消日志（已收增量块 / 字符数 / 是否已中止 / 发起后耗时） |
| `HandleStreamResponse(request, handler, content, deltaCount)` | private | `Success`：接口 error → `ServerError`、非法 JSON → `ParseError`、完成（`IsDone` 或 `FinishReason`）→ 成功、有内容未完成 → `ParseError`、无内容未完成 → `NetworkError`；`ProtocolError` 与网络错误复用普通分类 |
| `SendOnceAsync(url, json, token)` | private async | 单次请求（非流式）：`redirectLimit = 0`；`timeout = _timeoutSeconds`；逐帧 `while (!operation.isDone)` 检查取消与 Stopwatch 超时；超时/取消时在主线程 `Abort()`；否则 `HandleResponse` |
| `HandleResponse(UnityWebRequest)` | private | `Success` → `ParseResponse`；`ProtocolError` → 状态码分类 + 错误体提取 + 中文提示；其余 → 网络错误分类与翻译 |
| `ClassifyHttpStatus(long)` | internal static | 401→`AuthError`、402→`InsufficientBalance`、429→`RateLimited`、5xx→`ServerError`、其余→`HttpError` |
| `BuildHttpErrorMessage(long, string)` | internal static | 生成中文提示并追加 `接口返回：{error.message}`；3xx 提示不要自动跟随重定向 |
| `ContainsTimeoutKeyword(string)` | private static | 判断小写文本是否含 `timeout` / `timed out` / `time out`（分类与文案共用） |
| `ClassifyNetworkError(string)` | internal static | 含超时关键字 → `Timeout`，否则 `NetworkError` |
| `BuildNetworkErrorMessage(string, int)` | internal static | 按关键字翻译中文提示，末尾保留 `（原始错误：...）` |
| `BuildRequestBody(model, prompt, maxTokens)` / `(model, prompt, maxTokens, stream)` / `(model, prompt, maxTokens, stream, systemPrompt)` / `(model, prompt, maxTokens, stream, systemPrompt, toolsJson, double? temperature = null)` | internal static | `JsonUtility.ToJson` 生成 `model` / `messages` / `stream`（默认 false）/ `max_tokens`；W3-03：`systemPrompt` 非空白时 `messages = [system, user]`，空白时只发 user（与旧请求体一致）；W5-03：`toolsJson` 非空白时在闭合括号前拼 `,"tools":<toolsJson>,"tool_choice":"auto"}`，空白时与旧版逐字节一致；W6-01：`temperature` 有值时在 `max_tokens` 之后 / `tools` 之前拼 `,"temperature":0.5`，null 时逐字节不变 |
| `BuildMessagesRequestBody(model, messagesJson, maxTokens, toolsJson, double? temperature = null)` | internal static | W5-04：`{"model":"…","messages":<messagesJson>,"stream":false,"max_tokens":N[,"temperature":…][,"tools":<toolsJson>,"tool_choice":"auto"]}`（字符串拼接，字段顺序与旧请求体一致；`messagesJson` 原样保留，`model` 名经 `EscapeJsonString` 转义）；W6-01：temperature 在 `max_tokens` 之后、`tools` 之前，null 时不带该字段 |
| `FormatTemperature(double)` | internal static | W6-01：JSON / 日志里的温度数字格式——不变文化 + 最多两位小数（`0.7` → `"0.7"`、`1.0` → `"1"`、`0.35` → `"0.35"`） |
| `FormatRequestParamsLog(double? temperature, int maxTokens, int timeoutSeconds)` | internal static | W6-01：请求日志第一行的生效参数摘要 `temperature=0.5，max_tokens=2048，超时=60s`（温度 null → `temperature=未设置`）；三条请求日志共用 |
| `DescribeSystemPrompt(string)` | private static | 请求日志里标注「已使用 System Prompt N 字符 / 未使用 System Prompt」 |
| `BuildRequest(url, apiKey, requestJson, downloadHandler = null)` | private static | POST + 原始字节上传 + 下载处理器（默认 `DownloadHandlerBuffer`，流式传 `SseDownloadHandler`）+ `Content-Type` + `Authorization: Bearer` + `redirectLimit = 0` |
| `ParseResponse(string)` | internal static | 空体/非法 JSON/缺 `choices[0].message` → `ParseError`；否则取 content、usage、`finish_reason` 与 `tool_calls`（W5-03 经 `MapToolCalls` 映射为 `ToolCall[]`，跳过残缺项） |
| `MapToolCalls(ToolCallDto[])` | private static | W5-03：把响应 `tool_calls` 映射为 `ToolCall[]`；null / 空返回空数组；跳过 null / 缺 `function` / 空工具名的项 |
| `TryExtractErrorMessage(string)` | internal static | 解析 `{"error":{"message":"..."}}`；非 JSON 返回 null |

**内部 DTO**（`[Serializable] private sealed class`，字段名必须与接口 JSON 一致，故不用 `_camelCase`）：

- `ChatMessage { role, content }`（**只用于请求**，保持与旧版 JSON 逐字节一致，不要加字段）
- `ResponseMessage { role, content, tool_calls }`（W5-03：**只用于响应**，与请求 DTO 分开，避免请求体多出 `tool_calls: null`）
- `ToolCallDto { id, type, function }` → `ToolCallFunctionDto { name, arguments }`（W5-03：`arguments` 是 JSON 字符串）
- `ChatRequestBody { model, messages[], stream, max_tokens }`（`tools` / `tool_choice` 由 `BuildRequestBody` 字符串拼接，不放进 DTO）
- `ChatResponse { choices[], usage }` → `Choice { message(ResponseMessage), finish_reason }`
- `Usage { prompt_tokens, completion_tokens, total_tokens }`
- `ErrorResponse { error }` → `ErrorDetail { message, type, code }`

**维护注意**：

- 日志前缀 `[LLMClient]`；会打印请求体（不含 Key）与结果；**永远不要打印 `Authorization` 头**。
- 新增错误类型时同步：`LLMResult.ErrorKind`、`LLMResult.IsRetryable`、`ClassifyHttpStatus` / `BuildHttpErrorMessage` 或网络分支、测试、本表格。
- 流式（W3-01）：`SendChatStreamAsync` 的 `onDelta` **只在主线程**调用（逐帧 `Task.Yield` 后分发），不要在窗口回调里做重活，直接追加文本即可。
- 取消（W3-02）：`Abort()` 必须在主线程调用（逐帧循环里检查 token 后执行），不要在 `CancellationToken.Register` 回调里直接 `Abort()`；取消日志统一走 `FormatStreamCancelLog`。
- 流式下 `request.timeout = 0`，超时全靠逐帧循环的「空闲超时」；改超时逻辑时同时看 `SendStreamOnceAsync` 与 `SendOnceAsync`。
- 流式失败重试只在 `anyDeltaDelivered == false` 时发生；新增状态时保持该条件，避免半截回答重复。
- `SendWebRequest()` 后不要用阻塞式 `while (!isDone)`，必须 `await Task.Yield()` 让出主线程。
- system 消息（W3-03）：只允许 0 或 1 条且必须在 user 之前；`systemPrompt` 为 null / 空白时必须与旧请求体完全一致（测试锁定），改 `BuildRequestBody` 字段顺序时同步 `LLMClientTests` 的精确 JSON 断言。
- `max_tokens` 与 `finish_reason`（W5-01）：默认 `DefaultMaxTokens = 1024` 不变（问答 / 审查仍走默认）；只有生成脚本请求传 `ScriptGenerationPrompt.MaxTokens = 4096`。流式与非流式的 `LLMResult.Success` 都必须回填 `finish_reason`（流式取 `SseParser` 收集的最后一个 `finish_reason`，非流式取 `choices[0].finish_reason`）；`WithAttempts` 复制时要保留 `FinishReason`；窗口据 `finish_reason == "length"` 判定截断。
- `tools` 与 `tool_calls`（W5-03）：`toolsJson` 只加在非流式 `SendChatAsync`（流式 `SendChatStreamAsync` 暂不支持 `tool_calls` 增量）；`BuildRequestBody` 空白 tools 必须与旧请求体逐字节一致（测试锁定），改字段拼接顺序时同步 `LLMClientTests` 的精确断言；请求 DTO（`ChatMessage`）与响应 DTO（`ResponseMessage`）不要合并，否则请求体会多出 `tool_calls: null`；Tool Calling 响应 `content` 为空、`finish_reason = "tool_calls"` 也是成功，成功判定不能依赖 `content` 非空；`arguments` 是 JSON 字符串，W5-04 解析参数时需二次解析。
- 多轮工具对话（W5-04）：`SendChatWithMessagesAsync` 的 `messagesJson` 由 `ToolConversation.ToMessagesJson()` 生成，**不要在 `LLMClient` 里再解析或重排 messages**（顺序与 `tool_call_id` 配对是 `ToolConversation` 的职责）；`toolsJson` 传 null / 空白用于「强制总结轮」——此时请求体不带 `tools` 与 `tool_choice`；`SendChatAsync` 与 `SendChatWithMessagesAsync` 共用 `SendRequestWithRetryAsync`，改重试 / 取消 / 超时逻辑只改这一处；`BuildMessagesRequestBody` 字段顺序与旧请求体一致（`model` / `messages` / `stream` / `max_tokens` / 可选 `temperature` / 可选 `tools` / `tool_choice`），改顺序时同步 `LLMClientTests.BuildMessagesRequestBody_*` 精确断言。
- 请求参数（W6-01）：`temperature` 走 `BuildRequestBody` / `BuildMessagesRequestBody` 的可选参数追加，**不进 `ChatRequestBody` DTO**（否则 `JsonUtility` 会输出 `"temperature":0` 破坏「null 时旧请求体逐字节一致」）；温度数字必须用 `FormatTemperature`（不变文化），不要用字符串插值直接拼 `double`；`maxTokens` 默认值 0 表示「用客户端 `_defaultMaxTokens`」（`_defaultMaxTokens` 由 `LLMRequestSettings.CreateClient` 从设置传入），不要再把默认值写回 `DefaultMaxTokens` 字面量；三条请求日志第一行必须保留 `FormatRequestParamsLog`（验收靠首行就能读到生效参数，不用展开长请求体）。
- 请求耗时与用量（W6-02）：耗时只在公开 `Send*` 入口用 `Stopwatch` 测一次（`WithDuration`），**不要**在重试循环内部测，也不要改回在 `SendRequestWithRetryAsync` 里算（流式重试循环已抽到 `SendChatStreamWithRetryAsync`）；`WithAttempts` 必须保留 `DurationMilliseconds`（测试锁定）；用量记录 / 摘要 / 日志全部只读统计字段，**任何时候不要把 `Authorization` / API Key 传进 `RequestUsageRecord` 或日志**；日志文件写 `{项目根}/Logs/ai-assistant-requests.jsonl`（已 gitignore，不要移进仓库目录）。

### 7.3 `LLMConfig.cs`（配置与 Key 安全）

- **位置 / 命名空间**：`Assets/Editor/Core/LLMConfig.cs`，`UnityAiAssistant.Editor.Core`
- **类**：`public sealed class LLMConfig`（私有构造函数，只通过静态工厂创建）
- **职责**：选配置文件、按优先级取 Key、校验地址、读写 JSON 配置、掩码展示、管理 EditorPrefs 路径偏好。
- **依赖**：`UnityEngine`（`Application`、`JsonUtility`）、`UnityEditor`（`EditorPrefs`）、`System.IO`。

**常量**：

| 常量 | 值 |
|---|---|
| `DefaultProvider` | `deepseek` |
| `DefaultBaseUrl` | `https://api.deepseek.com` |
| `DefaultModel` | `deepseek-chat` |
| `EnvVarName` | `DEEPSEEK_API_KEY` |
| `ConfigPathPrefKey` | `UnityAiAssistant.ConfigPath` |
| `DefaultConfigFolderName` / `DefaultConfigFileName` | `UnityAiAssistant` / `ai-assistant.json` |
| 旧版相对路径（私有） | `UserSettings/ai-assistant.local.json` |

**枚举 `KeySource`**：`None`、`EnvironmentVariable`、`SessionOverride`、`LocalFile`。

**实例属性**：`Provider`、`BaseUrl`、`Model`、`ApiKey`、`ApiKeySource`、`SourcePath`、`ValidationError`（无效原因，有效时为 null）、`IsValid`、`ChatCompletionsUrl`（`{BaseUrl.TrimEnd('/')}/chat/completions`）。

**静态 API**：

| 分组 | 方法 / 属性 | 说明 |
|---|---|---|
| 会话 Key | `SessionApiKey`、`SetSessionApiKey`、`ClearSessionApiKey` | 仅内存；空或空白等价清除/空串 |
| 路径 | `GetProjectRoot` | `Application.dataPath` 的上一级 |
| 路径 | `GetDefaultConfigPath` | `%APPDATA%\UnityAiAssistant\ai-assistant.json`；无 APPDATA 时回退 `<项目根>/UserSettings/ai-assistant.json` |
| 路径 | `GetLegacyConfigPath` | `<项目根>/UserSettings/ai-assistant.local.json` |
| 路径 | `GetConfiguredConfigPath` | EditorPrefs 有覆盖用覆盖，否则默认路径 |
| 路径 | `SetConfiguredConfigPath` | 非空写 EditorPrefs，空白删除键（恢复默认） |
| 读取 | `Load` | 主路径存在则读主路径，否则旧路径存在读旧路径，否则按主路径走「缺文件」分支；叠加环境变量与会话 Key |
| 读取 | `LoadFromFile(path)` | 纯文件读取（不叠加 env / session），供迁移与测试 |
| 读取 | `LoadFrom(path, envKey, sessionKey, sourcePath)`（internal） | 核心解析；便于测试注入来源 |
| 校验 | `ValidateBaseUrl(baseUrl)`（internal） | 必须能构造绝对 Uri 且 scheme 为 http/https；否则返回中文原因，通过返回 null |
| 写入 | `SaveToLocalConfig(baseUrl, model, apiKey)` | 写到当前生效路径（`GetConfiguredConfigPath`） |
| 写入 | `SaveToFile(path, baseUrl, model, apiKey)` | 参数/地址校验 → 建目录 → 写 UTF-8 无 BOM JSON（`provider=deepseek`）→ 返回路径 |
| 删除 | `DeleteLocalConfig(path)` | 存在则删并返回 true，否则 false |
| 展示 | `MaskApiKey(apiKey)` | 空 →「未配置」；长度 ≤ 4 →「****」；否则「**** + 后 4 位」 |

**配置文件格式**（示例中 Key 为占位）：

```json
{
    "provider": "deepseek",
    "baseUrl": "https://api.deepseek.com",
    "model": "deepseek-chat",
    "apiKey": "<你的 API Key>"
}
```

**维护注意**：

- `LocalConfig` 字段名必须与文件键名一致（`JsonUtility` 按字段名序列化）。
- 新增配置字段时同步：`LocalConfig`、`SaveToFile`、页面输入框、测试、§8.1 字段表。
- 改错误文案（尤其 401、域名、未配置提示）后必须全量跑测试（已有测试断言文案）。

### 7.4 `LLMResult.cs`（结果模型）

- **位置 / 命名空间**：`Assets/Editor/Core/LLMResult.cs`，`UnityAiAssistant.Editor.Core`
- **类**：`public sealed class LLMResult`（私有构造，只读属性）
- **职责**：一次聊天调用的不可变结果对象；不进行任何 I/O。

**`ErrorKind` 枚举**：`None`、`ConfigError`、`NetworkError`、`Timeout`、`HttpError`、`AuthError`、`InsufficientBalance`、`RateLimited`、`ServerError`、`ParseError`、`Cancelled`。

**属性**：`IsSuccess`、`Kind`、`Content`、`ErrorMessage`、`StatusCode`、`RawBody`、`FinishReason`（W5-01：`stop` / `length` 等；失败时为空串）、`ToolCalls`（W5-03：`IReadOnlyList<ToolCall>`，模型返回的工具调用，未返回为空集合、永不为 null）、`HasToolCalls`（`ToolCalls.Count > 0`）、`PromptTokens`、`CompletionTokens`、`TotalTokens`、`Attempts`、`DurationMilliseconds`（W6-02：`Send*` 总耗时毫秒，含重试与退避；未测量为 0）。

**方法**：

| 方法 | 说明 |
|---|---|
| `Success(content, promptTokens, completionTokens, totalTokens, rawBody, attempts = 1, finishReason = null, toolCalls = null)` | 工厂：成功结果（`FinishReason` 空则存空串；W5-03 `toolCalls` 为 null 时存空数组） |
| `Failure(kind, errorMessage, statusCode = 0, rawBody = null, attempts = 1)` | 工厂：失败结果（`ErrorMessage` 空则填「未知错误」；`ToolCalls` 为空数组） |
| `IsRetryable(ErrorKind)` | 仅 `Timeout`、`NetworkError`、`RateLimited`、`ServerError` 返回 true |
| `WithAttempts(int)`（internal） | 复制一份并更新 `Attempts`，保持对象对外只读（保留 `FinishReason`、`ToolCalls` 与 `DurationMilliseconds`（W6-02）） |
| `WithDuration(long)`（internal，W6-02） | 复制一份并更新 `DurationMilliseconds`（负数按 0），其余字段不变 |

**维护注意**：新增 `ErrorKind` 时同步 `IsRetryable` 与 `LLMClient` 的分类 / 文案 / 测试。

### 7.5 `AIAssistantWindow.cs`（聊天窗口）

- **位置 / 命名空间**：`Assets/Editor/UI/AIAssistantWindow.cs`，`UnityAiAssistant.Editor.UI`
- **类**：`public class AIAssistantWindow : EditorWindow`
- **入口**：`[MenuItem("Window/AI 助手")]` → `Open()`（`minSize = 440 × 640`，W4-01 调高给审查输入区、W4-03 再调高给审查结果列表、W4-05 给导出按钮行留高度、W5-01 给脚本生成结果区与代码预览留高度）；W4-01 新增菜单 `[MenuItem("Tools/AI 助手/审查选中脚本")]` → `ReviewSelectedScriptFromMenu()`（打开窗口并对当前选中 `.cs` 发起审查请求）

**字段**：

| 字段 | 类型 | 用途 |
|---|---|---|
| `_inputText` | `string` | 用户输入的问题 |
| `_outputText` | `string` | 追加式输出记录 |
| `_outputScroll` | `Vector2` | 输出区滚动位置 |
| `_isSending` | `bool` | 是否正在请求（驱动主按钮切换 / 「清空」禁用） |
| `_stopRequested` | `bool` | W3-02：用户是否已点击「停止」、等待请求真正结束（驱动「正在停止…」禁用态） |
| `_requestCts` | `CancellationTokenSource` | 当前请求的取消源 |
| `_stopStopwatch` | `Stopwatch` | W3-02：「点击停止 → 请求结束」计时，仅用于 Console 验收日志 |
| `_useSystemPrompt` | `bool` | W3-03：是否带 `SystemPrompt.Default` 发送（默认 true；`OnEnable` 从 `EditorPrefs` 读，切换时写回，请求中禁用） |
| `_attachSelectedScript` | `bool` | W3-04：是否把选中的 `.cs` 脚本打包到问题前（默认 true；`EditorPrefs` 键 `UnityAiAssistant.AttachSelectedScript`；请求中禁用） |
| `_selectedScript` | `ContextPacker.PackedScript` | W3-04：当前选中脚本的打包缓存（随 `Selection.selectionChanged` 刷新，只用于窗口展示；发送时重新读盘） |
| `_selectionError` | `string` | W3-04：选不中可用脚本时的中文原因（显示在窗口黄色提示里） |
| `_reviewInput` | `ScriptReviewInput.ReviewInput` | W4-01：最新准备的审查输入（选中脚本全文 + 带行号文本 + 行数 / 字符统计）；选不中时为 null |
| `_reviewError` | `string` | W4-01：准备审查输入失败的中文原因（未选中 / 场景对象 / 文件夹 / 非 `.cs` / 读取失败） |
| `_showReviewPreview` | `bool` | W4-01：「预览带行号文本（前 10 行）」折叠状态（默认收起） |
| `_lastReviewResult` | `CodeReviewResult` | W4-02：最近一次审查的解析结果（成功为结构化问题列表，失败为降级纯文本；供 W4-03 列表 UI 与点击定位使用）；`Clear()` 清空 |
| `_lastReviewedInput` | `ScriptReviewInput.ReviewInput` | W4-02：最近一次审查对应的输入快照（脚本路径 / 总行数），与 `_lastReviewResult` 配对，W4-03 定位 / 复制以它为准（不随当前选中变化）；`Clear()` 清空 |
| `_sortedReviewIssues` | `List<ReviewIssue>` | W4-03：按严重度 → 行号排好序的问题列表缓存（审查成功时 `GetSortedIssues()` 算一次，`OnGUI` 直接遍历不重复分配）；`ResetReviewResultState()` 重置 |
| `_reviewIssueScroll` | `Vector2` | W4-03：问题列表滚动位置（新审查 / `Clear()` 回顶） |
| `_lastLocateStatus` | `string` | W4-03：最近一次「定位」的结果提示（显示在问题列表下方）；`ResetReviewResultState()` 清空 |
| `_isReviewing` | `bool` | W4-03：审查请求进行中（结果区据此显示「正在审查…」而非「尚无审查结果」）；`ReviewSelectedScriptAsync` 的 `finally` 复位 |
| `_copiedIssueIndex` | `int` | W4-03：刚点「复制」的问题在排序后列表中的下标（0 起；-1 表示无），用于按钮短暂显示「已复制 ✓」 |
| `_copiedIssueFlashUntil` | `double` | W4-03：问题「已复制 ✓」提示截止时间（`EditorApplication.timeSinceStartup` 秒；1.5 秒） |
| `_issueCardStyle` | `GUIStyle` | W4-03：问题卡片按钮样式（首次绘制时基于 `GUI.skin.button` 创建并缓存；`wordWrap`、`richText = false`、`UpperLeft`、字号 12） |
| `_lastReviewModel` | `string` | W4-05：最近一次审查使用的模型名（来自本次请求配置，写进报告元信息）；`ResetReviewResultState()` 清空 |
| `_lastReviewExportStatus` | `string` | W4-05：最近一次导出 / 复制的结果提示（显示在导出按钮行下方）；`ResetReviewResultState()` 清空 |
| `_copiedExportKind` | `int` | W4-05：刚点击的导出类按钮（`CopiedExportNone = 0` / `CopiedExportReport = 1` / `CopiedExportIssueList = 2`），用于按钮短暂显示「已复制 ✓」 |
| `_copiedExportFlashUntil` | `double` | W4-05：导出类「已复制 ✓」提示截止时间（`EditorApplication.timeSinceStartup` 秒；1.5 秒） |
| `_lastGeneratedScript` | `GeneratedScriptResult` | W5-01：最近一次「生成脚本」的解析结果（成功含代码 / 类名 / 建议保存路径 / 检查项；失败保留原因与原始回复）；`ResetGeneratedScriptState()` 清空 |
| `_isGenerating` | `bool` | W5-01：脚本生成请求进行中（结果区据此显示「正在生成脚本…」而非「尚无生成结果」）；`GenerateScriptAsync` 的 `finally` 复位 |
| `_generatedCodeScroll` | `Vector2` | W5-01：生成代码预览的滚动位置（新一次生成 / 清空回顶） |
| `_lastGenerateStatus` | `string` | W5-01：脚本生成区的状态提示（复制成功 / 输入为空 / 配置失效等） |
| `_copiedGeneratedScript` | `bool` | W5-01：刚点击「复制脚本」后按钮短暂显示「已复制 ✓」的标记 |
| `_copiedGeneratedFlashUntil` | `double` | W5-01：脚本「已复制 ✓」提示截止时间（`EditorApplication.timeSinceStartup` 秒；1.5 秒） |
| `_windowScroll` | `Vector2` | W5-02 修正：窗口整体纵向滚动位置（各区块总高度超过窗口时可滚动查看底部「输出」区，避免输出区被压扁） |
| `_showHeaderHelp` | `bool` | W5-02 修正：顶部使用说明是否展开（默认 false 收起，只显示一行流程提示，避免长说明把「脚本生成」区与保存按钮挤出可见范围） |
| `_lastToolCalls` | `List<ToolCall>` | W5-03 / W5-04：最近一轮模型返回的 tool call 列表（W5-04 起与 `_lastToolResults` 一一对应）；`ResetToolCallState()` 重置 |
| `_lastToolResults` | `List<ToolExecutionResult>` | W5-04：最近一轮工具调用的执行结果（与 `_lastToolCalls` 一一对应；「仅测试选择」时为空）；`ResetToolCallState()` 重置 |
| `_lastToolCallStatus` | `string` | W5-03 / W5-04：工具区的状态提示（空指令 / 等待确认 / 执行完成 / 失败 / 已取消等） |
| `_isSelectingTool` | `bool` | W5-03：「仅测试选择」请求进行中（结果区显示「（正在请求模型选择工具…）」）；`SelectToolAsync` 的 `finally` 复位 |
| `_isRunningToolAgent` | `bool` | W5-04：是否正在执行 AI 操作（请求 → 确认 → 执行 → 回传结果 → 总结；结果区显示「（正在执行 AI 操作：请求 → 确认 → 执行 → 回传结果…）」）；`RunToolAgentAsync` 的 `finally` 复位 |
| `_headerStatusKind` | `HeaderStatusKind` | W6-01：窗口顶部状态条当前状态（`Ready` / `Busy` / `Error`，默认 `Ready`），由五条请求链路开始 / 结束 / 失败时切换 |
| `_headerStatusDetail` | `string` | W6-01：状态条附加说明（`Busy` 时为操作名「发送 / 审查 / 生成脚本 / 工具选择 / AI 操作」；`Error` 时为失败原因） |
| `_headerConfigSummary` | `string` | W6-01：顶部参数摘要行（模型 · 温度 · 最大 token · 超时）；只在 `OnEnable` / `OnFocus` 由 `RefreshHeaderSummary()` 刷新，避免 `OnGUI` 每帧读配置 / 文件 |
| `_lastUsageSummary` | `string` | W6-02：最近一次请求的用量摘要（`RequestUsageLog.FormatSummary`），显示在窗口底部「请求用量与费用估算」区；空串表示尚无请求 |
| `_outputSegments` | `List<CodeBlockParser.OutputSegment>` | W3-05：输出区分段缓存（普通文本段 / 代码块段）；`OnEnable`、每次 `AppendOutput` 后重新 `Parse`，`Clear` 清空 |
| `_codeStyle` | `GUIStyle` | W3-05：等宽代码样式（首次绘制时创建并缓存；字号 12、`wordWrap = true`、`richText = false`、按深浅主题设文字色） |
| `_monospaceFont`（static） | `Font` | W3-05：进程级缓存的系统等宽字体（Consolas / Cascadia Mono / Menlo / Monaco / DejaVu Sans Mono / Courier New） |
| `_copiedCodeIndex` | `int` | W3-05：刚点击「复制代码」的代码块编号（1 起；-1 表示无），用于按钮短暂显示「已复制 ✓」 |
| `_copiedFlashUntil` | `double` | W3-05：「已复制 ✓」提示的截止时间（`EditorApplication.timeSinceStartup` 秒；1.5 秒） |

**内部类型**（W3-02，供纯逻辑单测）：

| 类型 | 说明 |
|---|---|
| `PrimaryButtonAction`（enum） | 主按钮点击动作：`None` / `Send` / `Stop` |
| `PrimaryButtonState`（readonly struct） | 主按钮显示状态：`Label`、`Enabled`、`Action` |
| `HeaderStatusKind`（enum，W6-01） | 顶部状态条：`Ready` / `Busy` / `Error` |

**方法**：

| 方法 | 说明 |
|---|---|
| `Open()` | 菜单入口 `Window/AI 助手`，调用 `OpenWindow()` 打开/聚焦窗口并设最小尺寸 |
| `OpenWindow()` | W4-01：internal static，`GetWindow<AIAssistantWindow>` + 设 `minSize = 440 × 460`（W4-03 调至 440 × 540，W4-05 调至 440 × 580，W5-01 调至 440 × 640）+ `Show()` 并返回窗口实例（`Open` 与 `ReviewSelectedScriptFromMenu` 共用） |
| `ReviewSelectedScriptFromMenu()` | W4-01 起：菜单 `Tools/AI 助手/审查选中脚本` 入口；W4-02 起为 `OpenWindow().ReviewSelectedScript()`（打开窗口并发起审查请求） |
| `OnEnable()` | 读取 `EditorPrefs` 的 `UnityAiAssistant.UseSystemPrompt`（W3-03）与 `UnityAiAssistant.AttachSelectedScript`（W3-04，默认 true）；订阅 `Selection.selectionChanged` 并调用 `RefreshSelectedScript()`（含 W4-01 审查输入）；W3-05 重新 `CodeBlockParser.Parse(_outputText)` 填充 `_outputSegments` 并订阅 `EditorApplication.update`；W6-01 末尾调用 `RefreshHeaderSummary()` |
| `OnFocus()` / `RefreshHeaderSummary()` | W6-01：窗口重新获得焦点时刷新顶部参数摘要（`LLMConfig.Load()` + `LLMRequestSettings.FormatSummary()` → `当前参数：模型 … · 温度 … · 最大 … tokens · 超时 …s（在「设置…」中修改，下一次请求立即生效）`；配置不可用时显示原因） |
| `SetHeaderStatus(kind, detail)` / `ResetBusyHeaderStatus()` / `ApplyResultHeaderStatus(result)` | W6-01：切换状态条并 `Repaint()`；`ResetBusyHeaderStatus` 只在仍为 `Busy` 时恢复 `Ready`（`finally` 兜底）；`ApplyResultHeaderStatus`：成功或 Cancelled → `Ready`，失败 → `Error` + 原因 |
| `FormatHeaderStatus(kind, detail)` / `GetHeaderStatusMessageType(kind)` | W6-01：internal static 纯函数——`就绪` / `请求中…（操作）` / `出错：原因`（原因为空 → `出错：未知错误`）；消息类型 `Busy` → `Info`、`Error` → `Error`、`Ready` → `None` |
| `OnGUI()` | 每帧渲染：**整体套 `EditorGUILayout.BeginScrollView(_windowScroll)` 外层纵向滚动**（W5-02）→ 标题与说明（默认折叠）→ 输入区（含字数、System Prompt 开关、附上选中脚本开关与状态提示）→ 审查输入区（W4-01）→ 操作栏 → 工具调用区（W5-03 `DrawToolCallArea`）→ 脚本生成结果区（W5-01 / W5-02 `DrawGenerateResultArea`）→ 审查结果区（W4-03 `DrawReviewResultArea`，含 W4-05 导出按钮行）→ 输出区（W3-05 按 `_outputSegments` 分段绘制 + W5-02 底部提示）→ `EndScrollView()` →（W6-02）`DrawUsageFooter()`（窗口底部固定，不随外层滚动） |
| `OnDisable()` | 取消 `Selection.selectionChanged` 与 `EditorApplication.update` 订阅（W3-05 的 `OnEditorUpdate`）；窗口关闭时触发 `_requestCts?.Cancel()`，避免回写已销毁窗口 |
| `OnSelectionChanged()` | W3-04：Project 窗口选中项变化 → `RefreshSelectedScript()` + `Repaint()` |
| `RefreshSelectedScript()` | W3-04：调用 `ContextPacker.TryReadSelectedScript` 刷新 `_selectedScript` / `_selectionError`；W4-01 追加调用 `RefreshReviewInput()` |
| `RefreshReviewInput()` | W4-01：调用 `ScriptReviewInput.TryReadSelectedScript` 刷新 `_reviewInput` / `_reviewError`（不打印日志） |
| `ReviewSelectedScript()` | W4-02：按钮 / 菜单入口——`_isSending` 时直接返回，否则 `_ = ReviewSelectedScriptAsync()`（不等待，结果回写界面） |
| `ReviewSelectedScriptAsync()` | W4-02：审查主链路——`_reviewInput == null` 打 Warning 并中止 → `ResetReviewResultState()` 清旧结果 → 读配置（无效写 `[配置错误]`）→ `ReviewPrompt.BuildUserMessage` → 置 `_isSending` / `_isReviewing` / `_lastReviewedInput` / 新 CTS → 打印审查输入与审查请求日志 → 输出区写 `> [审查] 路径（N 行）` 与 Prompt 说明 → `LLMClient.SendChatStreamAsync(userMessage, delta, token, ReviewPrompt.System)` 流式显示原始回复 → 成功时 `ReviewResultParser.Parse(result.Content, input.LineCount)`、缓存 `_lastReviewResult` / `_sortedReviewIssues = review.IsSuccess ? review.GetSortedIssues() : 空列表`、打印 `FormatReviewResultLog`、输出区追加 `FormatReviewOutputNotice` 与 tokens → 取消 / 失败 / 未预期异常与 `SendAsync` 同路径；`finally` 复位 `_isSending` / `_isReviewing`、释放 CTS、用户点过停止时打印审查停止日志 |
| `FormatReviewRequestLog(input, userMessage)` | internal static：W4-02 审查请求前日志 `[AI 助手] 审查请求：{路径}；带行号脚本 X 字符；审查 System Prompt Y 字符；user message Z 字符；整条请求估算约 T tokens。`；null → `[AI 助手] 审查请求：未准备审查输入。` |
| `FormatReviewResultLog(result)` | internal static：W4-02 审查结果验收日志——成功 `解析成功，共 N 条问题（高 X / 中 Y / 低 Z[ / 未识别严重度 U]）[；字段不全已跳过 M 条][；行号超出范围 R 条（共 L 行）]；原始回复 K 字符。`；降级 `结构化解析失败（原因），已降级为纯文本显示；原始回复 K 字符。`；null → `[AI 助手] 审查结果：未解析。` |
| `FormatReviewOutputNotice(result)` | internal static：W4-02 输出区摘要——0 条 `[审查结果] 解析成功：未发现问题（模型返回空数组 []）。`；有 N 条 `[审查结果] 解析成功：共 N 条问题（高 X / 中 Y / 低 Z…）；结果已显示在「审查结果」列表（按严重度排序），点击条目可定位到脚本行。`；降级 `[降级显示] 结构化解析失败（原因），已按纯文本保留上面的原始回复；请查看原文或重试。` |
| `RecordRequestUsage(scenario, model, result, requestText, completionText)` | W6-02：private——`RequestUsageRecord.Create` → 更新 `_lastUsageSummary` → `RequestUsageWriter.TryAppend(Application.dataPath, record, out logPath, out writeError)` → 打 `[AI 助手] 请求用量：…`（写日志失败改 `Debug.LogWarning`）；`result == null` 直接返回 |
| `DrawUsageFooter()` | W6-02：private——窗口底部「请求用量与费用估算」HelpBox（标题 + `_lastUsageSummary`（空时 `RequestUsageLog.EmptySummary`）+ `RequestUsageWriter.HintText`），在 `OnGUI` 外层滚动 `EndScrollView()` 之后调用，始终可见 |
| `DrawHeader()` / `DrawInputArea()` / `DrawActionBar()` / `DrawOutputArea()` | 各区块绘制；W6-01 起 `DrawHeader` 在「向大模型提问」标题后显示状态条 `HelpBox(FormatHeaderStatus(...), GetHeaderStatusMessageType(...))` 与参数摘要 Label；W5-02 起 `DrawHeader` 顶部先显示一行流程提示「输入需求 → 点「生成脚本」→ 在「脚本生成」区点「保存到 Assets/Editor/Generated」→ 弹确认框 → 保存并刷新编译。」（W5-03 追加第二行工具选择流程提示），长使用说明放在默认收起的 `Foldout`（`_showHeaderHelp`）里；输入区含字数、「使用 System Prompt」开关、「附上选中的 .cs 脚本」开关（请求中禁用），开关打开时调用 `DrawContextStatus()`；操作栏为「设置…」+「审查选中脚本」（请求中禁用）+「生成脚本」（W5-01，请求中禁用）+ 主按钮（发送 / 停止 / 正在停止…）+「清空」；W3-05 输出区按 `_outputSegments` 分段：普通文本用 `wordWrappedLabel`（`Trim('\n')`），代码块调 `DrawCodeBlock`，空输出显示「（尚无输出）」；W5-02 起输出区滚动视图高度固定为 `Mathf.Clamp(position.height * 0.45f, 240f, 520f)`（不再用 `ExpandHeight`），有输出时末尾追加 `FormatOutputBottomMarker(_outputText)` 提示 |
| `DrawReviewInputArea()` | W4-01：审查输入区——有 `_reviewInput` 时 HelpBox 显示 `FormatSummary`（超预算用 Warning）+ Foldout「预览带行号文本（前 10 行）」（展开显示 `BuildPreview`）；选不中时黄色 HelpBox `审查输入：{_reviewError}` |
| `DrawReviewResultArea()` | W4-03：审查结果区——五种状态（尚无结果 / 审查中 / 降级 / 0 条 / N 条）；有结果时标题 + `helpBox` 内默认样式 `ScrollView`（高度 `Clamp(N*84+8, 100, 260)`）逐条 `DrawReviewIssueItem`，下方显示 `_lastLocateStatus`（若有）；W4-05 起有 N 条时再调用 `DrawReviewExportBar()` |
| `DrawReviewExportBar()` | W4-05：导出按钮行——「导出报告 (.md)」→ `ExportReviewReport`；「复制报告」/「复制问题清单」→ `CopyReviewReport` / `CopyReviewIssueList`（点击后 1.5 秒显示「已复制 ✓」）；按钮下方显示 `_lastReviewExportStatus` |
| `ExportReviewReport()` | W4-05：用 `_lastReviewResult` / `_lastReviewedInput` / `_lastReviewModel` 调 `ReviewReportBuilder.BuildReport` → `ReviewReportWriter.TryExport(GetProjectRoot(), …)` 写项目根目录两份文件；成功写状态行 + `Debug.Log(FormatExportLog)`，失败状态行 + `Debug.LogWarning(FormatExportFailedLog)`；不弹对话框 |
| `CopyReviewReport()` | W4-05：`BuildReport(…, DateTime.Now, _lastReviewModel)` 写入 `systemCopyBuffer`，置 `_copiedExportKind = CopiedExportReport` / 1.5 秒计时，写状态行 + `Debug.Log(FormatCopyReportLog)` |
| `CopyReviewIssueList()` | W4-05：`BuildIssueList` 写 `systemCopyBuffer`，置 `_copiedExportKind = CopiedExportIssueList` / 1.5 秒计时，写状态行 + `Debug.Log(FormatCopyIssueListLog)` |
| `GetProjectRoot()` | W4-05：private static，`Application.dataPath` 的上一级目录（`Directory.GetParent`，异常或取不到时退回 `dataPath`） |
| `DrawGenerateResultArea()` | W5-01 / W5-02：脚本生成区——尚无结果 / 正在生成 / 解析失败（Warning HelpBox）/ 成功（HelpBox 摘要 + 同名提醒 + 检查清单 + 按钮行 + 提示行 + 状态行 + 逐行等宽代码预览）/ 复制提示；标题「脚本生成（W5-01 生成 / W5-02 保存）」；成功时按钮行为「保存到 Assets/Editor/Generated」（W5-02，196 宽，带 tooltip，点击调 `SaveGeneratedScript`）与「复制脚本 / 已复制 ✓」，下方提示「保存前会弹确认框；只允许写入 Assets/Editor/Generated，保存后刷新编译，不会自动执行生成的脚本。」；代码预览用默认样式 `ScrollView`，高度 `Clamp(EstimateCodePreviewHeight, 140, max(300, 窗高 × 0.55))`，每行 `GUILayout.Label` 自动折行，完整绘制全部代码 |
| `SaveGeneratedScript()` | W5-02：保存主链路（生成流程唯一写盘点）——`_lastGeneratedScript` 为空或解析失败直接返回 → `InspectTarget` 护栏（失败写状态行 + Warning，不弹框不碰磁盘）→ `EditorUtility.DisplayDialog` 确认（`FormatConfirmMessage` / `FormatConfirmOkButton` / 取消按钮，取消写状态行 + Log）→ `TrySave(projectRoot, script, exists, …)`（只有确认后才允许覆盖；失败写状态行 + Warning）→ `AssetDatabase.Refresh()` + 状态行 `FormatSavedStatus` + `Debug.Log(FormatSavedLog)`；**不执行生成的脚本** |
| `DrawToolCallArea()` | W5-03 / W5-04：工具调用区——标题「工具调用（W5-04：确认后执行 + 结果回传）」；按钮行「执行 AI 操作」（112×22，带 tooltip，`_isSending` 时禁用）→ `RunToolAgent` + 「仅测试选择」（88×22，带 tooltip）→ `SelectTool` + 提示「写「给所有 Cube 加 Prop_ 前缀并标记 static」→ 点「执行 AI 操作」」；状态：正在执行（「（正在执行 AI 操作：请求 → 确认 → 执行 → 回传结果…）」）/ 正在选择 / 有结果（HelpBox 内逐条 `N. 工具名` + 参数 JSON + W5-04 执行结果行 `_lastToolResults[i].FormatLine()`）/ 尚无结果 / 状态提示行 |
| `SelectTool()` | W5-03：按钮入口——`_isSending` 时忽略，否则 `_ = SelectToolAsync()` |
| `SelectToolAsync()` | W5-03：工具选择主链路——输入框指令为空只写状态行 + Warning（不发请求）→ `ResetToolCallState()` → 读配置（无效写 `[配置错误]`）→ 置 `_isSending` / `_isSelectingTool` / 新 CTS → 打 `FormatSelectionRequestLog` → 输出区写 `> [工具选择] …` 与 `[工具] 附带 4 个工具定义…不执行任何场景操作` → 非流式 `SendChatAsync(instruction, token, EditorToolDefinitions.SystemPrompt, EditorToolDefinitions.BuildToolsJson())` → 成功且有 tool call：存 `_lastToolCalls`、状态行 / Log / 输出区 `FormatSelection*`；成功但无 tool call：`FormatNoToolCall*`（附 `finish_reason`）+ 原始回复追加输出区；取消 / 失败 / 未预期异常与普通发送同路径；`finally` 复位 `_isSending` / `_isSelectingTool` 并释放 CTS；**不执行任何工具 / 场景操作** |
| `RunToolAgent()` | W5-04：按钮入口——`_isSending` 时忽略，否则 `_ = RunToolAgentAsync()` |
| `RunToolAgentAsync()` | W5-04：AI 操作主链路（确认后执行 + 结果回传 + 多轮）——空指令只写状态 + Warning → `ResetToolCallState()` → 读配置 → 置 `_isSending` / `_isRunningToolAgent` / 新 CTS，打 `FormatRequestLog` 与 `[工具]` 说明 → `while (round < MaxToolRounds)`：`SendChatWithMessagesAsync(conversation.ToMessagesJson(), token, toolsJson)`；无 tool call → 第 1 轮提示 `FormatNoToolCall*` + 原始回复，第 2 轮起输出 `[AI 总结]` + `FormatCompletedStatus`；有 tool call → 存 `_lastToolCalls`、状态 `FormatPendingConfirmStatus`、输出 `[模型第 R 轮]`、`EditorUtility.DisplayDialog(ConfirmTitle, FormatConfirmMessage(calls, round), ConfirmOkButton, ConfirmCancelButton)`，取消 → 状态 + `[已取消]` 结束（场景不变），确认 → `AddAssistantToolCalls` → 逐个 `ToolExecutor.Execute` → `_lastToolResults` / `AddToolResult(EffectiveCallId, ToToolMessageContent())` / `Debug.Log(FormatLog)` / 输出 `[执行 #n] ✓/✗` → 状态「第 R 轮已执行 N 个工具调用（成功 X 个，失败 Y 个），正在回传结果…」；循环跑满 → 状态 + `[轮次上限]` + 不带 tools、system 追加 `SummaryInstruction` 再请求一次强制总结；取消 / 失败 / 未预期异常兜底；`finally` 复位 `_isSending` / `_isRunningToolAgent` / `_stopRequested`、释放 CTS、用户停止时打日志；**每轮执行前必弹确认框，改场景只经 `ToolExecutor`** |
| `ResetToolCallState()` | W5-03 / W5-04：清 `_lastToolCalls` / `_lastToolResults` / `_lastToolCallStatus`；新一次工具选择 / 执行与 `Clear()` 共用 |
| `FormatOutputBottomMarker(outputText)` | W5-02：internal static，输出区末尾提示——空 / 仅空行返回空串；否则 `—— 已到最底部（输出共 N 行 / M 字符）——`（行数按 CRLF / CR 归一、去末尾换行后的 `\n` 计数，字符数取原始输出长度） |
| `EstimateCodePreviewHeight(style, lines, width)` | W5-01：private static，逐行 `CalcHeight` 累加，仅用于决定预览滚动区高度（不裁剪内容） |
| `HasExistingGeneratedFile(savePath)` | W5-01：private static，只读检查 `GetProjectRoot()` 下该建议保存路径是否已存在同名文件（空路径 / 异常一律按不存在），供 HelpBox 追加提醒；不写文件 |
| `CopyGeneratedScript()` | W5-01：把 `_lastGeneratedScript.Code`（不含围栏）写入 `systemCopyBuffer`，置 `_copiedGeneratedScript` / 1.5 秒计时，写状态行 + `Debug.Log(FormatCopyScriptLog)`，`Repaint()` |
| `GenerateScript()` | W5-01：按钮入口——`_isSending` 时返回，否则 `_ = GenerateScriptAsync()` |
| `GenerateScriptAsync()` | W5-01：生成主链路——需求为空只提示 → `ResetGeneratedScriptState()` → 读配置（无效写状态行 + `[配置错误]`）→ `BuildUserMessage` → 置 `_isSending` / `_isGenerating` / 新 CTS → 打印请求日志与 `[生成]` 说明 → `SendChatStreamAsync(userMessage, delta→AppendOutput, token, ScriptGenerationPrompt.System, ScriptGenerationPrompt.MaxTokens)` → 成功后 `truncated = FinishReason == "length"` → `GeneratedScriptParser.Parse(result.Content, truncated)` 存 `_lastGeneratedScript`，输出区追加 `FormatOutputNotice` 与 tokens / `finish_reason`；取消 / 失败与 `SendAsync` 同路径；`finally` 复位、用户停止时打生成停止日志。**不写任何文件** |
| `ResetGeneratedScriptState()` | W5-01：清 `_lastGeneratedScript` / `_generatedCodeScroll` / `_lastGenerateStatus` / `_copiedGeneratedScript` / `_copiedGeneratedFlashUntil`；新一次生成与 `Clear()` 共用 |
| `DrawReviewIssueItem(index, issue)` | W4-03：单条问题——左侧整块 `GUILayout.Button(cardText, _issueCardStyle, Height(CalcHeight + 12))` 点击即定位；右侧 68px 窄列「定位」「复制」（复制后 1.5 秒显示「已复制 ✓」） |
| `GetIssueCardStyle()` | W4-03：创建 / 缓存问题卡片按钮样式（基于 `GUI.skin.button`，多行自动折行、左上对齐、纯文本） |
| `GetReviewedFileName()` | W4-03：取最近一次审查脚本的文件名（不随当前选中变化），供结果区标题与 0 条提示使用 |
| `ReviewIssueLocator.FormatIssueCardText` | 卡片文本三行：`【高】第 9 行[（超出脚本范围，共 L 行）]` + `问题：…` + `建议：…` |
| `LocateIssue(issue)` | W4-03：用 `_lastReviewedInput` 快照调 `ReviewIssueLocator.TryOpenAtLine`；成功写 `_lastLocateStatus` + `Debug.Log(FormatLocateLog)`；失败把位置写 `systemCopyBuffer`、状态提示失败、`Debug.LogWarning(FormatLocateFailedLog)`；最后 `Repaint()` |
| `CopyIssue(index, issue)` | W4-03：把 `FormatIssueClipboardText` 写 `systemCopyBuffer`，置 `_copiedIssueIndex` / `_copiedIssueFlashUntil`（1.5 秒），打 `FormatCopyIssueLog` 并 `Repaint()` |
| `ResetReviewResultState()` | W4-03 / W4-05：清 `_lastReviewResult` / `_lastReviewedInput` / `_sortedReviewIssues` / `_reviewIssueScroll` / `_lastLocateStatus` / 复制提示，以及 `_lastReviewModel` / `_lastReviewExportStatus` / `_copiedExportKind` / `_copiedExportFlashUntil`；新审查开始与 `Clear()` 共用 |
| `DrawCodeBlock(index, block)` | W3-05：绘制一个代码块——helpBox 外层 + 标题栏（`FormatCodeBlockTitle`）+「复制代码 / 已复制 ✓」按钮（无正文禁用）+ 等宽正文（Tab 显示为 4 空格、自动折行）；W5-01 修正：正文改为**逐行 `LabelField`** 绘制（每行高度由 IMGUI 计算，不再用整段 + `CalcHeight` 预计算导致末尾被裁）；空块显示 `（空代码块）` / `（代码尚未输出）` |
| `GetCodeStyle()` / `GetMonospaceFont()` | W3-05：创建 / 缓存等宽代码样式与系统等宽字体（`Font.CreateDynamicFontFromOSFont`，进程级静态缓存；失败记 Warning 回退默认字体） |
| `CopyCodeBlock(index, block)` | W3-05：把代码正文（不含围栏与语言标记）写入 `EditorGUIUtility.systemCopyBuffer`，置 `_copiedCodeIndex` / `_copiedFlashUntil`（1.5 秒），打印 `FormatCopyLog` 并 `Repaint()` |
| `FormatCopyLog(index, block)` | internal static：W3-05 复制验收日志 `[AI 助手] 已复制代码块 #1（C#，N 字符）到剪贴板。`（无语言显示「代码」） |
| `OnEditorUpdate()` | W3-05 / W4-03 / W4-05 / W5-01：`EditorApplication.update` 回调——「已复制 ✓」提示过期后清除 `_copiedCodeIndex` / `_copiedFlashUntil`、`_copiedIssueIndex` / `_copiedIssueFlashUntil`、`_copiedExportKind` / `_copiedExportFlashUntil` 或 `_copiedGeneratedScript` / `_copiedGeneratedFlashUntil`，有清理时 `Repaint()` 一次 |
| `DrawContextStatus()` | W3-04：选中脚本时显示路径、`FormatUsage`、截断黄色警告（「只发送前 N 字符，剩余 M 字符不会发给模型」）与整条请求输入估算（System Prompt + 脚本 + 问题）；选不中时黄色提示原因并说明仍可直接发送 |
| `GetPrimaryButtonState(isSending, stopRequested, hasInput)` | internal static：计算主按钮三态（见 §6.7 表） |
| `FormatStoppedMessage(receivedChars)` | internal static：停止提示文案；有内容 → 「请求已中止，已保留已输出内容（N 字符）。」，无内容 → 「请求已中止（尚未收到回复内容）。」 |
| `FormatContextLog(systemPrompt, script, question, contextError, promptTokens)` | internal static：W3-04 成功后的上下文验收日志；附带脚本时输出路径、是否截断及原文/已用/未发送字符数、脚本与整条请求估算 tokens、服务端 `usage.prompt_tokens`；未附带脚本时输出原因与 `prompt_tokens` |
| `RequestStop()` | 点击「停止」：置 `_stopRequested`、启动 `_stopStopwatch`、打日志、`_requestCts?.Cancel()`、`Repaint()`；不直接碰请求对象 |
| `Send()` | 防重入、取 trim 后非空问题，`_ = SendAsync(question)` |
| `SendAsync(question)` | 读配置 → 快照 `systemPrompt` →（W3-04）若开关打开则重新 `TryReadSelectedScript` 并把 `prompt` 换成 `BuildUserMessage(script, question)`，失败则用原问题 → 管状态与 CTS → 先写 `> 问题` 与 `[上下文]` 行 → 等 `LLMClient.SendChatStreamAsync(prompt, delta, token, systemPrompt)` → 成功时校验结构、打印结构日志与上下文日志，W3-05 再打印输出区代码块统计，补 tokens；取消/失败补状态行 → finally 恢复状态并打印停止耗时日志 |
| `AppendOutput(text)` | 追加 `text` 到 `_outputText`，W3-05 立即 `CodeBlockParser.Parse` 更新 `_outputSegments`，滚动到底部并重绘 |
| `Clear()` | 清空输入 / 输出 / 滚动位置，W3-05 同步清空 `_outputSegments` 与复制提示状态（`_copiedCodeIndex = -1`、`_copiedFlashUntil = 0`），W4-02 起经 `ResetReviewResultState()` 同步清空 `_lastReviewResult` / `_lastReviewedInput` 与 W4-03 的问题列表 / 滚动 / 定位提示 / 复制提示，W5-01 起经 `ResetGeneratedScriptState()` 同步清空生成结果 / 预览滚动 / 状态 / 复制提示，W5-03 起经 `ResetToolCallState()` 同步清空工具调用结果 / 执行结果与状态 |

**交互规则**：

- 主按钮（W3-02）：空闲显示「发送」（输入为空禁用）；请求中显示「停止」（始终可点）；已点击停止等待返回时显示「正在停止…」并禁用。请求中「清空」禁用。
- 配置无效时只输出 `[配置错误] ...`，不进入 `_isSending`，也不创建 CTS。
- 请求成功显示回复 + `（tokens: prompt=..., completion=..., total=...）`；停止/取消显示 `[已停止] 请求已中止，已保留已输出内容（N 字符）。`；失败显示 `[请求失败] ...`，仅 `Attempts > 1` 时附 `（共尝试 N 次）`。
- 流式（W3-01）：发送后先输出 `> 问题`，随后每个增量块直接追加；已输出过内容时，结束行前补一个换行；停止或中途失败时**已输出内容保留**，再追加 `[已停止]` / `[请求失败]`。
- 停止后（W3-02）：输入框内容不清空，主按钮恢复为「发送」，可立即再次发送；Console 输出「点击停止到结束耗时 X ms」。
- System Prompt（W3-03）：输入区开关默认勾选，切换即写 `EditorPrefs`（重开窗口保留）；请求进行中禁用；请求前快照，改开关不影响已发出的请求。成功后 Console 打印 `System Prompt：已启用/未启用；输出结构检查：完整 / 缺少或顺序不对：…`。
- 附上选中脚本（W3-04）：输入区开关默认勾选，切换即写 `EditorPrefs`；请求中禁用。开关打开时实时显示当前选中脚本的路径 / 用量 / 截断警告 / 整条请求估算；发送时重新读盘并写入输出区 `[上下文] 已附带脚本：…` 或 `[上下文] 未附带脚本：原因`；成功后 Console 打印 `上下文打包：… usage.prompt_tokens=…`。选不中脚本不阻塞发送。
- 窗口在请求期间关闭：`OnDisable` 取消订阅与请求；`SendAsync` 恢复后先判断 `this == null` 再决定是否写 UI。
- 代码块（W3-05）：输出区里每个 ` ``` ` 围栏代码块显示为 helpBox 分区（标题栏 = 语言 + `#编号` + 行数 + 字符数，未闭合追加 ` · 未闭合`；右侧「复制代码」按钮）；正文等宽字体、长行自动折行（不出现横向滚动条）；复制只把**代码正文**写入剪贴板（无围栏 / 语言标记 / 截断注释），按钮 1.5 秒内显示「已复制 ✓」并打印 `已复制代码块 #…` 日志；空代码块显示占位并禁用复制。流式中未闭合代码块实时显示、可复制已收到部分；点「清空」后分段与复制状态清空。
- 审查输入（W4-01）：审查输入区随 Project 选中自动刷新；选中 `.cs` 显示路径 / 文件名 / 总行数 / 字符数 / 带行号后字符与 token 估算，带行号后超过 8,000 字符时 HelpBox 转为 Warning 并提示「W4-01 不截断」；折叠可预览前 10 行带行号文本；选不中时黄色提示原因（与 W3-04 同文案）。
- 审查请求（W4-02）：点「审查选中脚本」或菜单 `Tools/AI 助手/审查选中脚本` 会**真正发起审查请求**——先打印审查输入日志与审查请求日志，再流式显示模型原始回复；结束后成功显示 `[审查结果] 解析成功：…`（0 条时 `未发现问题（模型返回空数组 []）`）并缓存 `_lastReviewResult`，解析失败显示 `[降级显示] 结构化解析失败（原因）…` 并保留原始回复；审查始终使用 `ReviewPrompt.System`（不受「使用 System Prompt」开关影响）；未选中时 Warning 且不发请求；请求中按钮禁用、主按钮变「停止」，停止后日志为 `审查请求已停止：…`；`清空` 同步清空审查结果与输入快照。
- 审查结果列表（W4-03）：解析成功且有 N 条时，结果区显示按严重度排序的卡片（`【高】第 N 行` / `问题：…` / `建议：…`）；点击卡片或「定位」用 `AssetDatabase.OpenAsset` 打开对应脚本并跳到该行（越界钳制到最后一行并提示，打开失败把位置写入剪贴板兜底）；「复制」把 `路径:行号 【严重度】\n问题：…\n建议：…` 写入剪贴板并短暂显示「已复制 ✓」；解析降级显示原因提示、0 条显示「未发现问题」、请求中显示「正在审查」；新一次审查与「清空」都会重置列表、滚动、定位提示与复制提示。
- 审查报告导出与复制（W4-05）：解析成功且有 N 条时列表下方显示「导出报告 (.md)」「复制报告」「复制问题清单」；点「导出报告 (.md)」把问题清单 + 修复前后对比写入项目根目录 `review-report-yyyyMMdd-HHmmss.md` 并覆盖 `review-report.md`，窗口状态行显示 `已导出：review-report-…md（同时更新 review-report.md）；共 N 条问题；X 字符。`，Console 打 `[AI 助手] 已导出审查报告：…`；「复制报告」把完整 Markdown 写入剪贴板、「复制问题清单」写入紧凑清单，按钮 1.5 秒显示「已复制 ✓」；导出 / 复制失败只写状态行与 Warning，不弹阻塞对话框；新一次审查与「清空」会清掉模型名、导出状态与复制提示。
- 脚本生成（W5-01）：输入框写需求 → 操作栏「生成脚本」→ 输出区流式显示原始回复，结束后「脚本生成」区显示类名 / 保存路径 / 行数 / 字符数 / 五项 `✓ / ✗` 清单 / 完整逐行代码预览；点「复制脚本」把提取出的代码（不含 ``` 围栏、保留原始 Tab）写入剪贴板，按钮 1.5 秒显示「已复制 ✓」；`finish_reason = "length"`（截断）或大括号不配平时按解析失败处理，HelpBox 显示原因、原始回复保留在输出区，不展示也不复制半截脚本；同名文件存在在 HelpBox 提醒「保存时会弹覆盖确认」；输入为空只提示不发请求；请求中按钮禁用、主按钮变「停止」；新一次生成与「清空」清掉旧结果与复制提示；生成阶段**不写任何文件**。
- 保存脚本（W5-02）：点「保存到 Assets/Editor/Generated」→ 先过 `InspectTarget` 目录护栏（越界路径直接拒绝并打 Warning，不弹框）→ 弹模态确认框（新文件按钮「保存」；同名文件提示「覆盖不可撤销」、按钮「覆盖保存」）→ 确认后写入 `Assets/Editor/Generated/{类名}.cs`（UTF-8 无 BOM、末尾换行、自动建目录）→ `AssetDatabase.Refresh()` 刷新编译；状态行显示 `已保存到 …（N 行，Unity 已刷新并编译；未自动执行）。`，Console 打 `[AI 助手] 已保存生成的脚本：…`；取消 / 拒绝 / 失败都不改磁盘，只写状态行与日志；**保存后不自动执行脚本**，需从菜单手动运行。窗口顶部说明默认收起，窗口整体可上下滚动；底部「输出」区固定 240~520px 高度、内部滚动，滚到末尾显示 `—— 已到最底部（输出共 N 行 / M 字符）——`。
- 工具选择（W5-03）：输入框写指令（如「把 Cube 改名」）→ 点「工具调用」区「仅测试选择」→ 非流式请求附带 4 个工具 Schema 与 `EditorToolDefinitions.SystemPrompt` → 区域显示模型返回的 tool call（`1. rename_objects` + 参数 JSON），状态行显示 `模型选择了 N 个工具调用（W5-03 仅展示，不执行）：…`，Console 打 `[工具选择] 模型返回 …`；**不执行任何场景操作**；没有返回 tool call 时状态行与输出区提示 `finish_reason` 并把模型原始回复追加到输出区；输入框为空只提示不发请求；请求中「仅测试选择」禁用、主按钮变「停止」；新一次工具选择与「清空」清掉旧结果与状态。
- 工具执行（W5-04）：输入框写指令（如「给所有 Cube 加 Prop_ 前缀并标记 static」）→ 点「执行 AI 操作」→ 每轮模型返回 tool_calls 时先弹确认框（标题 `确认执行 AI 操作`，列出 `1. 工具名` 与参数 JSON，提示会改场景且可 Ctrl+Z 撤销）→ 点「执行」后 `ToolExecutor` 改场景（每次调用一个 Undo 组），工具区每条调用下方显示 `✓ / ✗` 结果行，输出区显示 `[模型第 R 轮]` / `[执行 #n]` / `[AI 总结]`，状态行最终显示 `AI 操作完成：共 R 轮模型请求，执行 N 个工具调用（可 Ctrl+Z 撤销）。`；确认框点「取消」→ 状态 `已取消执行：未对场景做任何修改。`，场景不变；任务未完成时模型会继续请求工具（最多 3 轮），到上限后不带 tools 强制总结；请求中两个工具按钮禁用、主按钮变「停止」，停止后保留已执行改动（可 Ctrl+Z 撤销）；新一次执行与「清空」清掉旧结果与状态。
- 请求参数与状态条（W6-01）：窗口顶部始终显示状态条与当前参数行；五条请求链路开始时状态条变蓝 `请求中…（发送 / 审查 / 生成脚本 / 工具选择 / AI 操作）`，成功或用户停止回到 `就绪`，配置无效 / 请求失败 / 未预期异常变红 `出错：原因`；在设置页改温度 / 最大 token / 超时并点「应用请求参数」后切回窗口，参数行立即更新（不重启不重编译），下一次请求按新参数发出；发送 / 审查 / 工具选择 / AI 操作默认 `max_tokens` 用设置值，生成脚本用 `max(设置值, 4096)`。
- 请求用量与费用估算（W6-02）：每次请求（对话 / 审查 / 生成脚本 / 工具选择 / AI 操作的每一轮与总结轮）结束后，窗口底部「请求用量与费用估算」区显示 `最近一次请求：场景 · 模型 … · 耗时 X.XXs · 输入 … / 输出 … / 合计 … tokens（服务端 usage | 按字符粗估） · 费用约 ¥0.00xx`（失败显示 `失败（错误类别）`、不显示费用），Console 打印同一摘要 + `已追加到请求日志 …Logs/ai-assistant-requests.jsonl`；日志文件每行一条 JSON（`time` / `scenario` / `model` / token / `tokensEstimated` / `durationMs` / `attempts` / `success` / `errorKind` / `costCny`），**不含 API Key 与请求头**；日志写失败只打 Warning，不影响请求结果；新一次请求覆盖底部摘要，历史看 jsonl 文件。

**维护注意**：W6-01 起所有请求一律经 `LLMRequestSettings.CreateClient(config)` 创建客户端（不要在窗口里 `new LLMClient(config)`），否则设置页参数不生效；新增请求链路时同步接入状态条三件套（开始 `SetHeaderStatus(Busy, 操作名)` → 结果 `ApplyResultHeaderStatus` → `finally ResetBusyHeaderStatus()`）；参数行只在 `OnEnable` / `OnFocus` 刷新（不要在 `OnGUI` 每帧读配置 / 文件）；改状态条文案或类型映射时同步 `AIAssistantWindowTests.FormatHeaderStatus_*`。W6-02 起每条请求拿到 `result` 后、更新状态条前调用 `RecordRequestUsage(场景, config.Model, result, 请求文本, result.Content)`（新增请求链路时别漏，AI 操作每轮与强制总结轮各记一条）；底部用量区放外层滚动之外（不要塞进 `ScrollView`）；改摘要 / 日志文案同步 `RequestUsageLogTests`；不要把 Key / 请求头放进 `RequestUsageRecord` 或日志。不要在 `OnGUI` 中直接创建/发送请求或做重计算；读脚本只经 `ContextPacker.TryReadSelectedScript`（失败返回原因、不抛异常），不要在窗口里直接 `File.ReadAllText`；`Selection.selectionChanged` 与 `EditorApplication.update` 必须在 `OnDisable` 取消订阅，避免窗口销毁后回调空引用；新增按钮时同步更新 `GetPrimaryButtonState`、禁用条件与 `finally` 状态恢复路径；改停止/取消文案时同步 `AIAssistantWindowTests`；改 System Prompt 开关文案 / 默认值时同步 `EditorPrefs` 键与 `docs/practice/W3-03-system-prompt-compare.md`；改上下文提示 / 日志文案时同步 `ContextPackerTests`、`AIAssistantWindowTests` 与 `docs/practice/W3-04-context-pack-notes.md`；围栏解析 / 语言名 / 标题 / 统计文案改动同步 `CodeBlockParserTests` 与 `docs/practice/W3-05-code-block-notes.md`；**外层已有 Output ScrollView 时不要在 `DrawCodeBlock` 里再嵌套自定义样式的 ScrollView**（DarkSkin 滚动条样式参数传错会每帧刷 `horizontalscrollbardownbutton` 警告）；复制用 `block.Content` 原文，不要改成折行 / Tab 替换后的 `displayCode`；改审查输入文案 / 行号格式 / 日志时同步 `ScriptReviewInputTests` 与 `docs/practice/W4-01-review-input-notes.md`；审查 Prompt 文案（审查项 / 硬约束 / Schema / 样例）改动同步 `ReviewPromptTests` 与 `docs/practice/W4-02-review-prompt-notes.md`；解析器容错规则、severity 别名、日志 / 输出区提示文案改动同步 `ReviewResultParserTests`、`AIAssistantWindowTests` 与 `docs/practice/W4-02-review-prompt-notes.md`；审查请求**不要**接入窗口「使用 System Prompt」开关（三节 Markdown 与 JSON 数组冲突）；降级路径必须保留 `result.Content` 原文、不得清空输出区；定位 / 复制文案与行号钳制规则改动同步 `ReviewIssueLocatorTests` 与 `docs/practice/W4-03-review-list-notes.md`；问题列表区不要每帧重排（用 `_sortedReviewIssues` 缓存）、不要传自定义滚动条样式（沿用 W3-05 教训）；问题卡片不要开 `richText`（模型输出的 `List<Vector3>` 尖括号会被当富文本标签解析）；定位必须用 `_lastReviewedInput` 快照而非当前选中项；定位 / 复制失败不得抛异常，至少保留位置兜底；报告内容拼装 / 表格转义 / 修复前后对比文案改动同步 `ReviewReportBuilderTests` 与 `docs/practice/W4-05-export-report-notes.md`；写文件只经 `ReviewReportWriter.TryExport`（路径由窗口传 `GetProjectRoot()`），不要在窗口直接 `File.WriteAllText`；导出按钮行只在解析成功且 N > 0 时显示（降级 / 0 条没有可导出内容）；报告导出写到项目根目录而不是 `Assets/`，避免被 Unity 导入；导出模型名取 `_lastReviewModel`（本次审查配置），不要读响应里的 `model`；新增导出状态 / 日志文案时同步 `ReviewReportBuilderTests`；生成 Prompt 措辞（硬约束 / 安全底线 / 输出格式）与 `GeneratedFolder` / `CodeFence` / `MaxTokens` 改动同步 `ScriptGenerationPromptTests` 与 `docs/practice/W5-01-gen-script-notes.md`；解析规则（代码提取优先级、类名、`BuildSavePath`、五项检查、占位符正则、截断 / 括号配平原因）与全部文案改动同步 `GeneratedScriptParserTests`；生成请求**必须**传 `ScriptGenerationPrompt.MaxTokens`（不要回落到默认 1024，长脚本会被截断）并把 `FinishReason == "length"` 作为截断传入 `Parse`；生成成功后 `_lastGeneratedScript` 只存解析结果，不要在窗口里直接读写 `Assets/Editor/Generated/` 以外的文件（W5-01 不落盘）；代码预览与输出区代码块都要**逐行绘制**，不要改回「整段文字 + 固定估算高度」（窄窗口 / 中文折行会裁掉末尾）；`HasExistingGeneratedFile` 只读不写；生成脚本不接入窗口「使用 System Prompt」开关（用 `ScriptGenerationPrompt.System`）。保存相关（W5-02）：写盘只经 `GeneratedScriptWriter`（`InspectTarget` → `EditorUtility.DisplayDialog` → `TrySave` → 成功后 `AssetDatabase.Refresh()`），不要在窗口里直接 `File.WriteAllText` 或绕过护栏；`TrySave` 的 `overwriteExisting` 只有用户确认后才传 `exists`，不要默认传 true；保存后**不要**调用任何生成脚本的方法 / 菜单，只刷新编译；改确认框 / 保存 / 取消 / 拒绝 / 失败文案同步 `GeneratedScriptWriterTests` 与 `docs/practice/W5-02-save-guard-notes.md`；`OnGUI` 外层滚动与输出区固定高度不要改回 `ExpandHeight(true)`（内容超窗会被压扁）；顶部使用说明保持默认折叠，避免再次把「脚本生成」区挤出可见范围；`FormatOutputBottomMarker` 文案与计数口径同步 `AIAssistantWindowTests`；工具选择区（W5-03）**只展示不执行**，不要在 `SelectToolAsync` 里加任何场景修改；工具选择走非流式 `SendChatAsync`（流式不支持 `tool_calls` 增量）；工具定义改动同步 `EditorToolDefinitionsTests` 并重新导出仓库根 `tools.json`（单测逐字符比对，改代码不导出会失败）；`ToolCall` 文案改动同步 `ToolCallTests`；窗口不解析 `arguments` JSON（委托 `ToolInvocation`）；工具执行（W5-04）**每轮 tool_calls 必须先弹 `EditorUtility.DisplayDialog` 确认**，确认后才调 `ToolExecutor.Execute`，不要在窗口里直接改 `GameObject` / `Transform`；`arguments` 由 `ToolInvocation` 校验、结果 JSON 由 `ToolExecutionResult.ToToolMessageContent` 生成、messages 由 `ToolConversation` 拼接，窗口只做流程编排；改 `ToolAgentPrompt` / `ToolExecutionResult` / `ToolConversation` 文案时同步 `ToolConversationTests` / `ToolExecutionResultTests`；`MaxToolRounds` 改动同步 `ToolAgentPrompt` 注释与 `docs/practice/W5-04-tool-executor-notes.md`；工具执行取消确认框即终止整个流程（不继续后续轮次），停止时保留已执行改动并提示可 Ctrl+Z 撤销。

### 7.6 `AIAssistantSettingsWindow.cs`（设置窗口）

- **位置 / 命名空间**：`Assets/Editor/UI/AIAssistantSettingsWindow.cs`，`UnityAiAssistant.Editor.UI`
- **类**：`public class AIAssistantSettingsWindow : EditorWindow`
- **入口**：`[MenuItem("Window/AI 助手设置")]` → `Open()`（`minSize = 480 × 580`，W6-01 因新增请求参数区调高；`OnEnable()` 也会 `ReloadFields()`）

**字段**：`_baseUrl`、`_model`、`_apiKeyInput`（密码框，不回填已有 Key）、`_configPath`、`_temperature` / `_maxTokens` / `_timeoutSeconds`（W6-01：设置页编辑中的请求参数，`ReloadFields()` 从 `LLMRequestSettings` 读入）、`_statusMessage`、`_statusType`、`_scroll`。

**方法**：

| 方法 | 说明 |
|---|---|
| `Open()` / `OnEnable()` / `ReloadFields()` | 打开、启用、重新读取 `LLMConfig.Load()`、当前路径与请求参数（W6-01） |
| `OnGUI()` | 滚动视图内依次绘制：状态、连接参数、请求参数（W6-01）、Key 操作、路径设置、状态提示 |
| `DrawCurrentState()` | 显示当前是否可用、Key 来源中文说明、掩码、本地配置文件路径、校验错误；检测旧版配置存在时提示迁移 |
| `DrawEditorFields()` | Base URL、模型名（Model）、API Key（`PasswordField`）输入框 |
| `DrawRequestSettings()` | W6-01：请求参数区——温度滑块（右侧两位小数）、最大 token / 超时 `IntField`、范围说明（引用 `ScriptGenerationPrompt.MaxTokens`）、「应用请求参数」「恢复默认请求参数」 |
| `ApplyRequestSettings()` | W6-01：钳制后写入 `LLMRequestSettings`（`EditorPrefs`），越界时状态提示追加「已自动钳制到允许范围」，并提示「无需重启，下一次请求立即生效」 |
| `DrawKeyActions()` | 「临时使用（仅本次会话）」「清除临时 Key」「保存到本地配置（仓库外）」「删除本地配置…」 |
| `DrawPathSettings()` | 路径输入框、默认路径提示、「应用路径」「恢复默认路径」「迁移旧版配置」 |
| `UseTemporarily()` / `SaveToLocalConfig()` / `DeleteLocalConfigs()` / `ApplyConfigPath()` / `MigrateLegacyConfig()` | 对应 §6.5 的操作流程；删除与迁移前 `EditorUtility.DisplayDialog` 二次确认 |
| `SetStatus(message, type)` | 设置状态提示并 `Repaint()` |
| `DescribeSource(config)`（private static） | 将 `KeySource` 描述成中文（含「当前生效」提示） |

**维护注意**：

- 所有文件/路径/Key 操作都经 `LLMConfig`；窗口不直接 `File.*`。
- 删除配置、迁移配置属于破坏性操作，必须保留确认框。
- 新增配置项时同步输入框、`SaveToLocalConfig` 调用参数与 `ReloadFields`。
- 请求参数（W6-01）只经 `LLMRequestSettings` 读写（`EditorPrefs`），不要混进本地配置 JSON；新增请求参数时同步 `LLMRequestSettings`（默认值 / 范围 / 钳制 / `CreateClient` / `FormatSummary`）、设置页字段与 `ReloadFields`、窗口参数摘要与对应测试。

### 7.7 测试脚本

统一位于 `Assets/Tests/Editor/`，命名空间 `UnityAiAssistant.Editor.Tests`，`[Test]` 方法的纯逻辑测试不联网；需要文件时写到系统临时目录并在 `finally` 清理。

| 文件 | 测试数 | 覆盖内容 | 典型断言 / 注意点 |
|---|---|---|---|
| `LLMClientTests.cs` | 42 | `BuildRequestBody` 精确 JSON（`stream:false` / `stream:true` / 带 system / 空白 system）；W5-03：带 tools 追加 `tools` + `tool_choice`、空白 tools 与旧请求体一致、system + tools 顺序、stream + tools；W5-04：`BuildMessagesRequestBody` 无 tools 字段顺序、带 tools 追加 `tools` + `tool_choice`、空白 tools 忽略、model 名转义、`messagesJson` 原样保留（含 tool 消息）；W6-01：带 / 不带 `temperature` 的流式与多轮请求体（null 时与旧请求体逐字节一致）、`temperature` 在 `max_tokens` 之后 / `tools` 之前、`FormatTemperature`（0.7 / 1 / 0.35 / 2）、`FormatRequestParamsLog`（带 / 不带温度）、构造校验（温度越界 / NaN、`defaultMaxTokens` ≤ 0）；`ParseResponse` 正常 / 非法 JSON / 缺 `choices` / 空 body / 单 / 多 / 残缺 `tool_calls` / 同时有 content / 无 tool_calls 返回空；`WithAttempts` 保留 `ToolCalls`；`TryExtractErrorMessage` 正常与 HTML 体 | 请求体字段顺序与 `stream`、`max_tokens:1024` 固定；带 System Prompt 时 system 必须排在 user 前（精确 JSON 断言）；空白 systemPrompt 必须回退为只有 user；空白 tools 必须与旧请求体逐字节一致；空 body 会触发 `JsonUtility` 的 `ArgumentException`，必须归为 `ParseError`；W6-01 起 `temperature` 为 null 时旧请求体逐字节不变，改字段拼接顺序时同步精确断言；W6-02：`WithDuration` 设置耗时与负数钳制、`WithAttempts` 保留耗时 |
| `LLMConfigTests.cs` | 3 | 缺失文件、合法文件（读取值并拼出 `/chat/completions`）、空 Key | 验证 `ValidationError` 文案含「缺少本地配置文件」等 |
| `LLMErrorHandlingTests.cs` | 16 | 401/402/429/5xx/400/404/422 分类；各状态码提示；`error.message` 追加；3xx HTTP 与网络层 redirect 提示；网络错误关键字分类；常见网络失败翻译；保留原始错误；`IsRetryable`；构造参数默认值与非法参数；`WithAttempts` 不丢数据 | **断言了提示文案**：改 401 / 域名 / 3xx 等文案后必须同步测试；构造参数测试覆盖 `timeoutSeconds <= 0`、`maxRetries < 0`、`retryBaseDelayMilliseconds < 0` |
| `LLMConfigSecurityTests.cs` | 14 | 仅环境变量（无文件）可用；环境变量 > 会话 > 文件；文件 Key；缺文件/空 Key 报未配置；保存后读回；保存参数校验；非 http/https 读取被拒与保存被拒；掩码不泄全 Key；会话 Key 设置/清除；配置路径偏好与恢复默认；默认路径位于项目外 | `[TearDown]` 调 `ClearSessionApiKey()`；环境变量通过 `LoadFrom` 注入，不改真实环境；保存测试用临时路径 |
| `SseParserTests.cs` | 12 | 单个/多个 `data:` 块；首块仅 `role`；一行被切到两次 `Feed`；**UTF-8 汉字字节跨块不乱码**；CRLF 与 `event:`/`id:` 等非 data 行；`finish_reason` + `usage`；`[DONE]` 后忽略后续字节；非法 JSON → `HasError` 非 API 错误；`error` 块 → `HasError` 且 `IsApiError`；`Complete()` 补无换行尾行；空数据/超长行 | 纯字符串/字节测试，不联网；使用 `Encoding.UTF8.GetBytes` 构造，可直接从 `W3-01-sse-sample.txt` 摘片段 |
| `SystemPromptTests.cs` | 6 | `Default` 含角色 / 2022.3 / 范围 / 硬约束 / 可直接编译 / 依赖 / 简体中文；三节标题顺序正确且含 ` ```csharp `；`FindMissingSections`：完整 → 空、缺「注意事项」、乱序「代码」、null / 空串 → 三节全缺 | 断言的是 Prompt 文案关键字，**改 `SystemPrompt.Default` 措辞时必须同步**（W3-03 曾因断言「可编译」而实际文案是「可直接编译」失败一次） |
| `AIAssistantWindowTests.cs` | 29 | 主按钮状态机：空闲有/无输入、请求中、请求中且输入为空仍可停、已点停止 → 「正在停止…」禁用；停止文案：有内容报保留字数、无内容报尚未收到；`FormatContextLog`：未截断全量发送 / 已截断报未发送字符数 / 未附带脚本报原因与 `prompt_tokens`；`FormatCopyLog`：C# 代码块报编号 / 语言 / 字符数、无语言块显示「代码」；`FormatReviewResultLog`：成功统计 / 跳过·越界·未识别分句 / 降级 / null；`FormatReviewOutputNotice`：0 条 / 多条 / 降级；`FormatReviewRequestLog`：正常 / null；`FormatOutputBottomMarker`（W5-02）：空 / 仅空行返回空、多行归一化计数、单行计数；W6-01 `FormatHeaderStatus`：就绪 / 请求中（带操作名 / 空操作名）/ 出错（带原因 / 空原因 → 未知错误）、`GetHeaderStatusMessageType` 映射（Ready → None、Busy → Info、Error → Error） | 只测 `AIAssistantWindow` 的 `internal static` 纯逻辑（不创建窗口、不联网）；改按钮文案、停止提示、上下文日志、复制日志、审查日志 / 提示文案、底部提示文案或顶部状态条文案 / 类型映射后同步 |
| `ContextPackerTests.cs` | 24 | `IsCSharpScriptPath` 大小写与非法值（6 用例）；`EstimateTokens` 0/1/2/3/8000（5 用例）；`Pack`：未超限原样、恰好 8,000 不截断、超限截断并计未发送字符、按换行回退、换行过早不回退、空/null、非法参数抛异常；`BuildUserMessage`：脚本在问题前、`csharp` 代码块、截断提示（头部 + 代码块注释）、问题 trim / null；`FormatUsage` 未截断 / 截断；`EstimateInputTokens` 合计 | 纯字符串测试，不读盘不依赖 `Selection`；`Pack` 断言的换行边界示例为每行 11 字符 × 900 行（上限内回到换行 → 7,997 字符）；**改提示词文案或用量文案时同步** |
| `CodeBlockParserTests.cs` | 18 | 空 / 纯文本；标准三节回复 → 文本 + 闭合 `csharp` 块 + 文本；代码正文不含围栏 / 语言 / `\r`；多代码块保持顺序与中间文本；未闭合块（含仅起始围栏空块）；空闭合块 0 行；无语言围栏显示「代码」；CRLF 归一；缩进围栏与大写语言 `CS`；行内反引号不触发；结束围栏带文字不闭合；`DescribeCodeBlocks`（无块 / 已闭合 / 未闭合 / 多个混合）；`GetLanguageDisplayName` 别名与回退；`FormatCodeBlockTitle`（闭合 / 未闭合 / 非法参数抛异常）；代码内 `## 结论` 字样不切出文本 | 纯字符串测试，不依赖 GUI / 剪贴板 / 网络；`Parse` 断言的 `Content` 为无末尾换行、行间 `\n`；**改围栏规则、语言名、标题或统计文案时同步** |
| `ScriptReviewInputTests.cs` | 30 | `NormalizeNewLines`（CRLF / 单 CR / null）；`CountLines` 9 个用例（空 / 单行 / 末尾换行 / 中间空行 / 单独换行 / CRLF）；`BuildNumberedContent`：基础前缀、两位数行号右对齐（` 1 \| l1` / `10 \| l10`）、空行 `2 \|` 无尾随空格、保留 Tab 缩进、空 / null；`Prepare`：路径 / 文件名 / 统计 / 带行号长度 / token、反斜杠路径与 CRLF 归一、空文件 0 行、空白路径抛 `ArgumentException`；`ExceedsBudget` 8,000 边界（7,996 字符单行恰好 8,000 不超、+1 超）；`FormatSummary` / `FormatLog` 精确文案、超预算提示、null 占位；`BuildPreview` 截断 + 页脚、限额内原样、空文件占位、null | 纯字符串测试，不读盘不依赖 `Selection`；**改行号格式、统计口径、摘要 / 日志 / 预览文案或预算边界时同步**；8,000 边界用例按「单行 N 字符 → 带行号长度 = 4 + N」计算 |
| `ReviewPromptTests.cs` | 8 | `System` 含角色、六类审查项（`ReviewCategories` 逐项）、四个 Schema 字段、只报有把握、行号规则、`[]`、条数上限；`SampleOutput` 能被 `ReviewResultParser.Parse` 解析为 1 条、行号 8、severity 低；`BuildUserMessage` 含行数 / 文件名 / 带行号首尾行、null 抛 `ArgumentNullException` | 断言 Prompt 文案关键字，**改 `ReviewPrompt.System` 措辞或 Schema 时同步**；样例故意不指向 `BadExample.cs` 的 4 个雷（防提示泄漏） |
| `ReviewResultParserTests.cs` | 48（17 `[Test]` + 31 `[TestCase]`） | 正常数组（条数 / 字段 / 原序 / `RawText`）、` ```json ` 围栏、前后说明文字与尾随 `[注]`、`[]` 成功 0 条、空 / 空白 / 纯文本 / 对象 / 截断 / 语法错 → 降级原因；尾逗号容忍；非对象元素与缺字段丢弃计数、全不合格降级；`line` 0 / 负 / 非数字 / 小数 → 丢弃、`"19"` 与 `19.0` → 接受；嵌套未知字段跳过；`severity` 别名 31 组（中文三档 + high/medium/low 等）；未知 severity 保留并计数；行号越界保留计数、`maxLine=0` 不校验；转义（引号 / 反斜杠 / `\n` / `\uXXXX`）；trim；空白 issue 丢弃；`GetSortedIssues` 严重度→行号稳定排序且不改原序；各计数 | 纯字符串测试，不联网；`TryExtractJsonArrayText` 直接测（围栏优先、括号配对跳过字符串内括号）；**改解析容错规则、severity 别名或降级原因文案时同步** |
| `ReviewIssueLocatorTests.cs` | 36（27 `[Test]` + 9 `[TestCase]`） | `ResolveTarget`：范围内原样、越界钳制末行、0 / 负数钳制首行、空脚本不可定位、首末行边界；`FormatLocation`（有行号 / 无效行号）；`FormatSeverityTag`（高 / 中 / 低各 3 别名、未知保留原文、空白未分级）；`FormatIssueCardText`（正常三行 / 越界追加范围提示 / 0 行不加 / null）；`FormatIssueClipboardText`（三行格式 / null）；`FormatCopyIssueLog`（位置 + 严重度 + 字符数 / null）；`FormatLocateStatus`（正常 / 越界 / 小于 1 / 空脚本）；`FormatLocateLog`（正常 / 越界 / 空脚本）；`FormatLocateFailedLog`（原因 + 位置 + 剪贴板提示 / null 原因） | 纯逻辑测试，不调用 `AssetDatabase`；`TryOpenAtLine` 真实打开脚本与跳行需在 Unity 窗口手工验收；**改行号钳制规则、卡片 / 剪贴板 / 定位状态与日志文案时同步** |
| `ReviewReportBuilderTests.cs` | 28 | `BuildTimestampedFileName`（格式 / 补零）；`BuildReport`：无结果 / 降级 / 0 条返回空、完整 Markdown 精确比较、模型段省略（null / 空白）、无解析提示时省略解析行、跳过 / 越界生成解析提示、排序（高 → 中 → 低、同行号升序）、表格竖线与换行转义、越界行不输出代码块、空行提示、`input` 为 null 降级；`BuildIssueList`（紧凑格式 / 降级与 0 条返回空 / 折平换行）；`FormatCountsSummary`（含未知严重度 / null）；`FormatExportStatus` / `FormatExportLog` / `FormatExportFailedLog`（含 null） | 纯字符串测试，不写文件不依赖 Unity；**改报告结构、表格转义、修复前后文案或导出 / 复制日志文案时同步** |
| `ReviewReportWriterTests.cs` | 5 | `TryExport`：写时间戳文件与 `review-report.md` 且内容一致、UTF-8 无 BOM、固定名覆盖而时间戳文件保留、空报告失败、空白根目录失败、非法路径失败返回中文原因 | 写系统临时目录并在 `finally` 清理；**改输出文件名、编码或失败原因文案时同步** |
| `ScriptGenerationPromptTests.cs` | 12 | `System`：角色 / 单文件单 `public class` / using / `[MenuItem]` / 禁占位符 / 确认框与 Undo 及不在 MenuItem 外自动执行 / 真实 API 与不联网不碰密钥 / 只输出一个 ```csharp 代码块；`GeneratedFolder` 与 `CodeFence` 常量；`BuildUserMessage` 含需求与目标目录、trim、`null` → `ArgumentNullException`、空白 → `ArgumentException`；`MaxTokens` 大于 1024 | 断言 Prompt 文案关键字，**改 `ScriptGenerationPrompt.System` 措辞或常量时同步** |
| `GeneratedScriptParserTests.cs` | 47 | 正常围栏脚本提取类名 / 保存路径 / 五项检查；`csharp` / `cs` / `c#` 别名；裸代码；多块优先 csharp 且含 class；CRLF 与空行；带修饰符 / 基类 / 非 public / 泛型类名；空输入 / 空代码块 / 无围栏无 class / 围栏内无 class 的失败原因；缺 `UnityEditor` / 缺 `[MenuItem]` / 无 using 的失败项数；TODO / `NotImplementedException` / 省略注释 / 占位注释 / 多处占位明细；`BuildSavePath` 合法与非法类名；清单 / 摘要 / 同名提醒 / 请求日志 / 解析日志 / 降级日志 / 输出区提示 / 复制文案 / 空需求文案；**截断返回失败并保留 `RawText`**；**大括号不配平判失败**；字符串 / 字符 / 注释内括号不误判；`HasBalancedBraces` 负深度 | 纯字符串测试，不联网不读盘；**改提取优先级、检查规则、占位符正则、失败原因或文案时同步**；`truncated = true` 必须优先生效（即使代码看起来完整）；W5-02 起摘要 / 同名提醒 / 日志 / 输出区摘要口径为「尚未保存 / 保存时会弹覆盖确认」 |
| `GeneratedScriptWriterTests.cs` | 19 | `InspectTarget`：合法路径输出完整路径与 `exists`、空根 / 空路径、绝对路径 / 盘符 / `..` / `.` / 子目录 / 非法文件名 / 前缀混淆 / 反斜杠归一；`TrySave`：新建落盘（UTF-8 无 BOM、末尾换行、自动建目录）、已存在未确认拒绝、确认覆盖替换、解析失败 / 空代码拒绝、非法路径不建目录；`BuildFileContent`（CRLF / 末尾空行）；`FormatConfirmMessage`（新文件 / 覆盖 / 检查未通过 / 空结果）、`FormatConfirmOkButton`；保存 / 取消 / 拒绝 / 失败状态与日志文案 | 写系统临时目录并在 `finally` 清理；**改目录护栏规则、落盘编码、确认框或日志文案时同步** |
| `EditorToolDefinitionsTests.cs` | 23 | 4 个工具顺序与 snake_case 名、`Find`（已知 / 未知 / 空）、`NamesText`、`SystemPrompt` 非空、每个工具的参数名 / 必填 / 类型（`position` 数组 `items.type` 与 `minItems = maxItems = 3`、`set_property` 13 项枚举）、description 足够清晰、所有参数有说明、紧凑 JSON 单行含 4 个 function、`required` 数组、枚举值、缩进版有缩进与换行、文件内容末尾单换行、`EscapeJsonString` 转义、`tools.json` 与 `BuildToolsJsonFileContent()` 逐字符一致、空名 / 重复参数名 / 工厂参数校验 | 纯字符串测试；**改 `EditorToolDefinitions` 的任意说明 / 参数 / 顺序后必须重新导出 `tools.json`，否则 `ToolsJsonFile_MatchesDefinitions` 失败** |
| `ToolCallTests.cs` | 17 | 构造 null 归一、`FormatInline`、多调用 `；` 拼接、空列表「（无）」、null 项占位、`FormatNames`、选择状态（单条 / 空）、选择日志 / 输出区摘要 / 请求日志、无 tool call 状态 / 日志 / 输出区摘要（含空 `finish_reason` → 未知）、空指令状态与日志 | 纯字符串测试；**改 `ToolCall` 文案时同步** |
| `ToolInvocationTests.cs` | 25 | 4 个工具参数解析（`position` 数字字符串、`set_property` 布尔 / 数字转文本、trim、忽略多余参数、字符串转义）；null / 未知 / 空工具名；空参数 / 非法 JSON / 非对象 / 尾随内容；缺参 / 空文本 / null 值 / 类型不符；`position` 长度 / 非数组 / 元素非数字带下标；`property` 非法枚举列出允许值；空组件名 | 纯字符串测试；**改 `ToolInvocation` 校验口径或错误文案时同步** |
| `ToolExecutionResultTests.cs` | 10 | `ToToolMessageContent`（带 / 不带 `affected`、失败 `ok:false` 无 `affected`、引号 / 反斜杠 / 换行转义）、构造 null 归一、`FormatLine` ✓ / ✗ 前缀、`FormatLog` 下标 / 工具名 / 标记、`FormatSummary`（计数、空 / null → 未执行、跳过 null 项） | 纯字符串测试；**改 tool 消息 JSON 字段或文案时同步** |
| `ToolConversationTests.cs` | 20 | system + user 顺序、空白 system 省略、assistant 消息与 `tool_calls` 数组（多调用保序、空 arguments → `{}`、null 调用占位）、tool 消息 id 与转义、`EffectiveCallId`（有 id / 兜底 `call_N`）、`ToMessagesJson` 替换 system（有 / 无原 system）、完整两轮角色顺序、`Quote` 转义、`SystemPrompt` 含继续与总结关键词、`FormatConfirmMessage`（列表 / 空参数 / 空列表）、状态与日志文案一致性；W5-05：模糊指令 Prompt 护栏、`FormatCompletedStatus/Log` 带失败个数且无失败保持原文案 | 纯字符串测试；**改 messages 结构、`SystemPrompt` 措辞、确认框或日志文案时同步** |
| `ToolExecutorTests.cs` | 18 | W5-05：测试运行器临时场景真实调用 `ToolExecutor`——`rename_objects`（加前缀 / 跳过已带前缀 / 无匹配失败 / Undo 还原）、`set_property`（static / position / 缺对象 / 非法 bool·layer·tag·数字 / 非法属性）、`add_component`（Rigidbody / 已存在不重复 / 未知组件 / 缺对象）、`create_object`（Primitive + Undo 销毁 / 未知预制体）、未知工具 / 非法参数、失败不留空 Undo 组 | 复用 EditMode 测试运行器打开的 untitled 临时场景（不能再调 `NewScene(..., Additive)`，会抛 `InvalidOperationException`）；撤销断言前先 `Undo.FlushUndoRecordObjects()`；TearDown 只销毁测试新增根物体 + `Undo.ClearAll()`（**会清空撤销栈**） |
| `LLMRequestSettingsTests.cs` | 11 | W6-01：温度 / 最大 token / 超时钳制（越界、两位小数、`NaN` 默认）、`FormatSummary` 文案、默认值与 `LLMClient` 常量一致、`EditorPrefs` 存取与越界自动钳制、`ResetToDefaults`、`CreateClient` 读取设置值、设置 0.5 / 2048 / 60 → `CreateClient` → 流式与多轮两条请求体均含 `"max_tokens":2048,"temperature":0.5}` + `FormatRequestParamsLog` 首行摘要 | 存取 `EditorPrefs` 的用例在 `finally` 里恢复原值，避免污染本机设置；可用 `EditorPrefs.GetFloat/GetInt` 读取旧值 |
| `RequestUsageLogTests.cs` | 26 | W6-02：单价表（chat / reasoner / 未知 / 含前后缀 / 空模型）、`Estimate` 计算与负数钳制、`RequestUsageRecord.Create`（服务端 usage / 无 usage 按字符粗估并标 `TokensEstimated` / usage 合计为 0 用两项之和 / 失败记 0 与 `ErrorKind` / 空模型占位 / null 抛异常）、`DescribeScenario`、`FormatDuration`（秒 / 分秒）、`FormatCost`（4 位小数 / 负数 / NaN）、`FormatSummary`（成功 / 粗估 / 未知模型 / 失败 / 重试 / null 占位）、`FormatConsoleLog`（带路径 / 写失败 / 无后缀）、`BuildJsonLine`（成功字段精确 / 失败 / 转义 / 无密钥字段） | 纯字符串 / 纯逻辑测试，不联网不写盘；**改单价表、摘要 / 日志文案或 JSON 字段顺序时同步**；`BuildJsonLine_ContainsNoSecretFields` 断言日志行不含 `key` / `authorization` / `bearer` |
| `RequestUsageWriterTests.cs` | 9 | W6-02：`ResolveLogPath`（`dataPath` → 项目根 `Logs/ai-assistant-requests.jsonl` / 空值返回空）、`TryAppend`（自动建目录并写单行 / 追加两条保序 / UTF-8 无 BOM / 文件不含密钥字段 / 空记录返回中文原因 / 空 `dataPath` 失败 / `Logs` 被同名文件占用时返回 false 不抛异常） | 写系统临时目录并在 `finally` 清理；**改日志相对路径 / 文件名或失败原因文案时同步** |

**怎么跑**：Unity 菜单 `Window → General → Test Runner` → `EditMode` → `Run All`，应为 **556 passed**。根据 `AGENTS.md` 要求，改完代码、提示文案或错误信息后**全量跑一遍**。

**扩展测试约定**：新测试放对应文件（或按新主题新建文件并在此表加行）；不读真实 Key、不写仓库目录、不依赖网络；涉及 `internal` 成员可直接调用（同一程序集 `Assembly-CSharp-Editor`）。

### 7.8 其他脚本与练习素材

| 文件 | 说明 |
|---|---|
| `docs/practice/w1-05-ask.ps1` | W1-05 PowerShell 版手动测试脚本：显式启用 TLS 1.2、`DefaultWebProxy = null` 绕系统代理、从 `UserSettings/ai-assistant.local.json` 读 Key/baseUrl/model，POST 到 `/chat/completions`。仅作历史练习，不参与 Unity 编译；配置迁到 `%APPDATA%` 后需改路径或改用环境变量 |
| `docs/practice/w1-05-ask.sh` | 同上，Git Bash 版，依赖 `curl / sed / grep`，不依赖 Python；同样只读旧版 `UserSettings` 路径 |
| `docs/practice/W1-04-review-sample.cs` | W1-04 代码审查练习素材（故意含问题的示例），不参与编译、不在 `Assets/` 下；假 Key 已改为占位文字 |
| `docs/practice/W3-01-sse-sample.txt` | W3-01 用 `curl.exe -N --noproxy "*"` 抓到的真实 SSE 原始响应（201 行 / 100 条 `data:`），只含模型回复，不含 Key |
| `docs/practice/W3-01-sse-notes.md` | W3-01 的 SSE 结构分析（首块 `role`、末块 `finish_reason`+`usage`、`[DONE]`、响应 `model` 与请求不一致等）与实现要点 |
| `docs/practice/W3-03-system-prompt-compare.md` | W3-03 有 / 无 System Prompt 对比记录：Prompt 四要素、请求体与日志对比、结构检查结果（未启用三节全缺 / 启用三节完整）与复现步骤 |
| `docs/practice/W3-04-context-pack-notes.md` | W3-04 上下文打包实测记录：选中 `AIAssistantWindow.cs` 原文 21,297 → 发送 7,955 字符、估算 4,007 / 实际 `prompt_tokens=2,409`；未带脚本 25 tokens；实现要点、复现步骤与边界（截断只留开头、token 粗估偏保守等） |
| `docs/practice/W3-05-code-block-notes.md` | W3-05 代码块解析与一键复制：验收结果、实现要点、嵌套 ScrollView 样式警告的踩坑与修复、复现步骤与边界 |
| `docs/practice/W4-01-review-input-notes.md` | W4-01 审查输入准备：行号与行数口径、`BadExample.cs` 实测（33 行 / 1,072 字符 / 带行号 1,231 字符 / 约 616 tokens）、验收步骤与设计取舍 |
| `docs/practice/W4-02-review-prompt-notes.md` | W4-02 审查 Prompt 与输出 Schema：六类审查项、JSON 字段与容错 / 降级规则、`BadExample.cs` 请求估算（1,237 tokens）、验收步骤与设计取舍 |
| `docs/practice/W4-03-review-list-notes.md` | W4-03 审查结果列表与定位：`ReviewIssueLocator` 行号钳制与文案、`AssetDatabase.OpenAsset` 跳行、卡片 / 复制交互、验收步骤与边界 |
| `docs/practice/W4-04-eval-record.md` | W4-04 埋雷脚本评测记录：去注释后 26 行版本答案表与评分口径、5 次评测结果（平均检出率 100% / 误报 0 / 行号 100% 精确）、逐轮问题明细与复现步骤 |
| `docs/practice/W4-05-export-report-notes.md` | W4-05 审查报告导出记录：报告结构、`ReviewReportBuilder` / `ReviewReportWriter` 成员、写盘约定（时间戳 + 固定名）、转义与边界、验收步骤 |
| `docs/practice/W5-01-gen-script-notes.md` | W5-01 自然语言生成脚本记录：生成 Prompt 与五项检查、`ScriptGenerationPrompt` / `GeneratedScriptResult` / `GeneratedScriptParser` 成员、截断修正（`finish_reason` / `max_tokens=4096` / 括号配平）、3 次真实试跑与截断实测、验收步骤与边界 |
| `docs/practice/W5-02-save-guard-notes.md` | W5-02 生成脚本写入文件与安全护栏记录：`GeneratedScriptWriter` 两道目录护栏与落盘约定、窗口保存链路（护栏 → 确认 → 落盘 → 刷新）、界面修正（说明折叠 / 外层滚动 / 输出区高度与「已到最底部」提示）、离线校验、验收步骤与边界 |
| `docs/practice/W5-03-tool-schema-notes.md` | W5-03 工具 Schema 与 `tool_calls` 解析记录：4 个工具定义与 Schema 约束、`tools.json` 导出与比对、`LLMClient` 请求体与响应解析、真实接口两轮 5 条指令试跑结果、验收步骤与边界 |
| `docs/practice/W5-04-tool-executor-notes.md` | W5-04 本地工具执行器与多轮回调记录：`ToolArguments` / `ToolInvocation` / `ToolExecutionResult` / `ToolConversation` / `ToolAgentPrompt` / `ToolExecutor` 成员、4 个工具执行与 Undo 护栏、多轮 messages 与确认框、真实接口 3 轮试跑（含初版 Prompt 未完成就停的发现）、离线校验 122 项、验收步骤与边界 |
| `docs/practice/W5-05-e2e-failure-notes.md` | W5-05 端到端测试与失败护栏记录：5 条自然语言指令真实接口试跑 5/5 明细、模糊指令护栏与失败计数文案、`ToolExecutor` 失败 / 异常回滚 Undo 组与 `tag` 预校验、`ToolExecutorTests` 18 个与运行器临时场景踩坑、无头 Unity 489/489 验证、设计取舍与边界 |
| `docs/demo/README.md` | W5-06 demo v1 脚本与录制清单：3 句旁白、60–90 秒分镜时间轴（可选失败护栏 / 生成脚本镜头）、录制前准备、录制与剪辑步骤、检查清单；视频文件 `docs/demo/demo-v1.mp4` 需九思本机录制（12-31 决定暂时跳过，不阻塞第 6 周） |
| `tools.json`（仓库根） | W5-03 工具 Schema 导出（4 个工具，缩进版，5,416 字节 / 4,026 字符）；由 `EditorToolDefinitions.BuildToolsJsonFileContent()` 生成，与代码逐字符比对 |
| `Assets/Scripts/Test/BadExample.cs` | W4-01/W4-04 代码审查评测用埋雷脚本（运行时程序集，当前 26 行 / 673 字符）：4 雷 = `public float moveSpeed` 命名 / 可见性（L8）、`_target` 未判空（L14）、`Update` 每帧 `new List`（L16）、每帧 `GetComponent`（L19）；**W4-04 已去掉「雷 N」/ 类头答案注释，后续不要加回** |

### 7.9 `SseParser.cs`（SSE 增量解析器）

- **位置 / 命名空间**：`Assets/Editor/Core/SseParser.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public sealed class SseParser`；同文件还有 `public enum SseEventKind { Delta, Done }`、`public sealed class SseEvent`（`Kind`、`Text`，工厂 `Delta(text)` / `Done()`）
- **职责**：把网络任意切分的字节流，按 SSE 协议拼成「增量文本 / 结束」事件，并收集 `usage`、`finish_reason` 与错误信息。纯逻辑、不碰网络与 UI，便于 EditMode 单测。
- **依赖**：`System`（`Array.IndexOf`、`Buffer.BlockCopy`）、`System.Text.Encoding`、`UnityEngine.JsonUtility`。

**关键成员**：

| 成员 | 类型 | 说明 |
|---|---|---|
| `IsDone` | `bool`（只读） | 是否已收到 `[DONE]`；为 true 后 `Feed` 直接返回空列表 |
| `HasError` / `IsApiError` / `ErrorMessage` | `bool` / `bool` / `string`（只读） | 是否出错；错误来自接口 `error` 对象（true）还是本地非法 JSON（false）；错误说明 |
| `FinishReason` | `string`（只读） | `choices[0].finish_reason`，如 `stop`、`length` |
| `HasUsage` / `PromptTokens` / `CompletionTokens` / `TotalTokens` | `bool` / `int` ×3（只读） | 最后一块携带的 token 统计 |
| `Feed(byte[] data, int length)` | `List<SseEvent>` | 字节追加到内部缓冲，按 `0x0A` 切行，只处理 `data:` 行；返回本次新解析事件 |
| `Complete()` | `List<SseEvent>` | 响应流结束时调用：解析没有换行符结尾的最后一行并清空缓冲 |
| `ProcessLine(buffer, start, length, events)` | private | 整行按 UTF-8 解码后 `Trim`；忽略空行、`:` 注释、非 `data:` 行；`[DONE]` → `Done`；否则 `JsonUtility.FromJson<StreamChunk>` |
| 内部 DTO | `private sealed class` | `StreamChunk { choices[], usage, error }`、`StreamChoice { delta, finish_reason }`、`StreamDelta { role, content }`、`StreamUsage`、`StreamError`（字段名与接口 JSON 一致） |

**调用关系**：
- 谁调用它：`SseDownloadHandler.ReceiveData` → `Feed`；`CompleteContent` → `Complete`。
- 它调用谁：`JsonUtility.FromJson`；不调用任何项目内类型。

**维护注意**：
- 必须**按字节缓冲、整行解码**：不能在 `Feed` 里直接 `Encoding.UTF8.GetString(data)`（汉字 3 字节被切开会出现 `�`）。
- 收到 `[DONE]` 后同一批里剩余字节要丢弃（`lineStart = _bufferLength`），不要在下一批里继续解析。
- 新增字段（如 `reasoning_content`）时：在 `StreamDelta` 加字段并在 `ProcessLine` 里取用，同时补测试与本表。

### 7.10 `SseDownloadHandler.cs`（流式下载处理器）

- **位置 / 命名空间**：`Assets/Editor/Core/SseDownloadHandler.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`internal sealed class SseDownloadHandler : DownloadHandlerScript`
- **职责**：作为 `UnityWebRequest.downloadHandler` 传给流式请求。`ReceiveData` 收到分块字节后：累计字节数、保存前 4KB 原文、喂给 `SseParser`、把事件放入队列；由 `LLMClient` 在主线程取走分发。
- **依赖**：`UnityEngine.Networking.DownloadHandlerScript`、`System.Collections.Generic`、同层 `SseParser` / `SseEvent`。

**关键成员**：

| 成员 | 类型 | 说明 |
|---|---|---|
| 构造函数 | `SseDownloadHandler() : base(new byte[4096])` | 预分配接收缓冲，让 Unity 更频繁地回调 `ReceiveData`，首字更快显示 |
| `ReceivedBytes` | `long`（只读，加锁） | 累计收到字节数；`LLMClient` 用它判断是否还有新数据到达（空闲超时） |
| `IsDone` / `HasError` / `IsApiError` / `ErrorMessage` / `FinishReason` | 只读（加锁转发） | 转发 `SseParser` 的状态，供 `HandleStreamResponse` 判定 |
| `PromptTokens` / `CompletionTokens` / `TotalTokens` | `int`（只读，加锁转发） | 转发 `SseParser` 的用量 |
| `RawText` | `string`（只读，加锁） | 前 4KB 原始字节按 UTF-8 解码；HTTP 错误时给 `TryExtractErrorMessage` 用 |
| `ReceiveData(byte[] data, int dataLength)` | `protected override bool` | `lock (_gate)` 内更新字节数、拷贝原文、`_pendingEvents.AddRange(_parser.Feed(...))`；始终返回 true |
| `CompleteContent()` | `protected override void` | `lock (_gate)` 内 `_pendingEvents.AddRange(_parser.Complete())` |
| `DrainEvents()` | `List<SseEvent>`（加锁） | 取走并清空待分发事件；无事件时返回空列表 |

**调用关系**：
- 谁调用它：`LLMClient.SendStreamOnceAsync` 创建并交给 `BuildRequest`；逐帧循环调用 `DrainEvents`，读取 `ReceivedBytes` 等属性。
- 它调用谁：`SseParser.Feed` / `Complete` 与各只读属性。

**维护注意**：
- `DownloadHandlerScript` 不再把 `downloadHandler.text` 当完整响应；错误路径一律用 `RawText` 提取 `error.message`。
- 所有跨线程共享状态（`_parser`、`_pendingEvents`、`_rawBuffer`）的读写都在 `_gate` 锁内；新增成员保持同样约定。
- 不要在这里直接回调 UI 或 `Repaint()`：UI 更新必须发生在 `LLMClient` 的主线程分发阶段。

### 7.11 `SystemPrompt.cs`（System Prompt 与输出结构校验）

- **位置 / 命名空间**：`Assets/Editor/Core/SystemPrompt.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public static class SystemPrompt`
- **职责**：提供默认 System Prompt 文本、固定三节标题常量、以及按标题校验回复结构的纯函数；不碰网络、不碰 UI、不拼请求体。
- **依赖**：`System`、`System.Collections.Generic`（无 Unity 依赖）。

**常量与静态字段**：

| 成员 | 值 / 说明 |
|---|---|
| `ConclusionHeading` | `"## 结论"` |
| `CodeHeading` | `"## 代码"` |
| `NotesHeading` | `"## 注意事项"` |
| `CodeFence` | `"```csharp"`（约定所有代码放在该代码块内） |
| `SectionHeadings` | `string[]`：三节标题按输出顺序排列 |
| `Default` | 643 字符 System Prompt：角色与背景 → `【回答范围】` → `【硬约束】` → `【输出格式】`（对应第 1 周四要素模板） |

**方法**：

| 方法 | 说明 |
|---|---|
| `HasExpectedStructure(reply)` | `FindMissingSections(reply).Length == 0` |
| `FindMissingSections(reply)` | 依次 `IndexOf` 三节标题；缺失或出现位置早于上一节（顺序不对）则记入结果，返回去掉 `## ` 前缀的节名（`结论` / `代码` / `注意事项`）；结构完整返回空数组；null / 空串返回三节全缺 |

**调用关系**：
- `AIAssistantWindow.SendAsync` 按开关把 `Default` 作为 `systemPrompt` 传给 `LLMClient.SendChatStreamAsync`，成功后调用 `FindMissingSections(result.Content)` 打印结构检查日志。
- `SystemPromptTests` 直接校验常量内容与校验函数。

**维护注意**：
- 改 `Default` 文案（尤其三节标题）时同步：标题常量、`SystemPromptTests` 断言、`docs/practice/W3-03-system-prompt-compare.md`；标题只保留在常量里，不要在各处手写字符串。
- 新增第四节或调整顺序时同步 `FindMissingSections` 的遍历顺序与测试。
- 不要在 `Default` 里写某一次的具体问题；它只写长期人设、范围和格式，具体任务放 user message。
- 提示词里的「不要伪代码 / TODO / 省略」与 `AGENTS.md` 红线「不写占位代码」一致，改红线时同步检查。

### 7.12 `ContextPacker.cs`（上下文打包）

- **位置 / 命名空间**：`Assets/Editor/Core/ContextPacker.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public static class ContextPacker`（嵌套 `public sealed class PackedScript`）
- **职责**：把一个选中的 `.cs` 脚本按预算打包成 user message 的一段上下文；纯逻辑与 Unity 选中读取分开放，纯逻辑可直接单测。
- **依赖**：`System`、`System.Globalization`、`System.IO`、`System.Text`、`UnityEditor`（`Selection` / `AssetDatabase`）、`UnityEngine`（`Application.dataPath`）。仅 `TryReadSelectedScript` 用到 Unity API。

**常量**：

| 成员 | 值 / 说明 |
|---|---|
| `MaxScriptChars` | `8000`：单文件最多发送的字符数（默认预算） |
| `CharsPerToken` | `2`：token 粗估口径（约 2 字符 ≈ 1 token，偏保守） |
| `SelectedScriptHeader` / `QuestionHeader` | `【选中脚本】` / `【问题】`：拼接后 user message 的段落标记 |
| `TruncatedCodeCommentPrefix` | `// ...（已截断：`：代码块末尾截断注释前缀 |

**`PackedScript`（打包结果，只读属性）**：

| 属性 | 说明 |
|---|---|
| `AssetPath` | Asset 路径（如 `Assets/Editor/UI/AIAssistantWindow.cs`） |
| `Content` | 实际发送的脚本正文（未截断 = 原文；截断 = 原文前缀） |
| `OriginalChars` / `MaxChars` / `UsedChars` | 原文字符数 / 本次预算 / 实际发送字符数（`Content.Length`） |
| `Truncated` / `OmittedChars` | 是否截断（`OriginalChars > UsedChars`）/ 未发送字符数 |
| `EstimatedTokens` | `EstimateTokens(UsedChars)` |

**方法**：

| 方法 | 说明 |
|---|---|
| `IsCSharpScriptPath(assetPath)` | 忽略大小写判断是否以 `.cs` 结尾；空 / 文件夹 / 其他扩展名返回 false |
| `EstimateTokens(charCount)` | `charCount <= 0 → 0`；否则 `(charCount + 1) / 2`（向上取整） |
| `Pack(assetPath, sourceText, maxChars = 8000)` | 纯函数：超限时截到 `maxChars` 内，尽量回退到最近 `\n`（位置 ≥ `maxChars / 2` 才回退）；`assetPath` 空白抛 `ArgumentException`、`maxChars <= 0` 抛 `ArgumentOutOfRangeException` |
| `BuildUserMessage(script, question)` | 拼 user message：说明 + `【选中脚本】路径（用量[、截断信息]）` + ```` ```csharp ```` 代码块（正文 + 截断注释）+ `【问题】` + trim 后的问题；`script` 为 null 抛 `ArgumentNullException` |
| `FormatUsage(script)` | 用量文案：`x,xxx / 8,000 字符（约 x,xxx tokens）`，截断时追加 `；原文 N 字符，已截断 M 字符` |
| `EstimateInputTokens(systemPromptChars, script, question)` | 整条请求输入粗估：`(System Prompt + 脚本正文 + 问题) / 2` 向上取整 |
| `TryReadSelectedScript(out script, out error)` | Unity API：`Selection.activeObject` → `AssetDatabase.GetAssetPath` → 文件夹 / 非 `.cs` 校验 → 读盘 → `Pack`；失败返回 false 与中文原因，不抛异常 |
| `AssetPathToFullPath(assetPath)`（private） | `Assets/...` 拼到 `Application.dataPath` 下；其他路径按原样 `Path.GetFullPath` |

**调用关系**：
- `AIAssistantWindow.RefreshSelectedScript`（随 `OnEnable` / `Selection.selectionChanged`）调用 `TryReadSelectedScript` 刷新展示缓存；`DrawContextStatus` 用 `FormatUsage` / `EstimateInputTokens` 拼提示。
- `AIAssistantWindow.SendAsync` 在发送时再次 `TryReadSelectedScript`，成功则 `BuildUserMessage` 覆盖 `prompt`；成功后 `FormatContextLog` 打印估算与实际 `usage.prompt_tokens`。
- `ContextPackerTests` 只测纯逻辑；`Selection` / 读盘部分在 Unity 窗口中手工验收。

**维护注意**：
- 改预算 `MaxScriptChars` 或 token 口径 `CharsPerToken` 时同步：`ContextPackerTests`（断言里的 `8,000` / `4,000` 等）、`docs/practice/W3-04-context-pack-notes.md`、窗口提示文案。
- 改拼接模板（`SelectedScriptHeader` / `QuestionHeader` / 截断注释）时同步 `BuildUserMessage` 测试与 `docs/ARCHITECTURE.md §6.9` 示例。
- `TryReadSelectedScript` 不要抛异常给 UI；新增失败分支时保持「原因可读 + 不阻塞发送」。
- 不要在 Core 里新增对 `AIAssistantWindow` 的引用（保持 Core 不依赖 UI）；截断策略升级（如按方法选段）应保持 `Pack` / `BuildUserMessage` 的纯函数签名或新增重载，避免破坏测试。

### 7.13 `CodeBlockParser.cs`（输出区代码块解析）

- **位置 / 命名空间**：`Assets/Editor/Core/CodeBlockParser.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public static class CodeBlockParser`；嵌套 `public sealed class OutputSegment`
- **职责**：把输出区文本按 ` ``` ` 围栏切成「普通文本 / 代码块」片段（含流式未闭合块），提供语言显示名、代码块标题与验收统计文案。纯字符串逻辑，不碰 UI / 剪贴板 / 网络。
- **依赖**：`System`、`System.Collections.Generic`、`System.Text`（无 Unity 依赖）。

**常量**：

| 成员 | 值 / 说明 |
|---|---|
| `Fence` | `"```"`：围栏标记（三个反引号） |

**`OutputSegment`（片段，读写属性）**：

| 属性 | 类型 | 说明 |
|---|---|---|
| `IsCode` | `bool` | true = 代码块；false = 围栏外普通文本 |
| `Content` | `string` | 普通文本：原文（保留换行，去 `\r`）；代码块：代码正文（不含围栏行与语言标记，行间 `\n` 连接，无末尾换行） |
| `Language` | `string` | 仅代码块：起始围栏后的语言标记（去空白，如 `csharp` / `cs`，空串 = 未写） |
| `IsClosed` | `bool` | 仅代码块：是否遇到结束围栏；流式中 / 停止 / 截断时为 false；普通文本段恒为 true |
| `LineCount` | `int` | 仅代码块：代码行数（空代码为 0） |

**方法**：

| 方法 | 说明 |
|---|---|
| `Parse(output)` | 空 / null → 空列表；逐行扫描：行 `Trim` 后以 ` ``` ` 开头 = 起始围栏（允许缩进，剩余为 `Language`）；代码块内整行 `Trim` 后恰好等于 ` ``` ` 才闭合；起始后到文本结束未闭合 → 产出 `IsClosed=false` 的代码段；每行去末尾 `\r`；最后一行无 `\n` 也参与解析；交替产出文本段 / 代码段（不出现相邻代码段） |
| `ExtractCodeBlocks(output)` | 只取 `IsCode == true` 的片段（按出现顺序），供统计与测试使用 |
| `GetLanguageDisplayName(language)` | 空 / 空白 → `代码`；`cs` / `c#` / `csharp` → `C#`；`js` / `javascript` → `JavaScript`；`ts` / `typescript` → `TypeScript`；`json` → `JSON`；`xml` → `XML`；`sh` / `bash` / `shell` → `Shell`；`hlsl` / `shader` / `cg` → `Shader`；其余原样返回（去空白） |
| `FormatCodeBlockTitle(index, block)` | 标题文案：`{语言} 代码块 #{index} · {LineCount} 行 · {Content.Length} 字符`，未闭合追加 ` · 未闭合`；`block` 非代码块 / null 抛 `ArgumentException`，`index < 1` 抛 `ArgumentOutOfRangeException` |
| `DescribeCodeBlocks(reply)` | 无块 → `未发现代码块`；否则 `共 N 个代码块（均已闭合）` / `共 N 个代码块（其中 M 个未闭合）` 后接 `，共 X 字符` |

**调用关系**：
- `AIAssistantWindow.AppendOutput` / `OnEnable` 调用 `Parse` 刷新 `_outputSegments`；`DrawOutputArea` 遍历片段，代码段调 `DrawCodeBlock`，标题用 `FormatCodeBlockTitle`、语言名用 `GetLanguageDisplayName`（经 `FormatCopyLog`）；`SendAsync` 成功后用 `DescribeCodeBlocks(result.Content)` 打印验收日志。
- `CodeBlockParserTests` 18 个测试 + `AIAssistantWindowTests.FormatCopyLog` 2 个直接校验纯逻辑。

**维护注意**：
- 改围栏识别规则（起始 / 结束 / 未闭合 / 行内反引号 / CRLF）时同步 `CodeBlockParserTests` 与 `docs/practice/W3-05-code-block-notes.md`。
- 改 `GetLanguageDisplayName` 映射时同步窗口标题 / 复制日志文案测试与 `DescribeCodeBlocks` 无关（后者只看数量与闭合）。
- `OutputSegment.Content` 是「复制进剪贴板的原始内容」：不要在 `Parse` 里做 Tab 替换、折行或高亮标记（这些是窗口展示层的事，`DrawCodeBlock` 里用 `displayCode` 单独处理）。
- 新增片段类型 / 字段时保留 `IsCode=false` 文本段的 `IsClosed=true` 约定，并检查窗口 `DrawOutputArea` 的分支与 `DescribeCodeBlocks` 统计。
- 不要在 Core 里引用 `AIAssistantWindow` 或 `UnityEditor.GUI` 类型（保持纯逻辑可单测）。

### 7.14 `ScriptReviewInput.cs`（审查输入准备）

- **位置 / 命名空间**：`Assets/Editor/Core/ScriptReviewInput.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public static class ScriptReviewInput`；嵌套 `public sealed class ReviewInput`
- **职责**：W4-01 代码审查输入准备——从选中 `.cs` 读取**全文**（不截断），转成带行号文本（`N | 原文`，行号右对齐、空行 `N |`），统计行数 / 字符数 / token 粗估，提供窗口摘要、Console 验收日志与折叠预览文案。纯逻辑不依赖 Unity API，读盘只经 `TryReadSelectedScript`。
- **依赖**：`System`、`System.Collections.Generic`、`System.Globalization`、`System.Text`；调用 `ContextPacker.TryReadSelectedScriptText` 与 `ContextPacker.EstimateTokens` / `MaxScriptChars`（无直接 `UnityEditor` 引用）。

**常量**：

| 成员 | 值 / 说明 |
|---|---|
| `LineNumberSeparator` | `" \| "`：行号与正文之间的分隔（实际拼接用 `"N \| 原文"`，空行只写 `"N \|"`） |
| `DefaultPreviewLines` | `10`：窗口折叠预览默认显示的最大行数 |

**`ReviewInput`（不可变视图，只读属性）**：

| 属性 | 类型 | 说明 |
|---|---|---|
| `AssetPath` / `FileName` | `string` | 归一化后的 Asset 路径 / 路径末段文件名 |
| `Content` | `string` | 换行归一化为 `\n` 后的原文（未截断） |
| `NumberedContent` | `string` | 带行号文本（每行 `N \| 原文`，行间 `\n`，无末尾换行） |
| `LineCount` | `int` | 总行数（空文本 0 行；末尾换行不额外加行） |
| `CharCount` / `NumberedCharCount` | `int` | 原文字符数 / 带行号文本字符数 |
| `EstimatedTokens` | `int` | `ContextPacker.EstimateTokens(NumberedCharCount)`（2 字符 ≈ 1 token，向上取整） |
| `ExceedsBudget` | `bool` | `NumberedCharCount > ContextPacker.MaxScriptChars`（8,000）：只提示、不截断 |

**方法**：

| 方法 | 说明 |
|---|---|
| `NormalizeNewLines(text)` | `\r\n`、`\r` → `\n`；null / 空 → `""` |
| `CountLines(text)` | 行数口径：空 0 行；末尾换行不加行（`"a\nb\n"` → 2）；中间空行照算；`"\n"` → 1 |
| `BuildNumberedContent(text)` | 每行 `N \| 原文`；行号按总行数位数右对齐（1~9 行宽 1，10~99 行宽 2）；空行只写 `N \|`；保留 Tab / 缩进；空文本 → `""` |
| `Prepare(assetPath, sourceText)` | 纯函数：归一化路径（`\\` → `/`）与换行 → 拆文件名 → 生成带行号文本与统计；`assetPath` 空白抛 `ArgumentException`，`sourceText` null 按空处理 |
| `FormatSummary(input)` | 窗口摘要：`审查输入：{路径}` + `文件名：… ｜ 总行数：… 行 ｜ 字符数：… 字符 ｜ 带行号后：… 字符（约 … tokens）`；`ExceedsBudget` 追加超预算提示；null → `审查输入：未准备` |
| `FormatLog(input)` | Console 日志：`[AI 助手] 审查输入：{路径}；文件名 {文件名}；总行数 {N} 行；字符数 {M} 字符；带行号后 {K} 字符（约 {T} tokens）。`；`ExceedsBudget` 追加 `已超过上下文打包预算（8,000 字符），未截断。`；null → `[AI 助手] 审查输入：未准备。` |
| `BuildPreview(input, maxLines = 10)` | 带行号文本前 `maxLines` 行 + `…（其余 X 行未显示，共 Y 行）`；空文件 → `（空文件，0 行）`；null → `""`；`maxLines <= 0` → `""` |
| `TryReadSelectedScript(out input, out error)` | Unity API：调用 `ContextPacker.TryReadSelectedScriptText` 取全文（错误文案与 W3-04 相同）→ `Prepare`；失败返回 false，不抛异常 |
| `ExtractFileName(path)` / `SplitNormalizedLines(normalized)`（private） | 取路径末段；按 `\n` 切行并去掉末尾换行产生的空尾项（`CountLines` 与 `BuildNumberedContent` 共用同一口径） |

**调用关系**：
- `AIAssistantWindow.RefreshReviewInput`（随 `OnEnable` / `Selection.selectionChanged` / `RefreshSelectedScript`）调用 `TryReadSelectedScript` 刷新 `_reviewInput` / `_reviewError`；`DrawReviewInputArea` 用 `FormatSummary` / `BuildPreview` 绘制；W4-01 的 `PrepareReviewInput` 用 `FormatLog` 打 Console 日志，W4-02 起由 `ReviewSelectedScript` / `ReviewSelectedScriptAsync` 在发起审查请求前打印 `FormatLog`。
- `ScriptReviewInputTests` 30 个覆盖全部纯逻辑；`Selection` 读盘与界面需在 Unity 窗口手工验收（记录见 `docs/practice/W4-01-review-input-notes.md`）。

**维护注意**：
- 行号格式（`N | 原文`、对齐、空行）与统计口径改动时同步 `ScriptReviewInputTests` 与 `docs/practice/W4-01-review-input-notes.md`；W4-02 的审查 Prompt 与 JSON `line` 字段以本类的行号口径为准（第 i 行 = `i`，1 起）。
- 改摘要 / 日志 / 预览文案时同步 `ScriptReviewInputTests`；错误原因不在本类维护（统一走 `ContextPacker.TryReadSelectedScriptText`）。
- 不要在本类做截断或清洗（如去掉「雷 N」注释）；它们属于审查 Prompt 设计（W4-02）与评测预处理（W4-04）。
- `ExceedsBudget` 按带行号文本长度判断（真正发给模型的文本），不是原文字符数。

---

### 7.15 `ReviewPrompt.cs`（审查专用 Prompt 与 Schema）

- **位置 / 命名空间**：`Assets/Editor/Core/ReviewPrompt.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public static class ReviewPrompt`
- **职责**：W4-02 审查专用 Prompt——`System`（角色「资深 Unity 客户端工程师」+ 六类审查项 + 硬约束 + 纯 JSON 数组 Schema + 1 条不泄露答案的样例）、条数上限 `MaxIssues`、字段名常量、`BuildUserMessage`（行号说明 + 文件路径 + 带行号全文）。
- **依赖**：仅 `System`、`System.Globalization`、`System.Text` 与同层 `ScriptReviewInput.ReviewInput`；**不依赖** `SystemPrompt`、`LLMClient`、UI。

**常量 / 静态成员**：

| 成员 | 值 / 说明 |
|---|---|
| `MaxIssues` | `8`：写入 Prompt 的条数上限（控制输出长度，降低 `max_tokens=1024` 截断概率） |
| `ReviewCategories` | `GC/内存`、`空引用`、`性能`、`命名与可读性`、`Unity 生命周期`、`热更边界`（六类固定审查项，顺序即 Prompt 编号顺序） |
| `FieldLine` / `FieldSeverity` / `FieldIssue` / `FieldSuggestion` | `"line"` / `"severity"` / `"issue"` / `"suggestion"`（与 `ReviewIssue` 属性对应；解析器按常量取字段名） |
| `SampleOutput` | 单条示例 `[{"line": 8, "severity": "低", "issue": "字段 isReady 为 public…", "suggestion": "改为 [SerializeField] private bool _isReady;…"}]`——**不指向 `BadExample.cs` 的 4 个雷**，防提示泄漏 |
| `System` | 1,145 字符：角色 →【审查项】六条 →【硬约束】（只报有把握 / 必须引用左侧行号整数 `N` / issue 写清问题与原因 / suggestion 可直接落地 / severity 仅「高」「中」「低」及含义 / 按严重度排序最多 8 条 / 各 ≤ 80 字 / 不猜上下文）→【输出格式】（只输出一个 JSON 数组、不包围栏不解释、四字段、无问题输出 `[]`、示例） |

**方法**：

| 方法 | 说明 |
|---|---|
| `BuildUserMessage(input)` | `请审查下面的 Unity C# 脚本（共 N 行）。每行左侧的 `N \| ` 是行号，请直接引用这些行号定位问题。\n文件：{AssetPath}\n\n{NumberedContent}`；`input == null` 抛 `ArgumentNullException`；不截断 |

**调用关系**：
- `AIAssistantWindow.ReviewSelectedScriptAsync` 用 `ReviewPrompt.System` 作为 systemPrompt、`BuildUserMessage(input)` 作为 prompt 调用 `LLMClient.SendChatStreamAsync`；`FormatReviewRequestLog` 用 `System.Length` 估算 tokens。
- `ReviewResultParser` 用字段常量读取 Schema 字段；`ReviewPromptTests` 8 个覆盖 Prompt 要素与样例可解析。

**维护注意**：
- 改审查项、硬约束、Schema 或示例文字时同步 `ReviewPromptTests` 与 `docs/practice/W4-02-review-prompt-notes.md`；
- 示例必须保持与 `BadExample.cs` 的 4 个雷无关（防评测提示泄漏）；
- 不要把 `SystemPrompt.Default` 的三节 Markdown 约定混进审查 Prompt（输出必须是纯 JSON 数组，窗口不做三节结构检查）；
- 调 `ReviewPrompt.System` 长度会改变窗口日志与估算 tokens（`FormatReviewRequestLog` 动态读 `System.Length`，测试只断言模式不断言具体字符数）。

---

### 7.16 `CodeReviewResult.cs`（审查结果模型与严重度）

- **位置 / 命名空间**：`Assets/Editor/Core/CodeReviewResult.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public static class ReviewSeverity`、`public sealed class ReviewIssue`、`public sealed class CodeReviewResult`
- **职责**：W4-02 审查结果的数据模型——severity 归一与排序权重、单条问题四字段、一次审查的成功 / 降级状态、统计计数与稳定排序（供 W4-03 列表 UI）。
- **依赖**：仅 `System.Collections.Generic`；无 Unity 引用。

**`ReviewSeverity`**：

| 成员 | 说明 |
|---|---|
| `High` / `Medium` / `Low` | `"高"` / `"中"` / `"低"` |
| `Normalize(raw)` | 归一：`高`、`high / critical / severe / blocker`、`严重` → 高；`中`、`medium / moderate / warning / warn`、`中等 / 警告` → 中；`低`、`low / minor / info / information / suggestion`、`轻微 / 提示 / 建议` → 低（忽略大小写与首尾空白）；空白 → `""`；无法识别 → **返回原文（trim）**，不丢字段 |
| `GetRank(severity)` | 高 0、中 1、低 2、无法识别 3（`GetSortedIssues` 用） |

**`ReviewIssue`**（只读属性，构造函数 `(line, severity, issue, suggestion)`，null 字符串按空处理）：`Line`（1 起，对应带行号文本的 N）、`Severity`（已归一或原文）、`Issue`、`Suggestion`。

**`CodeReviewResult`**：

| 成员 | 说明 |
|---|---|
| `IsSuccess` / `IsFallback` | 解析成功 / 已降级（`IsFallback == !IsSuccess`） |
| `Issues` | 问题列表（永不为 null；顺序与模型输出一致；失败时为空列表） |
| `RawText` | 模型原始回复（成功与失败都保留；失败时用于降级纯文本展示） |
| `Error` | 解析失败的中文原因（成功时 `""`） |
| `InvalidItemCount` | 因字段不全 / 行号非法被丢弃的条目数 |
| `LineOutOfRangeCount` / `MaxLine` | 行号超出脚本总行数（仍保留在 `Issues`）的条数 / 校验用总行数（0 = 未启用） |
| `Count` / `HighCount` / `MediumCount` / `LowCount` / `UnknownSeverityCount` | 条数与各严重度计数（`UnknownSeverityCount` = 无法归一为高 / 中 / 低的条数） |
| `Success(issues, rawText, invalidItemCount, lineOutOfRangeCount, maxLine)` | 静态构造成功结果（issues 为 null 按空；负数计数按 0） |
| `Fallback(rawText, error)` | 静态构造降级结果（error 为空时用 `未知原因`） |
| `GetSortedIssues()` | 返回新列表：严重度 高 → 中 → 低 → 无法识别，同级按行号升序；插入排序（≤ 8 条，稳定、不分配 LINQ）；不修改 `Issues` |

**维护注意**：`Issues` 保持模型原序、排序只通过 `GetSortedIssues()`；新增 severity 别名同步 `ReviewResultParserTests` 的别名 `[TestCase]`；`CodeReviewResult` 的字段 / 计数改动同步 `ReviewResultParserTests`（覆盖于解析器测试）。

---

### 7.17 `ReviewResultParser.cs`（审查回复容错解析）

- **位置 / 命名空间**：`Assets/Editor/Core/ReviewResultParser.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public static class ReviewResultParser`；私有嵌套 `JsonCursor`（最小 JSON 游标）
- **职责**：W4-02 把模型回复解析为 `CodeReviewResult`——提取 JSON 数组（剥围栏 / 前后说明文字）、逐条校验字段、跳过非法条目、`line` 与 `severity` 容错、`[]` 视为成功 0 条、失败返回降级结果（保留原文 + 中文原因）。
- **依赖**：`System`、`System.Collections.Generic`、`System.Globalization`、`System.Text` 与同层 `CodeReviewResult` / `ReviewIssue` / `ReviewSeverity` / `ReviewPrompt` 字段常量；**不依赖 `JsonUtility`**（顶层数组限制、类型不匹配行为不直观、需离线可测）。

**公开方法**：

| 方法 | 说明 |
|---|---|
| `Parse(reply, maxLine = 0)` | 主入口（流程见 [§6.12](#612-审查请求与结果解析w4-02)）；`maxLine > 0` 时统计 `line > maxLine` 的条数（保留条目） |
| `TryExtractJsonArrayText(reply, out arrayText, out error)` | 纯字符串提取：先取第一个 ` ``` ` 围栏正文（围栏内有 `[` 时），再找第一个 `[` 并按括号配对（跳过字符串字面量与转义）找到对应 `]`；失败返回 `回复为空` / `未找到 JSON 数组（应以 [ 开头）` / `JSON 数组未闭合（可能回复被截断）` |

**内部实现要点**：

- `JsonCursor`：仅覆盖 JSON 子集——字符串（`\" \\ \/ \b \f \n \r \t \uXXXX`）、数字（整数 / 小数 / 指数）、对象、数组、`true / false / null`；对象与数组容忍末尾多余逗号；
- `TryReadIssue`：仅接受对象且 `line` 为正整数、`severity / issue / suggestion` 为非空字符串（`issue / suggestion` trim）；未知字段与嵌套值 `SkipValue` 递归跳过；非对象元素同样跳过并计为非法；
- `TryReadLineNumber`：接受整数、值为整数的浮点（`19.0` / `1.9e1`，误差 < 1e-9）与数字字符串（`"19"`）；`19.5` / `"abc"` / 越界数值 / 非数字类型 → 返回 false（条目丢弃）；负数与 0 由 `TryReadIssue` 的 `line <= 0` 校验拒绝；
- 语法错误一律抛 `FormatException`，由 `Parse` 捕获后转 `Fallback`（`JSON 解析失败：…`）；
- 数组非空且全部条目不合格 → `Fallback`（避免显示成「0 条问题」误导用户）；`[]` → `Success` 0 条。

**调用关系**：`AIAssistantWindow.ReviewSelectedScriptAsync` 成功后调 `Parse(result.Content, input.LineCount)`；`AIAssistantWindowTests` 用 `Parse` 构造输入验证日志 / 提示文案；`ReviewPromptTests` 用 `Parse(ReviewPrompt.SampleOutput)` 验证样例。

**维护注意**：
- 这不是完整 JSON 解析器：不支持注释、单引号字符串、`NaN` / `Infinity` 等非标准扩展，不要用它解析一般 JSON；
- 改字段校验规则、容错行为或降级原因文案时同步 `ReviewResultParserTests` 与 `docs/practice/W4-02-review-prompt-notes.md`；
- 新增 Schema 字段时同步 `ReviewPrompt` 字段常量、`ReviewIssue`、`JsonCursor.TryReadIssue` 与 Prompt 文案（三处一致）；
- 降级必须保留 `raw`（原始回复）给上层展示，不要返回空 `RawText`。

---

### 7.18 `ReviewIssueLocator.cs`（审查问题定位与复制）

- **位置 / 命名空间**：`Assets/Editor/Core/ReviewIssueLocator.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public static class ReviewIssueLocator`；同文件 `public readonly struct LineTarget`
- **职责**：W4-03 审查结果列表的定位 / 复制支撑——把问题行号解析 / 钳制为可跳转目标（`LineTarget`）、生成卡片 / 剪贴板 / 状态 / Console 日志文案（纯函数），并提供唯一 Unity API 调用点 `TryOpenAtLine`（`AssetDatabase.LoadAssetAtPath<MonoScript>` + `AssetDatabase.OpenAsset(script, line)` 打开外部脚本编辑器并跳行）。不解析模型回复、不碰 UI、不改脚本文件。
- **依赖**：`System`、`System.IO`（`Path.GetFileName`）、`System.Text`、`UnityEditor`（`AssetDatabase`、`MonoScript`）；同层 `ReviewSeverity` / `ReviewIssue`。

**关键成员**：

| 成员 | 类型 | 说明 |
|---|---|---|
| `FirstLine` | `const int = 1` | 行号从 1 起（与 `ScriptReviewInput` 的 `N \| 原文` 一致） |
| `LineTarget` | `readonly struct` | 定位解析结果：`RequestedLine`（原始行号）、`TargetLine`（实际跳转行；0 = 不可定位）、`ScriptLineCount`、`Clamped`、`OutOfRange`、`CanLocate`（`TargetLine >= 1`） |
| `ResolveTarget(requestedLine, lineCount)` | `LineTarget` | 范围内原样返回；`> lineCount` 钳制到末行并标记 `Clamped/OutOfRange`；`< 1` 钳制到第 1 行；`lineCount <= 0` 返回 `TargetLine = 0`、`CanLocate = false` |
| `FormatLocation(assetPath, line)` | `string` | `Assets/Scripts/Test/BadExample.cs:9`；`line < 1` 只返回路径 |
| `FormatSeverityTag(severity)` | `string` | `【高】/【中】/【低】`（经 `ReviewSeverity.Normalize`）；未知保留原文 `【…】`；空白 `【未分级】` |
| `FormatIssueCardText(issue, scriptLineCount)` | `string` | 卡片三行文本：`【高】第 9 行`（`issue.Line > scriptLineCount` 时追加 `（超出脚本范围，共 L 行）`）+ `问题：…` + `建议：…`；纯文本 |
| `FormatIssueClipboardText(assetPath, issue)` | `string` | `Assets/…/BadExample.cs:9 【高】\n问题：…\n建议：…`；`issue == null` 返回空串 |
| `FormatCopyIssueLog(assetPath, issue)` | `string` | `[AI 助手] 已复制问题到剪贴板：{路径:行号} 【高】（N 字符）。`；null → `复制问题失败：没有问题内容。` |
| `FormatLocateStatus(assetPath, target)` | `string` | 窗口状态提示：正常 `已定位：BadExample.cs 第 9 行（已调用 AssetDatabase.OpenAsset 在外部脚本编辑器打开）。`；钳制 `已定位：BadExample.cs 第 33 行（请求第 44 行超出脚本总行数 33，已改为最后一行）。`；空脚本 `无法定位：脚本总行数为 0。` |
| `FormatLocateLog(assetPath, target)` | `string` | Console 日志：正常 `[AI 助手] 已定位问题：{路径:行号}（第 N 行），已调用 AssetDatabase.OpenAsset 在外部脚本编辑器打开。`；钳制带原行号与总行数；空脚本 `定位问题失败：脚本总行数为 0，无法定位到第 N 行。` |
| `FormatLocateFailedLog(assetPath, line, error)` | `string` | `[AI 助手] 定位问题失败：{原因}（{路径:行号}）；已把位置复制到剪贴板，可手动跳转。`；空原因用 `未知原因` |
| `TryOpenAtLine(assetPath, requestedLine, lineCount, out target, out error)` | `bool` | 1) `ResolveTarget`；2) 路径为空 / 不可定位直接返回 false；3) `AssetDatabase.LoadAssetAtPath<MonoScript>` 为 null → `找不到脚本资源（可能已删除、移动或改名）`；4) `AssetDatabase.OpenAsset(script, target.TargetLine)` 返回 false → `编辑器未能打开脚本（请检查 Preferences > External Tools 的脚本编辑器设置）`；异常 → `打开脚本时发生异常：…`。不抛异常 |

**调用关系**：
- 谁调用它：`AIAssistantWindow.DrawReviewResultArea` / `DrawReviewIssueItem`（卡片文本）、`LocateIssue`（`TryOpenAtLine` + 状态 / 日志）、`CopyIssue`（剪贴板文本 + 日志）；`ReviewIssueLocatorTests` 单测全部纯函数。
- 它调用谁：`ReviewSeverity.Normalize`、`AssetDatabase.LoadAssetAtPath<MonoScript>`、`AssetDatabase.OpenAsset(Object, int)`。

**维护注意**：
- 行号钳制规则、卡片 / 剪贴板 / 状态 / 日志文案改动时同步 `ReviewIssueLocatorTests` 与 `docs/practice/W4-03-review-list-notes.md`；
- `TryOpenAtLine` 是唯一 Unity API 依赖点，EditMode 测试不调用它（避免启动外部编辑器）；新逻辑尽量放纯函数；
- 打开脚本用公开重载 `AssetDatabase.OpenAsset(Object assetObject, int lineNumber)`（lineNumber 1 起，按 External Tools 设置打开）；不要改成 `UnityEditorInternal` 私有接口；
- 失败路径返回 false + 中文原因，不抛异常；调用方负责剪贴板兜底与 Warning 日志。

---

### 7.19 `ReviewReportBuilder.cs`（审查报告与问题清单生成）

- **位置 / 命名空间**：`Assets/Editor/Core/ReviewReportBuilder.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public static class ReviewReportBuilder`
- **职责**：W4-05 把结构化审查结果（`CodeReviewResult`）与审查输入快照（`ScriptReviewInput.ReviewInput`）拼成可归档 / 可分享的 Markdown 报告与紧凑问题清单；同时提供时间戳文件名、统计摘要、导出 / 复制相关文案。全部为纯函数：不写文件、不碰 Unity API、不调模型。
- **依赖**：`System`、`System.Collections.Generic`、`System.Globalization`、`System.Text`（`StringBuilder`）；同层 `CodeReviewResult` / `ReviewIssue` / `ReviewSeverity`、`ReviewIssueLocator`（`FormatSeverityTag` / `FormatLocation` / `FirstLine`）、`ScriptReviewInput.ReviewInput`。

**关键成员**：

| 成员 | 类型 | 说明 |
|---|---|---|
| `LatestFileName` | `const string = "review-report.md"` | 固定文件名（永远是最新一份） |
| `TimestampedPrefix` / `TimestampFormat` | `const string` | 时间戳文件名前缀 `review-report-` 与格式 `yyyyMMdd-HHmmss`（本地时间） |
| `ReportTitlePrefix` / `UnknownScriptName` | `const string` | 报告标题前缀 `# 代码审查报告：`；脚本信息缺失时的占位名 `（未知脚本）` |
| `BuildTimestampedFileName(timestamp)` | `string` | `review-report-20261229-174530.md`（`CultureInfo.InvariantCulture` 补零） |
| `FormatCountsSummary(result)` | `string` | `共 4 条问题（高 1 / 中 2 / 低 1）`；有未识别严重度追加 ` / 未识别严重度 U`；null → `未解析` |
| `BuildReport(result, input, generatedAt, model = null)` | `string` | 完整报告：标题 + 元信息行 + `## 概览` + `## 问题清单` 表 + `## 修复前后对比` 逐条（位置 / 问题 / 建议 / 修复前原文行 / 修复后（建议方向））；排序同 `GetSortedIssues()`；无结果 / 降级 / 0 条返回空串 |
| `BuildIssueList(result, input)` | `string` | 紧凑清单：`{文件名} 审查问题清单：{统计}` + 每条 `N. 【严重度】路径:行号` + `   问题：…` + `   建议：…`；无结果 / 降级 / 0 条返回空串 |
| `FormatExportStatus(timestampedPath, latestPath, issueCount, charCount)` | `string` | 窗口状态行 `已导出：review-report-….md（同时更新 review-report.md）；共 N 条问题；X 字符。` |
| `FormatExportLog` / `FormatExportFailedLog` | `string` | Console 日志 `[AI 助手] 已导出审查报告：…` / `[AI 助手] 导出审查报告失败：{原因}。` |
| `FormatCopyReportLog` / `FormatCopyIssueListLog` | `string` | Console 复制日志 `[AI 助手] 已复制审查报告到剪贴板：{文件名}，共 N 条问题（X 字符）。` / `已复制问题清单到剪贴板：…` |
| `AppendIssueComparison` / `AppendBeforeSnippet`（private） | `void` | 逐条对比小节；「修复前」只读 `input.Content` 的行（越界 / 空行 / 缺原文分别写明原因，不编造代码）；「修复后」输出建议文字或 `（模型未给出建议）` |
| `NormalizeInline` / `EscapeTableCell`（private） | `string` | 多行折成单行；表格单元格把竖线转义为 `\|` |

**调用关系**：
- 谁调用它：`AIAssistantWindow.ExportReviewReport` / `CopyReviewReport` / `CopyReviewIssueList`；`ReviewReportWriter.TryExport`（取 `BuildTimestampedFileName` 与 `LatestFileName`）；`ReviewReportBuilderTests`。
- 它调用谁：`CodeReviewResult.GetSortedIssues()` / `Count` / `HighCount` / `MediumCount` / `LowCount` / `UnknownSeverityCount` / `InvalidItemCount` / `LineOutOfRangeCount` / `MaxLine`、`ReviewIssueLocator.FormatSeverityTag` / `FormatLocation`、`ScriptReviewInput.ReviewInput` 的 `Content` / `LineCount` / `CharCount` / `FileName` / `AssetPath`。

**维护注意**：
- 报告结构（标题 / 章节名 / 表格列）改动时同步 `ReviewReportBuilderTests` 与 `docs/practice/W4-05-export-report-notes.md`；
- 「修复前」只能取 `ReviewInput.Content` 原文，不得编造或改写代码；「修复后」只能是 `issue.Suggestion` 文字方向（Schema 无改后代码），不要写成可直接套用的改写；
- 表格单元格一律过 `EscapeTableCell`（折行 + 竖线转义），对比小节与清单过 `NormalizeInline`，否则多行建议会撑破 Markdown 结构；
- 空结果 / 降级 / 0 条必须返回空串，由调用方禁用或跳过导出，不要生成只有标题的空报告；
- 文件名 / 路径缺失使用占位名，不要 `Path.GetFileName(null)` 之类可能抛异常的调用（本类甚至不依赖 `System.IO`）。

---

### 7.20 `ReviewReportWriter.cs`（审查报告落盘）

- **位置 / 命名空间**：`Assets/Editor/Core/ReviewReportWriter.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public static class ReviewReportWriter`
- **职责**：W4-05 审查报告落盘——整个导出功能里唯一写文件的地方。把报告文本写成项目根目录两份内容相同的 UTF-8（无 BOM）Markdown：带时间戳的 `review-report-yyyyMMdd-HHmmss.md`（保留历史）与固定名 `review-report.md`（最新一份）。失败不抛异常，返回 false + 中文原因。
- **依赖**：`System`、`System.IO`（`Path` / `File`）、`System.Text`（`UTF8Encoding(false)`）；同层 `ReviewReportBuilder`（文件名常量与生成函数）。不依赖 Unity API。

**关键成员**：

| 成员 | 类型 | 说明 |
|---|---|---|
| `TryExport(projectRoot, reportMarkdown, timestamp, out timestampedPath, out latestPath, out error)` | `bool` | 校验根目录非空、报告非空 → `Path.GetFullPath` → 用 `UTF8Encoding(false)` 依次写时间戳文件与 `review-report.md` → 成功返回两份完整路径；空根目录 `项目根目录为空`、空报告 `没有可导出的审查报告内容`、异常 `写入报告文件失败：{Message}` |

**调用关系**：
- 谁调用它：`AIAssistantWindow.ExportReviewReport`（传 `GetProjectRoot()`、`BuildReport` 结果、`DateTime.Now`）；`ReviewReportWriterTests`（传临时目录）。
- 它调用谁：`ReviewReportBuilder.BuildTimestampedFileName`、`ReviewReportBuilder.LatestFileName`、`File.WriteAllText`。

**维护注意**：
- 只写两份文件、不删旧时间戳文件；`review-report.md` 每次覆盖；
- 编码必须 `new UTF8Encoding(false)`（无 BOM），否则部分 Markdown 工具会把 BOM 当正文；
- 路径由调用方传入（窗口传 `Application.dataPath` 上一级），不要在此写死 `Application.dataPath`，否则 EditMode 测试无法传临时目录；
- 项目根目录的 `review-report*.md` 已在 `.gitignore` 忽略，不要移进 `Assets/`（会触发 Unity 资源导入）。

---

### 7.21 `ScriptGenerationPrompt.cs`（脚本生成专用 Prompt）

- **位置 / 命名空间**：`Assets/Editor/Core/ScriptGenerationPrompt.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public static class ScriptGenerationPrompt`
- **职责**：W5-01「生成 Editor 工具脚本」任务的专用 Prompt 与输出约定——要求模型只输出一个包含完整 C# 文件的 ```csharp 代码块，并写入文件格式与安全底线。不拼请求体、不发请求、不解析回复。
- **依赖**：`System`、`System.Text`（`StringBuilder`）；不依赖 Unity API 与 UI。

**关键成员**：

| 成员 | 类型 | 说明 |
|---|---|---|
| `GeneratedFolder` | `const string` | `"Assets/Editor/Generated"`：生成脚本的统一保存目录（W5-02 起由 `GeneratedScriptWriter` 写入该目录，唯一允许的落盘位置） |
| `CodeFence` | `const string` | `"```csharp"`：要求模型使用的代码围栏语言标记 |
| `MaxTokens` | `const int` | `4096`：生成请求的 `max_tokens`（默认 1024 对完整工具脚本偏小，会被截断） |
| `System` | `static readonly string` | 1,076 字符：角色（资深 Unity 编辑器扩展工程师 / 2022.3 LTS + C# 9 + .NET Standard 2.1）→ 硬约束（只用真实 API、旧 API 用新写法；恰好一个 `public class` 且类名 PascalCase 与文件名一致；写全 using；至少一个 `[MenuItem("Tools/...")]`；禁止 TODO / `NotImplementedException` / `...` 省略 / 占位注释；Editor-only；涉及修改场景物体 / 批量重命名 / 创建删除资源 / 写文件前必须 `EditorUtility.DisplayDialog` 确认并在修改前 `Undo.RegisterCompleteObjectUndo`（创建用 `Undo.RegisterCreatedObjectUndo`、销毁用 `Undo.DestroyObjectImmediate`）；不能在编辑器启动、初始化或 MenuItem 以外自动执行；不发起网络请求、不读写项目外路径、不打印或保存密钥；关键逻辑写简短中文注释 + `Debug.Log` 摘要）→ 输出格式（只输出一个 ```csharp 代码块，块外不写解释，从 using 到类结束的 `}`） |
| `BuildUserMessage(requirement)` | `static string` | `请按下面的需求生成一个 Unity Editor 工具脚本。\n目标目录：Assets/Editor/Generated（类名将与文件名一致）\n需求：{trim 后需求}`；`null` 抛 `ArgumentNullException`，空白抛 `ArgumentException` |

**调用关系**：
- 谁调用它：`AIAssistantWindow.GenerateScriptAsync`（作为 system prompt、拼 user message、取 `MaxTokens` 与 `GeneratedFolder`）、`GeneratedScriptParser`（取 `GeneratedFolder`）、`ScriptGenerationPromptTests`。
- 它调用谁：无（只用 `StringBuilder`）。

**维护注意**：
- Prompt 里的每条硬约束都对应 `GeneratedScriptParser` 的静态检查或 `AGENTS.md` 红线，**改约束措辞时同步测试与 `docs/practice/W5-01-gen-script-notes.md`**；
- 三个任务的输出契约不同（三节 Markdown / 纯 JSON 数组 / 单文件 C#），不要合并到 `SystemPrompt` 或 `ReviewPrompt`；
- `MaxTokens` 调整后要用长需求复测（见 W5-01 记录 §三），并同步 `MaxTokens_IsRaisedAboveDefaultForLongScripts` 断言；
- 安全底线（确认框 + Undo + 不自动执行）不要为了「生成更短」删掉；生成阶段不写文件，落盘前由 `GeneratedScriptWriter` 做程序侧目录护栏与确认框（W5-02）。

---

### 7.22 `GeneratedScriptResult.cs`（生成结果模型）

- **位置 / 命名空间**：`Assets/Editor/Core/GeneratedScriptResult.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public sealed class GeneratedScriptResult`（私有构造，只读属性；`Failure` / `Success` 为 `internal` 工厂）
- **职责**：承载一次「生成脚本」的解析结果——成功时含提取出的完整代码、类名、建议保存路径、统计与五项检查；失败时保留原始回复与中文原因。不写文件、不碰 UI。
- **依赖**：`System.Collections.Generic`（`List<string>` / `IReadOnlyList<string>`）；不依赖 Unity API。

**关键成员**：

| 成员 | 类型 | 说明 |
|---|---|---|
| `RawText` / `Code` | `string` | 模型原始回复；规范化后的完整 C# 代码（去首尾空白、换行统一 `\n`、去围栏；失败时为空串） |
| `ClassName` / `SavePath` | `string` | 类名；建议保存路径 `Assets/Editor/Generated/{类名}.cs`（失败时为空串） |
| `LineCount` / `CharCount` | `int` | 规范化后代码的行数与字符数 |
| `HasUsing` / `HasUnityEngineUsing` / `HasUnityEditorUsing` / `HasMenuItem` / `HasPlaceholder` | `bool` | 五项检查：任意 using / 显式 `using UnityEngine;` / 显式 `using UnityEditor;` / `[MenuItem(...)]` / 是否发现占位符 |
| `PlaceholderHits` | `IReadOnlyList<string>` | 占位符明细（如 `TODO ×1`、`省略占位 ×2`） |
| `Error` / `IsSuccess` | `string` / `bool` | 解析失败的中文原因；`Error` 为空即成功 |
| `PassesChecks` | `bool` | 成功且五项检查全通过 |
| `FailedCheckCount` | `int` | 未通过项数（解析失败时为 0） |
| `Failure(rawText, error)` / `Success(...)` | `internal static` | 工厂方法（只由 `GeneratedScriptParser` 调用） |

**调用关系**：
- 谁调用它：`GeneratedScriptParser.Parse`（构造）、`AIAssistantWindow.DrawGenerateResultArea` / `CopyGeneratedScript`、`GeneratedScriptParserFormat*` 系列纯函数、`GeneratedScriptParserTests`。
- 它调用谁：无。

**维护注意**：
- 只描述结果，**不要在这里加写文件或 Unity API**（落盘与确认属于 W5-02）；
- 新增检查项时同步 `PassesChecks`、`FailedCheckCount`、`FormatChecklist`、`FormatFailedChecks` 与测试。

---

### 7.23 `GeneratedScriptParser.cs`（生成回复解析与静态检查）

- **位置 / 命名空间**：`Assets/Editor/Core/GeneratedScriptParser.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public static class GeneratedScriptParser`
- **职责**：W5-01 生成链路的「收卷」环节——从模型回复中提取完整 C# 代码、识别类名、计算建议保存路径，做五项静态检查（using / UnityEngine / UnityEditor / `[MenuItem]` / 无占位符）与截断 / 大括号配平判定，并提供窗口显示与 Console 日志的全部纯函数文案。纯字符串处理，不依赖 Unity API、不编译、不写文件。
- **依赖**：`System`、`System.Collections.Generic`、`System.Globalization`、`System.Text`、`System.Text.RegularExpressions`；同层 `ScriptGenerationPrompt`（`GeneratedFolder`）、`CodeBlockParser`（`ExtractCodeBlocks`）、`GeneratedScriptResult`、`ContextPacker`（`EstimateTokens`）、`LLMResult`（窗口传入 `FinishReason`）。

**关键成员**：

| 成员 | 类型 | 说明 |
|---|---|---|
| `SaveFolder` | `const string` | `= ScriptGenerationPrompt.GeneratedFolder` |
| `Parse(reply, truncated = false)` | `static GeneratedScriptResult` | 判定顺序：`truncated` → 失败（达到 max_tokens 上限被截断）；提取并规范化代码为空 → 失败；找不到 `class` → 失败；`HasBalancedBraces == false` → 失败（大括号不匹配，脚本不完整）；否则成功并算五项检查与占位符明细。原始回复始终保留 |
| `BuildSavePath(className)` | `static string` | `Assets/Editor/Generated/{类名}.cs`；空 / 非合法 C# 标识符（含空格、`/`、`\`、`..`）返回空串 |
| `HasBalancedBraces(code)` | `internal static bool` | 跳过 `//`、`/* */`、普通 / `@"..."` / `$@"..."` / `@$"..."` 字符串与字符字面量后检查 `{` `}` 配平（出现负深度或结尾非 0 返回 false） |
| `FormatChecklist(result)` | `static string` | 五行 `✓ / ✗` 清单：含 using 语句 / 含 using UnityEngine; / 含 using UnityEditor; / 含 `[MenuItem]` 菜单入口 / 无占位符（TODO / 省略 / NotImplementedException）；失败或 null 返回空串 |
| `FormatSummary(result)` | `static string` | 类名 + `保存路径：…`（W5-02 起去掉「当前不保存」旧口径）+ `N 行 / M 字符 ｜ 检查全部通过` 或 `检查有 K 项未通过（见下方清单）` |
| `FormatExistingFileNote(savePath, exists)` | `static string` | 同名文件存在时 `注意：项目中已存在同名脚本 …，保存时会弹覆盖确认。`（W5-02 文案） |
| `FormatGenerateRequestLog` / `FormatParseLog` / `FormatFallbackLog` | `static string` | 请求前 / 解析成功（W5-02 起 `保存路径 …（仅生成，尚未保存）`）/ 解析失败（Warning）的 Console 日志 |
| `FormatOutputNotice(result)` | `static string` | 输出区 `[生成结果] 解析成功：…保存路径 …（尚未保存）…（详见「脚本生成」区）。` 或 `[降级显示] 生成的脚本解析失败（…），已按纯文本保留上面的原始回复…` |
| `FormatCopyScriptLog` / `FormatCopyStatus` | `static string` | 复制成功 Console 日志与窗口状态行 `已复制脚本 {类名} 到剪贴板（N 字符）。` |
| `FormatEmptyRequirementStatus` / `FormatEmptyRequirementLog` | `static string` | 输入为空时的窗口提示与 Warning 日志 |
| `ExtractCode` / `ExtractClassName` / `NormalizeCode` / `CollectPlaceholderHits`（private） | — | 代码提取优先级：csharp/cs/c# 且含 `class` → 任意含 `class` → 第一个非空块 → 无围栏且整段含 `class` 时整段；类名优先 `public class` 其次任意 `class`（支持 `static/abstract/sealed/partial` 修饰与基类 / 泛型）；占位符：`\bTODO\b`、`\bNotImplementedException\b`、注释内 `...` / `…` / `省略`、注释内 `占位` |

**调用关系**：
- 谁调用它：`AIAssistantWindow.DrawGenerateResultArea` / `CopyGeneratedScript` / `GenerateScriptAsync`（请求日志、解析、输出区摘要）、`GeneratedScriptParserTests`、`.scratch/w5-01-verify`（离线校验，不入库）；W5-02 起 `SaveGeneratedScript` 也读取 `SavePath` / `Code` 并交给 `GeneratedScriptWriter`。
- 它调用谁：`CodeBlockParser.ExtractCodeBlocks`、`ScriptGenerationPrompt.GeneratedFolder`、`ContextPacker.EstimateTokens`、`GeneratedScriptResult.Success` / `Failure`。

**维护注意**：
- `truncated = true` 必须最先判定并直接失败（不信任半截代码的静态检查结果）；
- `HasBalancedBraces` 是启发式兜底，不替代完整语法 / 编译检查；改正则 / 跳过规则时同步「括号在字符串、字符、注释中不误判」与「负深度」用例；
- 占位符正则只匹配注释中的省略 / 占位，避免误伤正常代码里的字符串；`TODO` 与 `NotImplementedException` 是全代码范围匹配；
- 全部日志 / 状态文案被 `GeneratedScriptParserTests` 断言，改文案同步测试与 `docs/practice/W5-01-gen-script-notes.md`；
- 不要在解析器里读盘 / 写盘 / 调 `AssetDatabase`（落盘与护栏由 W5-02 的 `GeneratedScriptWriter` 负责）。

### 7.24 `GeneratedScriptWriter.cs`（生成脚本落盘与目录护栏）

- **位置 / 命名空间**：`Assets/Editor/Core/GeneratedScriptWriter.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public static class GeneratedScriptWriter`
- **职责**：W5-02 生成流程里**唯一写文件的地方**——校验保存目标（只允许 `Assets/Editor/Generated/{合法标识符}.cs`）、把生成的脚本以 UTF-8 无 BOM 写入并补末尾换行、目标已存在时要求显式允许覆盖；提供确认框 / 保存 / 取消 / 拒绝 / 失败的全部纯函数文案。不弹确认框（窗口调 `EditorUtility.DisplayDialog`）、不刷新不编译不执行脚本。
- **依赖**：`System`、`System.Globalization`、`System.IO`、`System.Text`、`System.Text.RegularExpressions`；同层 `ScriptGenerationPrompt`（`GeneratedFolder`）、`GeneratedScriptResult`。

**关键成员**：

| 成员 | 类型 | 说明 |
|---|---|---|
| `AllowedFolder` | `const string` | `= ScriptGenerationPrompt.GeneratedFolder`（`Assets/Editor/Generated`） |
| `ConfirmTitle` / `ConfirmCancelButton` | `const string` | 确认框标题「保存生成的脚本」/ 取消按钮「取消」 |
| `InspectTarget(projectRoot, savePath, out fullPath, out exists, out error)` | `static bool` | 只读校验：字符串层（拒绝空白 / 绝对路径 / 盘符 / 非允许目录前缀 / 空段 / `.` / `..` / 子目录 / 非法文件名，`\` 归一为 `/`）+ 路径层（`Path.GetFullPath` 后必须以「允许目录 + 分隔符」为前缀，Windows 忽略大小写）。成功输出完整路径与是否已存在 |
| `TrySave(projectRoot, result, overwriteExisting, out fullPath, out error)` | `static bool` | null / 解析失败 / 空代码直接拒绝，其余委托字符串重载 |
| `TrySave(projectRoot, savePath, code, overwriteExisting, out fullPath, out error)` | `static bool` | 护栏 → 已存在且未允许覆盖则拒绝 → 自动建允许目录 → `File.WriteAllText(…, UTF8Encoding(false))`；失败返回中文原因不抛异常；不刷新不执行 |
| `BuildFileContent(code)` | `static string` | 统一 `\n`、去末尾空行后补一个换行 |
| `FormatConfirmMessage(result, exists)` | `static string` | 确认框正文：新文件 / 同名覆盖（「覆盖不可撤销」）+ 类名 / 行数 / 字符数 + 检查未通过提醒 + 「保存后会触发 Unity 刷新并编译；不会自动执行脚本，需要你在菜单里手动运行。」+ 确认问句 |
| `FormatConfirmOkButton(exists)` | `static string` | 「覆盖保存」/「保存」 |
| `FormatSavedStatus` / `FormatSavedLog` | `static string` | 保存成功状态行与 Console 日志 |
| `FormatCancelledStatus` / `FormatCancelledLog` | `static string` | 用户取消的状态行与日志 |
| `FormatRefusedLog` / `FormatSaveFailedLog` | `static string` | 护栏拒绝 / 写盘失败的 Warning 日志 |

**调用关系**：
- 谁调用它：`AIAssistantWindow.SaveGeneratedScript`（`InspectTarget` / `FormatConfirmMessage` / `FormatConfirmOkButton` / `TrySave` / 全部状态与日志文案）、`GeneratedScriptWriterTests`、`.scratch/w5-02-verify`（离线校验，不入库）。
- 它调用谁：`ScriptGenerationPrompt.GeneratedFolder`、`GeneratedScriptResult`（`IsSuccess` / `Error` / `SavePath` / `Code` / `ClassName` / `LineCount` / `CharCount` / `PassesChecks` / `FailedCheckCount`）。

**维护注意**：
- 两道护栏都要保留：字符串层拒绝绕路写法，路径层兜底防拼接 / 前缀混淆；不要为了「支持自定义路径」放开 `AllowedFolder` 或 `AllowedFileNameRegex`；
- `TrySave` 的 `overwriteExisting` 默认语义为 false，不要改成「存在就覆盖」；
- 本类只写文件，**不要**在这里调用 `AssetDatabase.Refresh` 或执行生成脚本（刷新由窗口在成功后触发）；
- 全部文案被 `GeneratedScriptWriterTests` 断言，改确认框 / 状态 / 日志文案同步测试与 `docs/practice/W5-02-save-guard-notes.md`。

### 7.25 `EditorToolDefinition.cs`（工具参数与工具定义模型）

- **位置 / 命名空间**：`Assets/Editor/Core/EditorToolDefinition.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public sealed class ToolParameter`、`public sealed class EditorToolDefinition`
- **职责**：W5-03 工具 Schema 的基础类型——`ToolParameter` 描述一个参数的 JSON Schema 子集（name / type / description / required / enum / items / minItems / maxItems），`EditorToolDefinition` 描述一个工具（name / description / 参数列表）。**不包含任何执行逻辑**，也不生成 JSON（由 `EditorToolDefinitions` 负责）。
- **依赖**：`System`、`System.Collections.Generic`；不依赖 Unity API。

**关键成员**：

| 成员 | 类型 | 说明 |
|---|---|---|
| `ToolParameter(name, type, description, required = true, enumValues = null, itemType = null, minItems = 0, maxItems = 0)` | 构造 | 名称 / 类型 / 说明空白抛 `ArgumentException`；`EnumValues` 为 null 存空数组、`ItemType` 为 null 存空串 |
| `ToolParameter.String(name, description, required = true)` | `static` | 字符串参数（`type = "string"`） |
| `ToolParameter.EnumString(name, description, values, required = true)` | `static` | 带 `enum` 的字符串参数；`values` 为 null / 空抛 `ArgumentException` |
| `ToolParameter.NumberArray(name, description, itemCount, required = true)` | `static` | 固定长度数字数组：`type = "array"`、`ItemType = "number"`、`MinItems = MaxItems = itemCount`；`itemCount <= 0` 抛 `ArgumentOutOfRangeException` |
| `EditorToolDefinition(name, description, params ToolParameter[] parameters)` | 构造 | 名称 / 说明空白抛 `ArgumentException`；参数为 null 或参数名重复抛 `ArgumentException` |
| `FindParameter(name)` | 方法 | 按参数名查找（区分大小写），找不到返回 null |
| `GetRequiredParameterNames()` | 方法 | 按定义顺序返回必填参数名（用于 Schema `required` 数组） |

**调用关系**：
- 谁调用它：`EditorToolDefinitions`（构建 `All`）、`EditorToolDefinitionsTests`、`.scratch/w5-03-verify`（离线校验）。
- 它调用谁：仅 `System.*`。

**维护注意**：
- 只建模 OpenAI / DeepSeek function calling 常用的 JSON Schema 子集（string / number / array + enum + items），够 4 个工具用即可，不引入第三方 JSON 库；
- 参数名不要重复（构造已校验）；新增参数工厂时同步 `EditorToolDefinitions.AppendParameterSchema` 的输出字段与测试。

### 7.26 `EditorToolDefinitions.cs`（4 个编辑器工具定义与 tools JSON）

- **位置 / 命名空间**：`Assets/Editor/Core/EditorToolDefinitions.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public static class EditorToolDefinitions`
- **职责**：W5-03 的 4 个工具定义**唯一数据源**：工具名常量、`SetPropertyNames` 13 项属性枚举、`All` 定义数组、工具选择用 `SystemPrompt`，以及导出 OpenAI 兼容的 `tools` JSON（紧凑 / 缩进 / 文件内容）与 JSON 转义。**只定义 Schema，不执行任何工具**（执行器在 W5-04）。
- **依赖**：`System`、`System.Text`；同文件类型 `ToolParameter` / `EditorToolDefinition`；不依赖 Unity API。

**关键成员**：

| 成员 | 类型 | 说明 |
|---|---|---|
| `CreateObject` / `RenameObjects` / `SetProperty` / `AddComponent` | `const string` | 工具名：`create_object` / `rename_objects` / `set_property` / `add_component` |
| `SetPropertyNames` | `static readonly string[]` | `set_property.property` 的 13 个允许取值（`active`、`static`、`tag`、`layer`、`position.x~z`、`rotation.x~z`、`localScale.x~z`），W5-04 的 `ToolInvocation` / `ToolExecutor` 按同一列表校验与分派 |
| `SystemPrompt` | `const string` | 工具选择用 System Prompt：根据中文指令从提供的工具中选最合适的一个并填参数，只调用提供的工具、不编造工具名或参数、不输出多余解释，参数无法确定时用最保守默认值 |
| `All` | `static readonly EditorToolDefinition[]` | 4 个工具定义（顺序即 `tools` 数组顺序）；每个工具 2~3 个必填参数，description 含「什么时候用 + 参数语义 + 示例」 |
| `NamesText` | `static string` | `create_object / rename_objects / set_property / add_component` |
| `Find(name)` | `static EditorToolDefinition` | 按工具名查找（区分大小写），找不到返回 null |
| `BuildToolsJson()` / `BuildToolsJson(pretty)` | `static string` | 生成 `[{"type":"function","function":{"name","description","parameters":{"type":"object","properties":{…},"required":[…]}}}, …]`；紧凑单行用于请求体，`pretty = true` 时 2 空格缩进 |
| `BuildToolsJsonFileContent()` | `static string` | 缩进版 + 末尾换行，仓库根 `tools.json` 的内容（单测逐字符比对） |
| `EscapeJsonString(value)` | `internal static string` | JSON 字符串转义：`"`、`\`、`\b`、`\f`、`\n`、`\r`、`\t`、其余控制字符 `\uXXXX` |

**调用关系**：
- 谁调用它：`AIAssistantWindow.SelectToolAsync`（`SystemPrompt` / `BuildToolsJson()` / `All` / `NamesText`）、`EditorToolDefinitionsTests`、`LLMClientTests`、`.scratch/w5-03-verify` / `w5-03-tool-trial`（离线校验与试跑，不入库）。
- 它调用谁：`EditorToolDefinition` / `ToolParameter`。

**维护注意**：
- 改任何工具名 / 说明 / 参数 / 顺序后，**必须重新导出仓库根 `tools.json`**（`BuildToolsJsonFileContent()` 输出 UTF-8 无 BOM），否则 `EditorToolDefinitionsTests.ToolsJsonFile_MatchesDefinitions` 失败；
- 参数名固定为 `prefabName/name/position`、`keyword/prefix`、`name/property/value`、`name/component`，W5-04 的 `ToolInvocation` / `ToolExecutor` 按同一套名字解析，不要随意改名；
- `tools` 字段由 `LLMClient.BuildRequestBody` 字符串拼接（`JsonUtility` 不能嵌入原始 JSON），本类只输出数组本身（不含外层 `tools` 键）；
- `set_property.value` 一律 `string` 类型（布尔 / 数字 / 标签 / 层都写成字符串），类型转换与非法值报错由 W5-04 的 `ToolInvocation` 校验、`ToolExecutor` 转换执行。

### 7.27 `ToolCall.cs`（工具调用模型与文案）

- **位置 / 命名空间**：`Assets/Editor/Core/ToolCall.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public sealed class ToolCall`
- **职责**：W5-03 模型返回的一次工具调用：`Id` / `Name` / `ArgumentsJson`，外加工具选择区 / Console 日志 / 输出区摘要用的纯文案函数。**只承载数据，不解析 `arguments`、不执行工具**。
- **依赖**：`System`、`System.Collections.Generic`、`System.Text`；不依赖 Unity API。

**关键成员**：

| 成员 | 类型 | 说明 |
|---|---|---|
| `Id` / `Name` / `ArgumentsJson` | `string` 属性 | 调用 id（W5-04 回传 tool 消息用）/ 工具名 / 参数 JSON **字符串**（需二次解析）；构造把 null 归一为空串 |
| `FormatInline()` | 实例方法 | `工具名(参数 JSON)` |
| `FormatCallsInline(calls)` | `static` | 多个调用用 `；` 分隔；空 / null 返回「（无）」；null 项显示「（空）」 |
| `FormatNames(calls)` | `static` | 只列工具名，`、` 分隔；空返回「（无）」（用于请求成功日志） |
| `FormatSelectionStatus(calls)` | `static` | 窗口状态行 `模型选择了 N 个工具调用（W5-03 仅展示，不执行）：…`；空列表「模型没有返回 tool call。」 |
| `FormatSelectionLog(calls)` / `FormatSelectionOutputNotice(calls)` | `static` | Console `[工具选择] 模型返回 N 个 tool call：…`；输出区 `[工具选择] 模型选择了 N 个工具调用（W5-03 只展示，不执行）：…` |
| `FormatSelectionRequestLog(instruction, toolCount, toolsJsonLength)` | `static` | 请求前日志 `[工具选择] 请求：附带 N 个工具定义（tools JSON M 字符），指令：…` |
| `FormatNoToolCallStatus` / `FormatNoToolCallLog` / `FormatNoToolCallOutputNotice(finishReason)` | `static` | 没有返回 tool call 时的状态行 / Warning / 输出区摘要（附 `finish_reason`，空白显示「未知」） |
| `FormatEmptyInstructionStatus()` / `FormatEmptyInstructionLog()` | `static` | 输入框为空时的状态行与 Warning |

**调用关系**：
- 谁调用它：`LLMClient.MapToolCalls`（构造）、`LLMClient.HandleResponse`（`FormatNames` 写成功日志）、`AIAssistantWindow.DrawToolCallArea` / `SelectToolAsync`、`ToolCallTests`、`LLMClientTests`。
- 它调用谁：仅 `System.*`。

**维护注意**：
- `ArgumentsJson` 是原始字符串，不要在窗口里解析或信任其内容（W5-04 起由 `ToolInvocation` 二次解析与校验）；
- 文案被 `ToolCallTests` 断言，改动时同步测试与 `docs/practice/W5-03-tool-schema-notes.md`；
- 新增 `ToolCall` 字段时同步 `LLMClient.MapToolCalls` 与 `ToolCallDto`。

### 7.28 `ToolArguments.cs`（工具参数 JSON 解析）

- **位置 / 命名空间**：`Assets/Editor/Core/ToolArguments.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public sealed class ToolArguments`
- **职责**：W5-04 手写最小 JSON 解析器（纯 `System.*`）：把模型 `arguments` 字符串解析成顶层对象，提供标量 / 数字数组取值。**不校验业务参数、不执行工具**。
- **依赖**：`System`、`System.Collections.Generic`、`System.Globalization`、`System.Text`；不依赖 Unity API。

**关键成员**：

| 成员 | 类型 | 说明 |
|---|---|---|
| `TryParse(json, out arguments, out error)` | `static` | 解析顶层 JSON 对象；空 / 非对象 / 非法 JSON / 尾随内容返回中文原因 |
| `Contains(key)` | 实例方法 | 是否存在某参数 |
| `TryGetScalarString(key, out value, out error)` | 实例方法 | 取标量转文本：字符串原样、数字 `FormatNumber`、布尔 `true/false`；`null` 失败；对象 / 数组失败并说明实际类型；缺失 / 类型不符返回中文原因 |
| `TryGetNumberArray(key, expectedCount, out values, out error)` | 实例方法 | 取固定长度数字数组（`position` 必须 3 个）；元素可为数字或数字字符串；非数组 / 长度不对 / 元素非数字（带下标）返回中文原因 |
| `FormatNumber(double)` | `internal static` | 整数值用 `0`，否则 `0.###`（`InvariantCulture`） |

**维护注意**：
- 支持 `\"` `\\` `\/` `\b` `\f` `\n` `\r` `\t` `\uXXXX` 转义；对象内未知字段忽略、嵌套值跳过；
- 改转义 / 数字格式 / 错误文案时同步 `ToolInvocationTests`。

### 7.29 `ToolInvocation.cs`（工具参数校验）

- **位置 / 命名空间**：`Assets/Editor/Core/ToolInvocation.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public enum ToolKind { Unknown, CreateObject, RenameObjects, SetProperty, AddComponent }`、`public sealed class ToolInvocation`
- **职责**：把 `ToolCall` 解析成「类型明确、参数已就绪」的执行请求——只校验（纯 `System.*`），不改场景。
- **依赖**：`System`、`ToolArguments`、`EditorToolDefinitions`；不依赖 Unity API。

**关键成员**：

| 成员 | 说明 |
|---|---|
| `Kind` / `ToolName` / `CallId` | 工具类别 / 工具名 / 模型给的调用 id |
| `PrefabName` / `ObjectName` / `Position`（`float[3]`） | `create_object` 的参数；`ObjectName` 也用于 `set_property` / `add_component` |
| `Keyword` / `Prefix` | `rename_objects` 参数 |
| `Property` / `Value` | `set_property` 参数（`Property` 必须在 `EditorToolDefinitions.SetPropertyNames` 里） |
| `Component` | `add_component` 参数 |
| `TryParse(call, out invocation, out error)` | 校验并填充；失败返回中文原因（null 调用 / 未知工具 / 参数解析失败 / 缺参 / 空文本 / `position` 非法 / 非法枚举 / 空组件名） |

**维护注意**：
- 参数名与 `EditorToolDefinitions` 必须一致（同一套：`prefabName/name/position`、`keyword/prefix`、`name/property/value`、`name/component`）；改 Schema 参数名时同步本类与 `ToolInvocationTests`；
- 错误文案会拼上「（未做任何修改）」由 `ToolExecutor` 返回给模型，改文案同步测试与 `docs/practice/W5-04-tool-executor-notes.md`。

### 7.30 `ToolExecutionResult.cs`（工具执行结果与回传）

- **位置 / 命名空间**：`Assets/Editor/Core/ToolExecutionResult.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public sealed class ToolExecutionResult`
- **职责**：一次工具调用的结果（成功 / 失败 / 中文说明 / 受影响对象）与三种输出（回传模型 JSON、窗口 ✓✗ 行、Console 日志）；纯 `System.*`。
- **依赖**：`System`、`System.Collections.Generic`、`System.Text`、`EditorToolDefinitions.EscapeJsonString`；不依赖 Unity API。

**关键成员**：

| 成员 | 说明 |
|---|---|
| `CallId` / `ToolName` / `Success` / `Message` / `Affected` | 属性；`Affected` 永不为 null |
| `Ok(callId, toolName, message, affected = null)` / `Fail(callId, toolName, message)` | 工厂（失败无 `affected`） |
| `ToToolMessageContent()` | 回传模型的 `role:"tool"` 消息 content：`{"ok":true,"tool":"…","message":"…","affected":["…"]}`；失败 `ok:false` 且不带 `affected` |
| `FormatLine()` | `✓ 已将…` / `✗ 当前场景中…` |
| `FormatLog(index)` | `[AI 操作] 执行 #N 工具名 ✓/✗：说明` |
| `FormatSummary(results)` | `成功 X 个，失败 Y 个`；空 / null → `未执行`；跳过 null 项 |

**维护注意**：`affected` 是模型下一轮能接着操作改名后物体的关键（W5-04 试跑发现：不回传新名字模型就停在总结），不要在成功结果里省略；改 JSON 字段或文案同步 `ToolExecutionResultTests`。

### 7.31 `ToolConversation.cs`（多轮工具对话 messages）

- **位置 / 命名空间**：`Assets/Editor/Core/ToolConversation.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public sealed class ToolConversation`
- **职责**：W5-04 维护多轮工具调用对话的 `messages` 历史（OpenAI / DeepSeek 兼容），输出完整 JSON 数组；纯 `System.*`、字符串拼接 + 统一转义。
- **依赖**：`System`、`System.Collections.Generic`、`System.Globalization`、`System.Text`、`EditorToolDefinitions.EscapeJsonString`；不依赖 Unity API。

**关键成员**：

| 成员 | 说明 |
|---|---|
| `MessageCount` | 当前消息总数（含 system） |
| 构造函数 `ToolConversation(systemPrompt, instruction)` | system（可为空）+ 第一条 user 指令 |
| `AddAssistantToolCalls(content, calls)` | 追加 `{"role":"assistant","content":"…","tool_calls":[{id,type,function:{name,arguments}}]}`；`content` 为空保留空串；`arguments` 为空补 `"{}"`，非空时再转义一层（JSON 字符串） |
| `AddToolResult(callId, content)` | 追加 `{"role":"tool","tool_call_id":"…","content":"…"}` |
| `ToMessagesJson(systemPromptOverride = null)` | 输出完整数组；传入 override 时用新 system 替换原 system（强制总结轮） |
| `BuildSystemMessage` / `BuildUserMessage` / `BuildAssistantToolCallsMessage` / `BuildToolMessage` / `Quote` | 静态纯函数（测试直接断言） |
| `EffectiveCallId(call, index)` | 模型给的 id 为空 / 空白时生成 `call_1` 起兜底 id（assistant 与 tool 两边用同一个） |

**维护注意**：
- `assistant.tool_calls[i].id` 与 `tool.tool_call_id` 必须成对一致，新增消息类型时保持该约束；
- 不要改用 `JsonUtility` 拼 messages（不能嵌入原始 JSON 数组）；改消息结构同步 `ToolConversationTests` 与 `docs/practice/W5-04-tool-executor-notes.md`。

### 7.32 `ToolAgentPrompt.cs`（工具执行 Prompt 与文案）

- **位置 / 命名空间**：`Assets/Editor/Core/ToolAgentPrompt.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public static class ToolAgentPrompt`
- **职责**：W5-04 执行阶段全部 Prompt 与文案（纯函数）。
- **依赖**：`System.Collections.Generic`、`System.Text`；不依赖 Unity API。

**关键成员**：

| 成员 | 说明 |
|---|---|
| `MaxToolRounds` | `3`：最多 3 轮「请求工具 → 执行 → 回传」，不含到上限后的强制总结轮 |
| `SystemPrompt` | 执行用 System Prompt：先完成一步、看到结果再决定下一步；未全部完成继续调用工具（一次可多个）；全部完成用中文总结；只调提供的工具、失败如实说明；W5-05 末尾追加模糊 / 错误指令护栏（指令模糊、缺少对象名或工具做不了时不要猜测、不要调用工具，直接请用户补充明确信息） |
| `SummaryInstruction` | 达到上限后追加到 System Prompt 末尾：不再调用工具，直接总结 |
| `ConfirmTitle` / `ConfirmOkButton` / `ConfirmCancelButton` | `确认执行 AI 操作` / `执行` / `取消` |
| `FormatConfirmMessage(calls, round)` | 确认框正文：`AI 准备执行 N 个工具调用（第 R 轮）：` + 逐条 `N. 工具名` / `参数：{…}` + `执行后会修改当前场景，可用 Ctrl+Z 撤销。` |
| `FormatRequestLog` / `FormatRoundRequestLog` / `FormatToolCallsLog` / `FormatExecutedLog` / `FormatCompletedLog` / `FormatRoundLimitLog` / `FormatConfirmCancelledLog` / `FormatNoToolCallLog` / `FormatEmptyInstructionLog` | Console 日志文案（`[AI 操作] …`） |
| `FormatPendingConfirmStatus` / `FormatConfirmCancelledStatus` / `FormatRoundLimitStatus` / `FormatCompletedStatus(modelRounds, executedCount, failedCount = 0)` / `FormatNoToolCallStatus` / `FormatNoToolCallOutputNotice` / `FormatStoppedStatus` / `FormatStoppedOutputNotice` / `FormatEmptyInstructionStatus` | 窗口状态行与输出区提示文案；W5-05 起 `FormatCompletedStatus` / `FormatCompletedLog` 传 `failedCount > 0` 时写「成功 X 个，失败 Y 个，失败调用未修改场景；成功的改动可 Ctrl+Z 撤销」，无失败保持原文案 |

**维护注意**：`SystemPrompt` 的「未完成继续调用工具」是真实接口试跑后加的（初版「一次返回多个调用」模型只发 1 个就停下），不要改回「只选一个」；W5-05 末尾的模糊 / 错误指令护栏（「不要猜测、不要调用工具、请用户补充明确信息」）同样是试跑后加固的，不要删；改文案同步 `ToolConversationTests`。

### 7.33 `ToolExecutor.cs`（本地工具执行器）

- **位置 / 命名空间**：`Assets/Editor/Core/ToolExecutor.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public static class ToolExecutor`
- **职责**：W5-04 **唯一修改场景的地方**——把 `ToolCall` 落到 Unity Editor API；纯逻辑（参数解析、结果文案、messages）委托 `ToolArguments` / `ToolInvocation` / `ToolExecutionResult` / `ToolConversation`。
- **依赖**：`UnityEngine`、`UnityEditor`、`UnityEditor.SceneManagement`、`UnityEngine.SceneManagement`、`System.Reflection`；同层 `ToolInvocation` / `ToolExecutionResult` / `EditorToolDefinitions`。

**关键成员**：

| 成员 | 说明 |
|---|---|
| `UndoPrefix` | `"AI 操作："`（Undo 组名前缀） |
| `Execute(call)` | 解析校验（失败返回 `Fail(原因 + （未做任何修改）)`）→ `Undo.IncrementCurrentGroup` → 组名 → 分派；成功 `Undo.CollapseUndoOperations`；失败 / 异常 `RollbackUndoGroup(undoGroup)`（`Undo.RevertAllDownToGroup`，W5-05）回滚本次组（部分修改不残留、失败不留空组）；异常兜底为 `Fail("执行时发生异常：…（已回滚本次改动，场景未修改）")`，不抛异常 |
| `ExecuteCreateObject` | 内置几何体（`Cube` / `Sphere` / `Capsule` / `Cylinder` / `Plane` / `Quad`，大小写不敏感）或 `Assets/` 下 `.prefab`（`AssetDatabase.LoadAssetAtPath` + `PrefabUtility.InstantiatePrefab`）；设名字与世界坐标；`Undo.RegisterCreatedObjectUndo` |
| `ExecuteRenameObjects` | 遍历当前激活场景全部 GameObject（含未激活、根 → 子）；名称包含 `keyword`（区分大小写）匹配；**跳过已带前缀的物体**；逐个 `Undo.RecordObject` 后改名；`affected` 为新名字；无匹配失败 / 全部已带前缀按成功返回「未做修改」 |
| `ExecuteSetProperty` | 精确按名查找；13 项：`active`（`SetActive`）、`static`（`isStatic`）、`tag`（先用 `IsTagDefined` 查 `InternalEditorUtility.tags`，未定义即失败；`UnityException` 兜底）、`layer`（0~31）、`position.x~z`、`rotation.x~z`（欧拉角）、`localScale.x~z`；布尔接受 `true/false/1/0`；数字拒绝 `NaN` / 无穷；非法值只报错不改 |
| `ExecuteAddComponent` | 反射按类名（不含命名空间）找 `Component` 子类（排除抽象 / 泛型定义 / 动态程序集；同名优先 `UnityEngine*` → `Assembly-CSharp*` → 其他）；已存在不重复添加；`Undo.AddComponent` |
| `CollectSceneObjects` / `FindSceneObject` / `MarkSceneDirty` / `TryParsePrimitive` / `TryParseBool` / `TryParseFloat` / `IsTagDefined`（W5-05）/ `FindComponentType` / `GetAssemblyPriority` / `FormatFloat` / `FormatVector` / `RollbackUndoGroup`（W5-05） | 私有辅助 |

**维护注意**：
- **任何改场景的代码都必须注册 Undo**（创建 `RegisterCreatedObjectUndo`、属性 / 改名 `RecordObject`、组件 `Undo.AddComponent`），并在 `finally` 里 `CollapseUndoOperations` 保证一次工具调用 = 一个 Undo 组；
- 失败路径**不得**留下部分修改：所有校验（找对象、找组件、找预制体、解析值、检查标签）都要在 `Undo.RecordObject` / 修改之前完成；批量修改中途异常由 `RollbackUndoGroup`（`Undo.RevertAllDownToGroup`）兜底回滚，失败调用也不留空 Undo 组；
- `tag` 不能用 try/catch 判存在（Unity 2022 赋未定义 tag 不抛异常、只打日志并静默不生效），必须走 `IsTagDefined`；
- 只操作当前激活场景，不保存场景、不执行脚本、不写 Project 资源；
- 新增工具时同步 `EditorToolDefinitions`（Schema）、`ToolInvocation`（校验）、`ToolExecutor`（执行）、`ToolAgentPrompt`（文案）、`tools.json` 与测试。

---

### 7.34 `LLMRequestSettings.cs`（请求参数设置，W6-01）

- **位置 / 命名空间**：`Assets/Editor/Core/LLMRequestSettings.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public static class LLMRequestSettings`
- **职责**：温度 / 最大 token / 超时三项本机请求参数的 `EditorPrefs` 存取、钳制、恢复默认、用当前参数创建 `LLMClient`、单行摘要；只做这些，不发请求。
- **依赖**：`UnityEditor`（`EditorPrefs`）、`System.Globalization`；同层 `LLMClient`。

**关键成员**：

| 成员 | 说明 |
|---|---|
| `DefaultTemperature` / `DefaultMaxTokens` / `DefaultTimeoutSeconds` | `1.0` / `1024`（= `LLMClient.DefaultMaxTokens`）/ `30`（= `LLMClient.DefaultTimeoutSeconds`） |
| `MinTemperature` / `MaxTemperature` / `MinMaxTokens` / `MaxMaxTokens` / `MinTimeoutSeconds` / `MaxTimeoutSeconds` | `0` / `2`、`64` / `8192`、`1` / `300` |
| `TemperaturePrefKey` / `MaxTokensPrefKey` / `TimeoutSecondsPrefKey` | `UnityAiAssistant.Request.Temperature` / `.MaxTokens` / `.TimeoutSeconds` |
| `Temperature` / `MaxTokens` / `TimeoutSeconds` | 读写 `EditorPrefs`；get 时钳制（坏值不会进入请求），set 时钳制后写入 |
| `ClampTemperature(double)` / `ClampMaxTokens(int)` / `ClampTimeoutSeconds(int)` | 钳制纯函数；温度保留两位小数、`NaN` 退回默认 |
| `ResetToDefaults()` | 三项写回默认值 |
| `CreateClient(LLMConfig config)` | `new LLMClient(config, TimeoutSeconds, LLMClient.DefaultMaxRetries, LLMClient.DefaultRetryBaseDelayMilliseconds, Temperature, MaxTokens)`；每次请求前调用即拿到最新参数（无需重启 / 重编译） |
| `FormatSummary()` / `FormatSummary(temperature, maxTokens, timeoutSeconds)` | 单行摘要 `温度 0.5 · 最大 2048 tokens · 超时 60s`（两位小数温度格式 `0.0#`，不变文化） |

**调用关系**：
- 谁调用它：`AIAssistantSettingsWindow`（读值 / 应用 / 恢复默认）、`AIAssistantWindow`（`CreateClient`、`RefreshHeaderSummary`、`GenerateScriptAsync` 取 `MaxTokens`）、`LLMRequestSettingsTests`。
- 它调用谁：`EditorPrefs`、`LLMClient` 构造函数。

**维护注意**：
- 三项参数存 `EditorPrefs`，**不要**写进本地配置 JSON（`LLMConfig` 只管 Key / baseUrl / model）或仓库文件；
- 改默认值 / 范围时同步：设置页范围说明、`FormatSummary` 测试、`LLMRequestSettingsTests`、`docs/practice/W6-01-request-settings-notes.md`；
- 单项参数的 getter 与 setter 都要钳制——用户手动改注册表 / 旧版本残留坏值时也不能让请求体非法；
- 与 `LLMClient` 的常量同名（`DefaultMaxTokens` / `DefaultTimeoutSeconds`）是刻意保持一致，改 `LLMClient` 默认值时这里自动跟随（const 引用）。

### 7.35 `RequestUsageRecord.cs`（请求用量记录，W6-02）

- **位置 / 命名空间**：`Assets/Editor/Core/RequestUsageRecord.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public enum UsageScenario`、`public sealed class RequestUsageRecord`（构造赋值后只读）
- **职责**：一次 LLM 请求的用量记录（场景 / 模型 / token / 耗时 / 尝试次数 / 成功与否 / 错误类别 / 费用估算）；`Create` 纯函数把 `LLMResult` 转成记录。
- **依赖**：`System`、同层 `LLMResult`、`ContextPacker.EstimateTokens`、`RequestCostEstimator`；不碰 Unity API、不写文件、不持有 Key。

**关键成员**：

| 成员 | 说明 |
|---|---|
| `UsageScenario` | `Chat` / `Review` / `GenerateScript` / `ToolSelect` / `ToolOperation`（只用于中文标签，不参与请求逻辑） |
| 属性 | `Timestamp` / `Scenario` / `Model`（空 → `未配置`）/ `PromptTokens` / `CompletionTokens` / `TotalTokens` / `TokensEstimated` / `DurationMilliseconds` / `IsSuccess` / `ErrorKind` / `Attempts` / `CostCny`；构造时 token、耗时、费用负数钳到 0，`Attempts` 至少 1，成功时 `ErrorKind` 置空串 |
| `Create(scenario, model, result, requestText, completionText, timestamp)` | 失败 / 取消 → token 与费用 0，保留 `result.Kind.ToString()`、`Attempts` 与耗时；成功 → 用 `result` 的 usage（`PromptTokens` / `CompletionTokens` / `TotalTokens`，`TotalTokens` 为 0 时用两者之和）；成功但 prompt / completion 都为 0 → 用 `ContextPacker.EstimateTokens(字符数)` 粗估并置 `TokensEstimated = true`；最后 `RequestCostEstimator.Estimate` 算费用 |

**调用关系**：
- 谁调用它：`AIAssistantWindow.RecordRequestUsage`（经 `RequestUsageLog` / `RequestUsageWriter` 输出）、`RequestUsageLogTests`。
- 它调用谁：`LLMResult` 属性、`ContextPacker.EstimateTokens`、`RequestCostEstimator.Estimate`。

**维护注意**：
- `requestText` / `completionText` 只用于粗估，**不落日志**；粗估口径必须与 `ContextPacker.EstimateTokens`（2 字符 / token）一致，摘要与日志靠 `TokensEstimated` 标注「按字符粗估 / 按粗估 token」，不要把粗估当真实 usage。
- 新增场景时同步 `UsageScenario`、`RequestUsageLog.DescribeScenario` 与测试。
- 记录里**不允许**出现 Key / 请求头字段（结构上没有，也不要加）。

### 7.36 `RequestCostEstimator.cs`（费用估算，W6-02）

- **位置 / 命名空间**：`Assets/Editor/Core/RequestCostEstimator.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public static class RequestCostEstimator`
- **职责**：按 token 估算单次请求费用（人民币，仅供参考，不是账单）；纯函数，不读配置不写文件。
- **依赖**：`System`。

| 成员 | 说明 |
|---|---|
| 常量 | `DefaultInputPricePerMillion = 2.0`、`DefaultOutputPricePerMillion = 8.0`、`DeepSeekChatInputPricePerMillion = 2.0`、`DeepSeekChatOutputPricePerMillion = 8.0`、`DeepSeekReasonerInputPricePerMillion = 4.0`、`DeepSeekReasonerOutputPricePerMillion = 16.0`（元 / 百万 token） |
| `Estimate(model, promptTokens, completionTokens)` | 输入 token × 输入单价 + 输出 token × 输出单价（÷ 1,000,000）；token 负数按 0 |
| `ResolvePrice(model, out inputPricePerMillion, out outputPricePerMillion)` | 模型名 trim + 小写后包含匹配：含 `reasoner` → 推理模型价；含 `deepseek-chat` 或等于 `deepseek` → 对话模型价；其余 → 默认价（兼容代理加前后缀） |
| `IsKnownModel(model)` | 是否命中单价表；摘要 / 日志对未命中模型标注「默认单价」 |

**维护注意**：单价写死常量，改价时同步 `RequestUsageLogTests`（`Estimate` / `ResolvePrice` / `IsKnownModel`）与 `docs/practice/W6-02-usage-cost-notes.md`；估算只用于展示与日志，**不得**写进账单 / 计费逻辑；模型名用包含匹配而非全等，避免代理改名后匹配不到。

### 7.37 `RequestUsageLog.cs`（用量文案与 JSON 行，W6-02）

- **位置 / 命名空间**：`Assets/Editor/Core/RequestUsageLog.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public static class RequestUsageLog`
- **职责**：用量记录的文案格式化与 JSON 行拼装（纯函数，不写文件、不读配置）。
- **依赖**：`System`、`System.Globalization`、`System.Text`、同层 `RequestUsageRecord` / `RequestCostEstimator`。

| 成员 | 说明 |
|---|---|
| `EmptySummary` | `最近一次请求：尚无（完成一次请求后，这里显示耗时、输入 / 输出 token 与费用估算）` |
| `DescribeScenario(scenario)` | 场景中文标签：`对话` / `审查` / `生成脚本` / `工具选择` / `AI 操作` |
| `FormatDuration(ms)` | 不足 1 分钟 `1.23s`（两位小数）；满 1 分钟 `1 分 5.00 秒`；负数按 0 |
| `FormatCost(cny)` | 固定 4 位小数 `¥0.0051`（不变文化；NaN / Infinity 按 0） |
| `FormatMetrics(record)` | 成功：`对话 · 模型 … · 耗时 1.23s · 输入 1,422 / 输出 286 / 合计 1,708 tokens（服务端 usage） · 费用约 ¥0.0051`（重试过追加 ` · 共尝试 N 次`；未知模型追加 `（默认单价）`；粗估 token 追加 `（按粗估 token）`）；失败：`… · 失败（Timeout）`（不显示费用） |
| `FormatSummary(record)` | `最近一次请求：` + `FormatMetrics`；null → `EmptySummary` |
| `FormatConsoleLog(record, logPath, writeError)` | `[AI 助手] 请求用量：{指标}；已追加到请求日志 {路径}`；写入失败时改为 `…；请求日志写入失败：{原因}` |
| `BuildJsonLine(record)` | 一行 JSON：`time` / `scenario` / `model` / `promptTokens` / `completionTokens` / `totalTokens` / `tokensEstimated` / `durationMs` / `attempts` / `success` / `errorKind` / `costCny`（不含换行，字符串做 JSON 转义） |
| `EscapeJsonString(value)`（internal） | JSON 字符串转义（引号 / 反斜杠 / 换行 / 回车 / 制表符 / 其余控制字符 → `\uXXXX`） |

**维护注意**：数字格式统一 `CultureInfo.InvariantCulture`（中文系统不能出现逗号小数点），金额固定 4 位小数；JSON 字段固定且**不得加入 Key / 请求头字段**（`BuildJsonLine_ContainsNoSecretFields`、`TryAppend_LogFileContainsNoSecretFields` 锁定）；改摘要 / 日志文案或字段顺序时同步 `RequestUsageLogTests` 与 `RequestUsageWriterTests`。

### 7.38 `RequestUsageWriter.cs`（用量日志落盘，W6-02）

- **位置 / 命名空间**：`Assets/Editor/Core/RequestUsageWriter.cs`，`UnityAiAssistant.Editor.Core`
- **类型**：`public static class RequestUsageWriter`
- **职责**：把用量记录追加写到 `{项目根}/Logs/ai-assistant-requests.jsonl`——整个用量功能里**唯一写文件的地方**。
- **依赖**：`System`、`System.IO`、`System.Text`、`RequestUsageRecord`、`RequestUsageLog`；不依赖 Unity API（测试可传临时目录）。

| 成员 | 说明 |
|---|---|
| `LogFolderName` / `LogFileName` / `LogRelativePath` | `Logs` / `ai-assistant-requests.jsonl` / `Logs/ai-assistant-requests.jsonl` |
| `HintText` | `请求明细追加到 Logs/ai-assistant-requests.jsonl（不记录 API Key / 请求头）。`（窗口底部提示） |
| `ResolveLogPath(dataPath)` | `{dataPath}/../Logs/ai-assistant-requests.jsonl` 规范化为绝对路径；`dataPath` 为空或异常返回空串 |
| `TryAppend(dataPath, record, out logPath, out error)` | 目录不存在自动创建 → `File.AppendAllText(logPath, BuildJsonLine(record) + "\n", new UTF8Encoding(false))`；成功返回 true 与完整路径；记录为空 / 路径为空 / IO 异常返回 false 与中文原因（不抛异常） |

**调用关系**：`AIAssistantWindow.RecordRequestUsage`（用 `Application.dataPath`）；`RequestUsageWriterTests`（传临时目录）。
**维护注意**：日志必须在 `Logs/` 下（已 gitignore，不入库）；追加写、UTF-8 无 BOM、每行一条 JSON；写失败只返回原因（窗口打 Warning），**不要抛异常影响请求结果**；不要把日志路径改成仓库内目录。

---

## 8. 配置、外部接口与日志

### 8.1 配置文件与路径

| 项 | 值 |
|---|---|
| 默认配置路径 | `%APPDATA%\UnityAiAssistant\ai-assistant.json`（仓库外，不入库） |
| 路径覆盖 | `EditorPrefs["UnityAiAssistant.ConfigPath"]`（设置页可改 / 恢复默认） |
| 旧版兼容路径 | `<项目根>/UserSettings/ai-assistant.local.json`（`.gitignore` 忽略，仅回退读取） |
| 环境变量 | `DEEPSEEK_API_KEY`（优先级最高） |
| JSON 字段 | `provider`（固定写 `deepseek`）、`baseUrl`、`model`、`apiKey` |
| 编码 | UTF-8 无 BOM；保存时 `JsonUtility.ToJson(local, true)` 缩进 |
| 验证逻辑 | Key 非空 + `baseUrl` 为 http/https 绝对地址（保存时同样校验） |
| 请求用量日志（W6-02） | `<项目根>/Logs/ai-assistant-requests.jsonl`（JSON Lines，UTF-8 无 BOM，追加写；`Logs/` 已 gitignore，不入库；只含统计字段，无 Key） |

### 8.2 外部接口（OpenAI 兼容）

**请求**：

```
POST {baseUrl}/chat/completions
Content-Type: application/json; charset=utf-8
Authorization: Bearer <API Key>
```

```json
{
    "model": "deepseek-chat",
    "messages": [
        { "role": "system", "content": "System Prompt（W3-03 起默认带上，窗口开关可关闭）" },
        { "role": "user", "content": "用户的问题" }
    ],
    "stream": false,
    "max_tokens": 1024
}
```

> 流式请求（`SendChatStreamAsync`，W3-01）只把 `"stream"` 改为 `true`，其余字段相同。  
> W3-03：可选 `system` 消息必须排在最前（默认 `SystemPrompt.Default`，643 字符）；未启用时 `messages` 只有 `user` 一条，与旧请求体逐字节一致。`stream:true` 时同样适用。  
> W3-04：`user` 的 `content` 可能不再是原始问题，而是 `ContextPacker.BuildUserMessage` 拼好的整段文本（说明 + `【选中脚本】路径（用量 / 截断信息）` + ` ```csharp ` 代码块 + 截断注释 + `【问题】` + 原始问题），结构见 §6.9；请求体字段与发送方式不变。

**成功响应（节选字段）**：

```json
{
    "choices": [
        { "index": 0, "message": { "role": "assistant", "content": "模型回复" } }
    ],
    "usage": { "prompt_tokens": 8, "completion_tokens": 30, "total_tokens": 38 }
}
```

**错误响应（节选字段）**：

```json
{ "error": { "message": "Authentication Fails", "type": "authentication_error", "code": "invalid_request_error" } }
```

**流式成功响应（SSE，`stream:true`；节选自 `docs/practice/W3-01-sse-sample.txt`）**：

```text
data: {"id":"...","choices":[{"index":0,"delta":{"role":"assistant","content":""},"finish_reason":null}]}

data: {"id":"...","choices":[{"index":0,"delta":{"content":"S"},"finish_reason":null}]}
...（逐块 delta.content，共 100 条 data:）...
data: {"id":"...","choices":[{"index":0,"delta":{"content":""},"finish_reason":"stop"}],"usage":{"prompt_tokens":18,"completion_tokens":97,"total_tokens":115}}

data: [DONE]
```

> 注意：响应块里的 `model` 可能回显为 `deepseek-flash`（请求的是 `deepseek-chat`），代码里不要拿响应 `model` 做判断。

**带 tools 的请求体（W5-03，`SendChatAsync` 传入 `toolsJson`；节选）**：

```json
{
    "model": "deepseek-chat",
    "messages": [
        { "role": "system", "content": "你是 Unity 编辑器操作助手。…" },
        { "role": "user", "content": "把 Cube 改名" }
    ],
    "stream": false,
    "max_tokens": 1024,
    "tools": [
        {
            "type": "function",
            "function": {
                "name": "rename_objects",
                "description": "给当前场景中名称包含 keyword 的所有 GameObject 在原名前加上 prefix 前缀…",
                "parameters": {
                    "type": "object",
                    "properties": {
                        "keyword": { "type": "string", "description": "名称关键字（区分大小写的包含匹配）…" },
                        "prefix": { "type": "string", "description": "加在原名前面的前缀…" }
                    },
                    "required": ["keyword", "prefix"]
                }
            }
        }
    ],
    "tool_choice": "auto"
}
```

> `tools` 数组共 4 个 function（`create_object` / `rename_objects` / `set_property` / `add_component`），完整缩进版见仓库根 `tools.json`；紧凑版（单行）由 `EditorToolDefinitions.BuildToolsJson()` 生成塞进请求体。`toolsJson` 为 null / 空白时不发 `tools` / `tool_choice`，请求体与旧版逐字节一致。

**带 `tool_calls` 的响应（W5-03；节选）**：

```json
{
    "choices": [
        {
            "index": 0,
            "message": {
                "role": "assistant",
                "content": "",
                "tool_calls": [
                    {
                        "id": "call_00_xxx",
                        "type": "function",
                        "function": { "name": "rename_objects", "arguments": "{\"keyword\": \"Cube\", \"prefix\": \"Renamed_\"}" }
                    }
                ]
            },
            "finish_reason": "tool_calls"
        }
    ],
    "usage": { "prompt_tokens": 1369, "completion_tokens": 56, "total_tokens": 1425 }
}
```

> 实测（`deepseek-flash`）：`content` 为空字符串、`finish_reason = "tool_calls"`、`tool_calls[i]` 带 `index` 字段；`arguments` 是 **JSON 字符串**（值里可能带空格），需要再解析一次才是参数对象（W5-04 由 `ToolArguments` / `ToolInvocation` 二次解析与校验）。

**多轮工具对话请求体（W5-04，`SendChatWithMessagesAsync` + `ToolConversation.ToMessagesJson()`；节选）**：

```json
{
    "model": "deepseek-chat",
    "messages": [
        { "role": "system", "content": "你是 Unity 编辑器操作助手。…" },
        { "role": "user", "content": "给所有 Cube 加 Prop_ 前缀并标记 static" },
        {
            "role": "assistant",
            "content": "",
            "tool_calls": [
                {
                    "id": "call_00_xxx",
                    "type": "function",
                    "function": { "name": "rename_objects", "arguments": "{\"keyword\":\"Cube\",\"prefix\":\"Prop_\"}" }
                }
            ]
        },
        {
            "role": "tool",
            "tool_call_id": "call_00_xxx",
            "content": "{\"ok\":true,\"tool\":\"rename_objects\",\"message\":\"已将 1 个物体改名：Cube → Prop_Cube。\",\"affected\":[\"Prop_Cube\"]}"
        }
    ],
    "stream": false,
    "max_tokens": 1024,
    "tools": [ … 4 个 function … ],
    "tool_choice": "auto"
}
```

> 约束：`assistant.tool_calls[i].id` 与 `tool.tool_call_id` 必须一致（模型 id 缺失时 `EffectiveCallId` 生成 `call_1` 起兜底）；`arguments` 与 `tool.content` 都是 **JSON 字符串**（各需再转义一层）；强制总结轮（达到 `MaxToolRounds` 后）不带 `tools` / `tool_choice`，system 替换为 `SystemPrompt + "\n" + SummaryInstruction`。真实试跑 3 轮：第 1 轮 `rename_objects`（prompt 1,422 / completion 65）→ 第 2 轮 `set_property`（1,534 / 82）→ 第 3 轮 `stop` 中文总结（1,662 / 79）。

### 8.3 Console 日志约定

| 前缀 | 示例 / 含义 | 级别 |
|---|---|---|
| `[LLMClient] POST {url}` + `请求体: {...}` | 请求开始（**不含 Key**） | Log |
| `[LLMClient] 请求成功：prompt_tokens=...，completion_tokens=...，total_tokens=...` | 成功与用量 | Log |
| `[LLMClient] 请求已取消。` | 用户在逐帧循环中取消 | Log |
| `[LLMClient] 第 n/3 次请求失败（Kind）：原因，x 秒后重试。` | 自动重试前提示 | Warning |
| `[LLMClient] 请求超时（超过 30 秒）...` / 各类错误中文提示 | 失败最终原因 | Warning |
| `[LLMClient] 响应解析失败：...` | JSON 结构不符合预期 | Warning |
| `[AI 助手] 发送时发生未预期异常：...` | 窗口侧兜底异常（正常不应出现） | Error |
| `[LLMClient] POST {url}（流式，temperature=0.5，max_tokens=2048，超时=60s，已使用 System Prompt N 字符）` 或 `（流式，temperature=1，max_tokens=1024，超时=30s，未使用 System Prompt）` + `请求体: {...}` | 流式请求开始（**不含 Key**）；W3-03 起标注是否带 system 消息及字符数，W5-01 起标注 `max_tokens`，W6-01 起第一行固定输出生效参数 `temperature=…，max_tokens=…，超时=…s`（来自 `FormatRequestParamsLog`，不展开请求体即可核对） | Log |
| `[LLMClient] POST {url}（temperature=…，max_tokens=…，超时=…s，已使用 System Prompt …）` / `（多轮消息，temperature=…，max_tokens=…，超时=…s，已附带工具定义（N 字符））` + `请求体: {...}` | W6-01：非流式（发送 / 工具选择）与多轮消息（AI 操作）请求第一行的同款参数摘要；参数为客户端快照值（设置页 → `CreateClient`） | Log |
| `[AI 助手] 请求用量：对话 · 模型 deepseek-chat · 耗时 1.23s · 输入 1,422 / 输出 286 / 合计 1,708 tokens（服务端 usage） · 费用约 ¥0.0051；已追加到请求日志 F://…//Logs//ai-assistant-requests.jsonl` | W6-02 每次请求结束后：场景 / 模型 / 耗时（含重试）/ 输入·输出·合计 token（服务端 usage 或「按字符粗估」）/ 费用估算（未知模型标「默认单价」、粗估 token 标「按粗估 token」、重试过标「共尝试 N 次」）；失败显示 `失败（错误类别）`、不显示费用；末段给出请求日志路径 | Log |
| `[AI 助手] 请求用量：…；请求日志写入失败：{原因}` | W6-02 请求日志写盘失败（`Logs/` 被占 / 权限不足等）：只打 Warning，请求结果与窗口底部摘要不受影响 | Warning |
| `[LLMClient] 流式请求成功：prompt_tokens=...，completion_tokens=...，total_tokens=...，finish_reason=stop，增量块=N，共 M 字符` | 流式完成、用量与 `finish_reason`（W5-01 起） | Log |
| `[LLMClient] 流式请求已取消：已收到 N 个增量块、M 字符，已中止 UnityWebRequest（发起后 X.XX 秒）。` | 流式取消（`Abort()` 后打印；窗口仍保留已输出内容） | Log |
| `[AI 助手] 用户点击停止，正在中止请求…` | 用户点击「停止」、置位取消令牌 | Log |
| `[AI 助手] 请求已停止：点击停止到结束耗时 X ms，已保留 N 字符，按钮已恢复为「发送」。` | 停止流程结束（「耗时」应远小于 1000 ms，用于验收「1 秒内结束」） | Log |
| `[AI 助手] System Prompt：已启用；输出结构检查：完整（结论 → 代码 → 注意事项）。` | W3-03 成功后的结构检查（启用了 System Prompt 且三节齐全） | Log |
| `[AI 助手] System Prompt：未启用；输出结构检查：缺少或顺序不对：结论、代码、注意事项。` | W3-03 对比组（未启用 System Prompt 时常见三节全缺） | Log |
| `[AI 助手] 上下文打包：Assets/…；已截断，原文 21,297 字符，仅发送前 7,955 字符（13,342 字符未发送）；脚本约 3,978 tokens；System Prompt 未启用；整条请求估算约 4,007 tokens（含问题 58 字符），服务端 usage.prompt_tokens=2409。` | W3-04 附带脚本成功：截断情况、脚本 / 整条请求估算与真实 `prompt_tokens` 对照 | Log |
| `[AI 助手] 上下文打包：未附带脚本（未启用）；服务端 usage.prompt_tokens=25。` | W3-04 未附带脚本（开关关闭，或开关打开但选不中脚本时括号内为原因） | Log |
| `[AI 助手] 输出区代码块：共 1 个代码块（均已闭合），共 58 字符。` | W3-05 回复成功：识别到的代码块数量、是否存在未闭合块、正文总字符数；无块时为 `未发现代码块。` | Log |
| `[AI 助手] 已复制代码块 #1（C#，58 字符）到剪贴板。` | W3-05 点击「复制代码」：编号、语言显示名（无语言为「代码」）与正文字符数 | Log |
| `[AI 助手] 审查输入：Assets/Scripts/Test/BadExample.cs；文件名 BadExample.cs；总行数 33 行；字符数 1,072 字符；带行号后 1,231 字符（约 616 tokens）。` | W4-01 点击「审查选中脚本」/ 菜单 `Tools/AI 助手/审查选中脚本`：路径、文件名、总行数、字符数与带行号后的估算；带行号后超 8,000 字符时追加 `已超过上下文打包预算（8,000 字符），未截断。` | Log |
| `[AI 助手] 无法准备审查输入：当前没有选中任何资源：请先在 Project 窗口选中一个 .cs 脚本` | W4-01 未选中 / 场景对象 / 文件夹 / 非 `.cs` / 读取失败时的中文原因（与 W3-04 共用文案） | Warning |
| `[AI 助手] 审查请求：Assets/Scripts/Test/BadExample.cs；带行号脚本 1,231 字符；审查 System Prompt 1,145 字符；user message 1,328 字符；整条请求估算约 1,237 tokens。` | W4-02 审查请求发出前：带行号脚本 / 审查 Prompt / user message 字符数与整条请求估算（2 字符 ≈ 1 token） | Log |
| `[AI 助手] 审查结果：解析成功，共 4 条问题（高 1 / 中 2 / 低 1）；原始回复 612 字符。` | W4-02 审查成功：条数、各严重度计数、原始回复字符数；有跳过 / 越界 / 未识别严重度时追加 `字段不全已跳过 M 条` / `行号超出范围 R 条（共 L 行）` / `未识别严重度 U` | Log |
| `[AI 助手] 审查结果：结构化解析失败（JSON 数组未闭合（可能回复被截断）），已降级为纯文本显示；原始回复 498 字符。` | W4-02 解析失败降级：中文原因 + 保留的原始回复字符数 | Log |
| `[AI 助手] 无法审查选中脚本：{中文原因}` | W4-02 点「审查选中脚本」/ 菜单时未选中或选不中可用脚本（不发请求） | Warning |
| `[AI 助手] 审查请求已停止：点击停止到结束耗时 X ms，已保留 N 字符，按钮已恢复为「发送」。` | W4-02 审查请求中途点「停止」 | Log |
| `[AI 助手] 审查时发生未预期异常：...` | W4-02 审查流程兜底异常（正常不应出现） | Error |
| `[AI 助手] 已定位问题：Assets/Scripts/Test/BadExample.cs:9（第 9 行），已调用 AssetDatabase.OpenAsset 在外部脚本编辑器打开。` | W4-03 点击问题卡片 / 「定位」成功；越界钳制时输出 `请求第 44 行超出脚本总行数 33，已改为第 33 行（路径:33）…` | Log |
| `[AI 助手] 定位问题失败：{原因}（Assets/…/BadExample.cs:12）；已把位置复制到剪贴板，可手动跳转。` | W4-03 打开脚本失败（脚本被删 / 改名 / 外部编辑器未配置 / 异常）；位置已写入剪贴板兜底 | Warning |
| `[AI 助手] 已复制问题到剪贴板：Assets/Scripts/Test/BadExample.cs:9 【高】（N 字符）。` | W4-03 点击问题「复制」：位置、严重度标记与写入剪贴板的文本字符数 | Log |
| `[AI 助手] 已导出审查报告：F:\…\review-report-20261229-174530.md（同时更新 F:\…\review-report.md）；共 4 条问题；2,345 字符。` | W4-05 点击「导出报告 (.md)」成功：时间戳文件、固定名文件、问题条数、报告字符数 | Log |
| `[AI 助手] 导出审查报告失败：{原因}。` | W4-05 导出失败（目录 / 报告为空或写入异常）；窗口状态行同时显示 `导出失败：{原因}` | Warning |
| `[AI 助手] 已复制审查报告到剪贴板：BadExample.cs，共 4 条问题（2,345 字符）。` | W4-05 点击「复制报告」 | Log |
| `[AI 助手] 已复制问题清单到剪贴板：BadExample.cs，共 4 条问题（312 字符）。` | W4-05 点击「复制问题清单」 | Log |
| `[AI 助手] 生成请求：需求 42 字符；生成 System Prompt 1,076 字符；user message 112 字符；整条请求估算约 594 tokens。` | W5-01 点击「生成脚本」发出请求前：需求 / Prompt / user message 字符数与整条请求 token 粗估 | Log |
| `[AI 助手] 生成结果：解析成功，类名 BatchRenameTool；保存路径 Assets/Editor/Generated/BatchRenameTool.cs（仅生成，尚未保存）；89 行 / 2,898 字符；检查全部通过；原始回复 3,050 字符。` | W5-01 生成回复解析成功：类名、建议保存路径（W5-02 起注明「仅生成，尚未保存」）、行数 / 字符数、检查结论、原始回复字符数；未通过时 `检查未通过 K 项` | Log |
| `[AI 助手] 生成结果：脚本解析失败（模型回复达到 max_tokens 上限被截断（finish_reason = length），脚本不完整；请重试或把需求拆小），已按纯文本保留原始回复，未生成保存路径；原始回复 K 字符。` | W5-01 解析失败（截断 / 无代码 / 无 class / 大括号不配平）：中文原因 + 原始回复字符数；窗口「脚本生成」区同时显示 Warning HelpBox | Warning |
| `[AI 助手] 无法生成脚本：输入框为空，请先填写需求。` | W5-01 输入框为空点「生成脚本」（不发请求）；窗口状态行同步提示 | Warning |
| `[AI 助手] 已复制生成的脚本：BatchRenameTool（2,898 字符）到剪贴板。` | W5-01 点击「复制脚本」：类名与字符数 | Log |
| `[AI 助手] 生成请求已停止：点击停止到结束耗时 X ms，已保留 N 字符，按钮已恢复为「发送」。` | W5-01 生成请求中途点「停止」 | Log |
| `[AI 助手] 已保存生成的脚本：Assets/Editor/Generated/BatchRenameTool.cs（类名 BatchRenameTool，89 行 / 2,898 字符）；已触发 AssetDatabase.Refresh，未自动执行脚本。` | W5-02 确认保存成功：目标路径、类名、行数 / 字符数；明确「未自动执行」 | Log |
| `[AI 助手] 已取消保存生成的脚本：Assets/Editor/Generated/BatchRenameTool.cs（未写入文件）。` | W5-02 确认框点「取消」：未写入任何文件 | Log |
| `[AI 助手] 拒绝保存生成的脚本（{路径}）：{中文原因}。` | W5-02 目录护栏拒绝（路径越界 / 非法文件名等），不弹确认框、不创建文件；窗口状态行同时显示 `保存被拒绝：{原因}` | Warning |
| `[AI 助手] 保存生成的脚本失败：{原因}。` | W5-02 写盘失败（已存在未确认覆盖 / IO 异常）；窗口状态行同时显示 `保存失败：{原因}` | Warning |
| `[工具选择] 请求：附带 4 个工具定义（tools JSON N 字符），指令：把 Cube 改名` | W5-03 点击「测试工具选择」请求前：工具个数、tools JSON 字符数与指令原文 | Log |
| `[工具选择] 模型返回 1 个 tool call：rename_objects({"keyword":"Cube","prefix":"Renamed_"})` | W5-03 模型返回 tool call：个数与「工具名(参数 JSON)」；窗口状态行显示 `模型选择了 N 个工具调用（W5-03 仅展示，不执行）：…` | Log |
| `[工具选择] 模型没有返回 tool call（finish_reason=stop）。` | W5-03 模型没有返回 tool call（如指令与场景无关，模型直接文字回答）；输出区摘要后追加模型原始回复 | Warning |
| `[AI 助手] 工具选择：输入框为空，未发起请求。` | W5-03 输入框为空点「测试工具选择」 | Warning |
| `[AI 助手] 工具选择请求已停止，按钮已恢复为「发送」。` | W5-03 工具选择请求中途点「停止」 | Log |
| `[AI 助手] 工具选择时发生未预期异常：...` | W5-03 工具选择流程兜底异常（正常不应出现） | Error |
| `[AI 操作] 请求：附带 4 个工具定义（tools JSON N 字符），最多 3 轮工具调用，指令：…` | W5-04 点击「执行 AI 操作」请求前：工具个数、tools JSON 字符数、轮次上限与指令原文 | Log |
| `[AI 操作] 第 R 轮请求模型（messages N 条）…` | W5-04 每轮请求前：轮次与当前 messages 条数（含 system） | Log |
| `[AI 操作] 第 R 轮模型返回 tool call：rename_objects({…})` | W5-04 模型返回 tool call：轮次与「工具名(参数 JSON)」；随后弹确认框 | Log |
| `[AI 操作] 执行 #1 rename_objects ✓：已将 1 个物体改名：Cube → Prop_Cube。` | W5-04 单个工具执行结果（`✓` 成功 / `✗` 失败 + 中文说明） | Log |
| `[AI 操作] 第 R 轮执行完成：成功 X 个，失败 Y 个。` | W5-04 一轮工具执行完成后的统计 | Log |
| `[AI 操作] 用户取消执行（第 R 轮），场景未修改。` | W5-04 确认框点「取消」：本轮及后续都不执行；窗口状态行 `已取消执行：未对场景做任何修改。` | Log |
| `[AI 操作] 已达到工具调用轮次上限（3 轮），不再执行新的工具调用，改为强制总结。` | W5-04 循环跑满 `MaxToolRounds` 仍未结束：不带 tools 再请求一次强制总结 | Log |
| `[AI 操作] 完成：共 R 轮模型请求，执行 N 个工具调用。` / `…执行 N 个工具调用（成功 X 个，失败 Y 个）。` | W5-04 AI 操作完成：轮次与累计执行个数；W5-05 有失败调用时追加「成功 X 个，失败 Y 个」，无失败保持原文案；窗口状态行同步提示可 Ctrl+Z 撤销 | Log |
| `[AI 操作] 回滚本次 Undo 组失败（可手动 Ctrl+Z 检查场景）：{类型}: {消息}` | W5-05 失败 / 异常后 `Undo.RevertAllDownToGroup` 本身出错（极少见），只打 Warning 不抛异常 | Warning |
| `[AI 操作] 模型没有返回 tool call（finish_reason=stop）。` | W5-04 第 1 轮模型直接文字回答（指令不需要操作场景）；输出区摘要后追加原始回复 | Warning |
| `[AI 操作] 工具 {工具名} 执行异常：{类型}: {消息}` | W5-04 `ToolExecutor` 兜底异常（结果回传失败说明，不抛异常） | Warning |
| `[AI 助手] AI 操作：输入框为空，未发起请求。` | W5-04 输入框为空点「执行 AI 操作」 | Warning |
| `[AI 助手] AI 操作已停止，按钮已恢复为「发送」。` | W5-04 AI 操作中途点「停止」（已执行的工具调用保留在场景中，可用 Ctrl+Z 撤销） | Log |
| `[AI 助手] AI 操作时发生未预期异常：...` | W5-04 流程兜底异常（正常不应出现） | Error |
| `[LLMClient] 第 n/3 次流式请求失败（Kind）：原因，x 秒后重试。` | 流式自动重试前（仅尚未输出内容时） | Warning |
| `[LLMClient] 流式请求超时（超过 30 秒没有收到新内容）：...` | 流式空闲超时 | Warning |
| `[LLMClient] 流式响应提前结束（未收到 [DONE] 或 finish_reason）：...` / `流式响应返回错误：...` | 流被截断 / 接口 error 块 / 非法 JSON | Warning |

> 排查提示：看到「HTTPS 证书校验失败（Unable to complete SSL connection）」时先查系统代理（Clash Verge 7897 节点 TLS 握手失败），不是 Key 配错；用 curl 直连 `/models` 可快速区分。

---

## 9. 如何扩展本文档（维护约定）

### 9.1 每次任务收尾的固定动作

按以下顺序更新，**不重排旧内容**：

| 发生了什么 | 必须更新哪里 |
|---|---|
| 新提交（代码 / 文档） | §4 对应阶段表格**末尾加一行**：提交号、日期、任务、改动要点、影响文件；更新顶部「最后更新 / 对应代码状态 / 阶段」 |
| 新增脚本 | §3 目录树加一行；§7.1 索引表加一行；§7 新增该脚本小节（复制下方模板）；若新增测试，同步 §7.7 表与顶部测试总数 |
| 修改已有脚本的职责 / 成员 | 改对应 §7.x 的成员表与「维护注意」；若调用关系变了，改 §6 流程图与步骤表；更新行数（如保留行数列） |
| 新增 / 修改配置项、路径、环境变量 | §6.2 流程图、§7.3、§8.1 |
| 新增错误类型 / 状态码分支 / 重试规则 | §6.3 表格、§7.2、§7.4、对应测试 |
| 新增 UI 窗口或按钮 | §5.1 分层图、§6 增加流程小节、§7 对应窗口小节 |
| 新增周 / 新阶段 | §4.1 总览加一行；新增 §4.x 小节；必要时补「这一阶段解决了什么」 |

### 9.2 新增脚本的详情模板（复制后填写）

```markdown
### 7.x `文件名.cs`（一句话职责）

- **位置 / 命名空间**：`Assets/...`，`UnityAiAssistant.Editor.Xxx`
- **类 / 类型**：`public ...`
- **职责**：（3 句以内，说清输入、输出、边界）
- **依赖**：（引用了哪些 Unity / 系统 / 本项目类型）

**关键成员**：

| 成员 | 类型 | 说明 |
|---|---|---|
|  |  |  |

**调用关系**：
- 谁调用它：
- 它调用谁：

**维护注意**：
- （修改时容易踩的坑、必须同步改的地方）
```

### 9.3 新增任务的提交前检查清单

- [ ] 代码/文档改动已自查 diff；无真实 Key（`git grep -nE "sk-[A-Za-z0-9]{10,}" -- . ':!*.meta'` 无结果）
- [ ] 新文件带 `.meta`（如涉及 Unity 资源）
- [ ] Unity Console 0 error（不引入新 warning）；全量 Test Runner 通过
- [ ] 本文档 §4 时间线、§7 脚本说明已按 §9.1 同步；顶部版本行已更新
- [ ] 如涉及规范 / 坑点：同步 `AGENTS.md`（必要时升版本号）
- [ ] 任务粒度提交并推送 `origin/main`

### 9.4 文档质量约定

1. **一表一事实**：表格行只写已验证事实；不确定的内容不写，或标注「待验证」并在验证后删除标注。
2. **代码块可复制**：命令、JSON、流程文本可直接复制；不要把关键路径写死为某台机器的绝对路径（`%APPDATA%`、`<项目根>` 这类占位写法优先）。
3. **章节编号稳定**：新增小节用「追加」的方式（如 7.9、4.6），不插入打乱编号，避免外部链接失效。
4. **控制长度**：每个脚本小节 ≤ 60 行；细节写进代码注释，文档保留结构、接口、调用关系与维护提醒。

---

## 10. 相关文档与术语

### 10.1 相关文档

| 文档 | 内容 |
|---|---|
| [`README.md`](../README.md) | 仓库入口（W6-03 项目叙事：30 秒看懂 / 四道闸门 / 可复现数字 / 4 张实机截图 / 功能清单 14 项 / Mermaid 架构图 / 三步安装与配置 / 4 个使用示例 / 已知限制 / Roadmap；W6-04 新增「技术文章」入口；W6-05 新增「发布版本」入口、许可证节与 v1.0 链接；W6-06 学习进度 6/6） |
| [`docs/images/README.md`](images/README.md) | W6-03 README 截图清单：`01-main-window.png` ~ `04-generate-script.png` 4 张实机截图的尺寸、画面、截法与脱敏要求（同名覆盖替换） |
| [`AGENTS.md`](../AGENTS.md) | 项目约定 v1.6：环境、命名、红线、验收、已知坑、§9 评测基线（第 6 周 W6-01 ~ W6-06） |
| [`docs/weekly/week1.md`](weekly/week1.md) | 第 1 周复盘（工具与规范就位） |
| [`docs/weekly/week2.md`](weekly/week2.md) | 第 2 周复盘（最小闭环，40 测试） |
| [`docs/weekly/week3.md`](weekly/week3.md) | 第 3 周复盘（流式输出 + 上下文打包 + 代码块复制，116 测试） |
| [`docs/weekly/week4.md`](weekly/week4.md) | 第 4 周复盘（代码审查：4 雷 5 次全检出 / 行号 100% / 误报 0，测试 116 → 280） |
| [`docs/weekly/week5.md`](weekly/week5.md) | 第 5 周复盘（生成 Editor 脚本 + Tool Calling：5 条指令 5/5、3 个生成脚本编译 0/0、测试 280 → 489） |
| [`docs/weekly/week6.md`](weekly/week6.md) | 第 6 周复盘（作品化：设置页 / 用量与成本 / README / 技术文章 / v1.0 发布；发布数据快照 + 第 7 周决定：按原计划做 AI NPC 对话 Demo；测试 489 → 556） |
| [`docs/demo/README.md`](demo/README.md) | W5-06 demo v1 脚本、分镜与录制清单（60–90 秒；视频 `demo-v1.mp4` 12-31 决定暂时跳过，W6-05 复核仍不录，需要时按清单录制） |
| [`docs/practice/W2-05-review.md`](practice/W2-05-review.md) | W2-05 代码审查记录（13 条 → 采纳 5 / 不采纳 8） |
| [`docs/practice/W1-05-api-test.md`](practice/W1-05-api-test.md) | W1-05 接口验证记录 |
| [`docs/practice/W3-01-sse-notes.md`](practice/W3-01-sse-notes.md) | W3-01 SSE 原始抓包分析与实现要点 |
| [`docs/practice/W3-01-sse-sample.txt`](practice/W3-01-sse-sample.txt) | W3-01 SSE 原始响应样例（100 条 `data:`） |
| [`docs/practice/W3-03-system-prompt-compare.md`](practice/W3-03-system-prompt-compare.md) | W3-03 有 / 无 System Prompt 对比记录 |
| [`docs/practice/W3-04-context-pack-notes.md`](practice/W3-04-context-pack-notes.md) | W3-04 上下文打包实测记录、设计要点与边界 |
| [`docs/practice/W3-05-code-block-notes.md`](practice/W3-05-code-block-notes.md) | W3-05 代码块解析与一键复制：验收、实现要点、滚动条样式警告踩坑与修复 |
| [`docs/practice/W4-01-review-input-notes.md`](practice/W4-01-review-input-notes.md) | W4-01 审查输入准备：行号规则、`BadExample.cs` 实测、验收与边界 |
| [`docs/practice/W4-02-review-prompt-notes.md`](practice/W4-02-review-prompt-notes.md) | W4-02 审查 Prompt 与输出 Schema：解析容错、降级策略、实测与边界 |
| [`docs/practice/W4-03-review-list-notes.md`](practice/W4-03-review-list-notes.md) | W4-03 审查结果列表与定位：行号钳制、OpenAsset 跳行、卡片 / 复制交互与边界 |
| [`docs/practice/W4-04-eval-record.md`](practice/W4-04-eval-record.md) | W4-04 埋雷脚本评测：5 次结果、检出率 100%、误报 0、逐轮明细与复现步骤 |
| [`docs/practice/W4-05-export-report-notes.md`](practice/W4-05-export-report-notes.md) | W4-05 审查报告导出：报告结构、写盘约定、转义与边界、验收步骤 |
| [`docs/practice/W5-01-gen-script-notes.md`](practice/W5-01-gen-script-notes.md) | W5-01 自然语言生成 Editor 脚本：生成 Prompt、解析与截断修正、3 次试跑、验收与边界 |
| [`docs/practice/W5-02-save-guard-notes.md`](practice/W5-02-save-guard-notes.md) | W5-02 生成脚本写入文件与安全护栏：目录护栏、确认框、落盘与刷新、界面修正、验收与边界 |
| [`docs/practice/W5-03-tool-schema-notes.md`](practice/W5-03-tool-schema-notes.md) | W5-03 工具 Schema 与 `tool_calls` 解析：4 个工具定义、`tools.json`、请求体与解析、试跑结果、验收与边界 |
| [`docs/practice/W5-04-tool-executor-notes.md`](practice/W5-04-tool-executor-notes.md) | W5-04 本地工具执行器与多轮回调：参数解析、4 个工具执行与 Undo、多轮 messages 与确认框、3 轮试跑、验收与边界 |
| [`docs/practice/W5-05-e2e-failure-notes.md`](practice/W5-05-e2e-failure-notes.md) | W5-05 端到端测试与失败护栏：5 条指令 5/5、模糊指令护栏、失败回滚 Undo 组、`tag` 预校验、`ToolExecutorTests` 18、验收与边界 |
| [`docs/practice/W6-01-request-settings-notes.md`](practice/W6-01-request-settings-notes.md) | W6-01 设置页请求参数与窗口状态条：EditorPrefs 存参数、无需重启生效、顶部状态条与参数摘要、日志首行参数摘要、验收与边界 |
| [`docs/practice/W6-02-usage-cost-notes.md`](practice/W6-02-usage-cost-notes.md) | W6-02 请求用量统计、费用估算与请求日志：usage 优先 / 字符粗估、单价表、窗口底部摘要、jsonl 日志（不含 Key）、验收与边界 |
| [`docs/practice/W6-03-readme-notes.md`](practice/W6-03-readme-notes.md) | W6-03 项目叙事 README：README 新结构、4 张实机截图的尺寸与画面、Mermaid 架构图、链接与数字核对、设计取舍与边界 |
| [`docs/articles/w6-04-technical-article.md`](articles/w6-04-technical-article.md) | W6-04 技术文章正文源稿（约 1,926 汉字，5 节；掘金发布：<https://juejin.cn/post/7725440102507905051>） |
| [`docs/articles/w6-04-publish-guide.md`](articles/w6-04-publish-guide.md) | W6-04 发布指南：主 / 备选标题、摘要、标签、配图上传表、掘金 / 知乎 / 公众号步骤、发布前检查清单 |
| [`docs/practice/W6-04-article-notes.md`](practice/W6-04-article-notes.md) | W6-04 技术文章：5 节结构、掘金发布结果（规范链接 / 2 张配图）、字数与数字核对、设计取舍与边界 |
| [`docs/release/v1.0.md`](release/v1.0.md) | W6-05 v1.0 发布说明源稿（GitHub Release 正文；<https://github.com/StrangeHeart/unity-ai-editor-assistant/releases/tag/v1.0>） |
| [`docs/practice/W6-05-release-notes.md`](practice/W6-05-release-notes.md) | W6-05 v1.0 发布：发布前扫描、LICENSE 与 Release Notes、tag `v1.0`、转公开、GitHub Release 与验证、演示视频暂不录 |

### 10.2 术语表

| 术语 | 说明 |
|---|---|
| LLM | 大语言模型；本项目通过 OpenAI 兼容接口调用 |
| OpenAI 兼容接口 | `POST /chat/completions`，请求/响应字段与 OpenAI Chat Completions API 对齐（DeepSeek 等均兼容） |
| Editor-only | 只编入 `Assembly-CSharp-Editor`，只在 Unity 编辑器内运行，不进入 Player 构建 |
| EditMode 测试 | 不需要运行场景 / 进入 Play 模式的单元测试，放在 `Assets/Tests/Editor/` |
| SSE | Server-Sent Events，流式响应格式（`data: ...` 行，空行分隔，`[DONE]` 结束）；W3-01 起主链路使用 `stream:true` |
| 空闲超时 | 流式请求专用：连续 N 秒没收到任何新字节才判定超时（不是总时长），避免长回答被误杀 |
| EditorPrefs | Unity 编辑器的本机键值存储（Windows 在注册表），本项目用它存配置路径覆盖值 |
| 退避重试 | 失败后按递增间隔重试：本项目为 1s → 2s，最多重试 2 次 |
| 掩码 | 只展示 Key 后 4 位（如 `****e1cf`），界面与日志永不显示完整 Key |
