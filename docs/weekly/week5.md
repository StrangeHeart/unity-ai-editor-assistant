# 第 5 周复盘 · 核心功能 2 — 生成 Editor 脚本 + Tool Calling（2027-01-13 ~ 2027-01-19）

> 复盘时间：2026-12-31（提前完成：12-30 提前开工，两天做完 6 项）｜ 状态：✅ 已补全
> 工时口径（2026-12-22 起）：**不统计、不计算任何工时**（不填周工时 / 实际工时，也不做计划 vs 实际对比）；每日完成用时只记在本地 `笔记/每日记录.md`，不在周复盘汇总。
> 模板：`docs/weekly/_template.md` ｜ Excel 同步：待九思把「任务清单」W5-01 ~ W5-06 改为「已完成」（不填工时），并填「进度复盘」第 8 行

## 0. 本周三行（W5-06 验收）

1. **做了什么**：W5-01 ~ W5-06 六项全部完成——自然语言生成 Editor 脚本（`ScriptGenerationPrompt` / `GeneratedScriptResult` / `GeneratedScriptParser`，3 个真实需求全部五项检查通过且离线编译 0/0，截断 / 大括号不配平判失败）；保存确认与目录护栏（`GeneratedScriptWriter` 两道护栏 + 覆盖保护 + 不自动执行，窗口说明折叠 / 外层滚动 / 输出区固定高度修正）；4 个编辑器工具的 Function Calling Schema（`EditorToolDefinition` / `EditorToolDefinitions` / `ToolCall` + 仓库根 `tools.json`，真实接口两轮 5/5 返回预期 tool call）；本地工具执行器与两轮 / 多轮回调（`ToolArguments` / `ToolInvocation` / `ToolExecutionResult` / `ToolConversation` / `ToolAgentPrompt` / `ToolExecutor`，真实接口 3 轮跑通，每次调用一个 Undo 组）；端到端 5 条自然语言指令试跑 **5/5**（含模糊指令与错误对象）+ 失败护栏（模糊不猜不调工具、失败 / 异常回滚 Undo 组、失败不留空撤销记录、状态行标出成功 / 失败个数）+ `ToolExecutorTests` 18 个真实调用执行器；**489 个 EditMode 测试全绿**；`docs/weekly/week5.md` + `docs/demo/README.md`（demo v1 脚本与录制清单）+ README 功能清单草稿；`AGENTS.md` 升 v1.0。
2. **最大收获**：**「模型只负责决策，程序负责动作与兜底」在本周变成了可验收的四道闸门**——① 生成只是候选：五项静态检查 + 截断 / 括号配平判失败，不展示也不复制半截脚本；② 落盘只走唯一写盘点：`GeneratedScriptWriter` 先校验目录再弹确认框，越界连确认框都不弹，保存后只 `AssetDatabase.Refresh()` 不自动执行；③ 改场景只走 `ToolExecutor`：每次调用一个 Undo 组，校验全部在修改之前完成，失败 / 异常 `Undo.RevertAllDownToGroup` 回滚；④ 模型输出是候选：`tool_calls` 的 `arguments` 是 JSON 字符串要再解析，`content` 为空也能是成功，模型输出顺序 / 措辞不稳定，状态与统计一律由程序（`FormatCompletedStatus` 的成功 / 失败计数、`ToolExecutionResult`）生成。真实试跑也印证了「不按 schema 说话」：默认 `max_tokens=1024` 会把长脚本截断、初版工具 Prompt 让模型第 2 轮就停下、模糊指令要明确写「不猜、不调工具、直接追问」、错误对象要由执行器回错误给模型让它如实说明——这些问题单测都发现不了，只能靠真实接口试跑 + Unity 手测。
3. **下周想改的**：第 6 周进入「作品化」——第一动作先写 README「30 秒看懂」（它是什么、给谁用、怎么跑），再补截图 / 功能清单 / 架构图 / 安装与配置步骤 / 已知限制 / Roadmap；设置页与状态提示、日志与 token / 成本估算；发一篇技术文章；录 2–3 分钟演示视频并打 `v1.0` tag 发布 Release。先把本周的 60–90 秒 demo v1 录出来暴露交互卡点（脚本已写在 `docs/demo/README.md`）。

## 1. 一句话结论

6 项任务 6/6 完成：编辑器 AI 助手从「能问答、能审查」升级为「能生成工具脚本、能用自然语言 Tool Calling 改场景」——自然语言生成可编译的 Editor 脚本并带目录护栏落盘；4 个工具的中文 Schema 与 `tools.json`；确认后由本地执行器改场景、结果回传模型、多轮直到总结；5 条真实指令端到端 5/5、模糊指令不猜不调工具、错误对象不破坏场景、每次工具调用可 Ctrl+Z；测试 280 → 489（+209）；仍是一天集中做完（12-30 提前开工、12-31 收尾，实际 2 天，计划窗口 2027-01-13 ~ 01-19 提前 13 天），没达标的仍是开工天数（目标 ≥ 5 天）。

## 2. 任务与产出

> 口径（2026-12-22 起）：**不统计、不计算任何工时**（不填周工时 / 实际工时，也不做计划 vs 实际对比）。每日完成用时只记在本地 `笔记/每日记录.md`，不在周复盘汇总。

| 任务 | 状态 / 日期 | 产出 / 链接（commit、笔记、实测） |
|---|---|---|
| W5-01 自然语言生成 Editor 脚本 | ✅ 12-30 | 新增 `ScriptGenerationPrompt.cs`（`System` 1,076 字符：单文件单 `public class` + 类名与文件名一致 + 写全 using + 至少一个 `[MenuItem("Tools/...")]` + 无占位符 + 改场景 / 重命名 / 写文件前确认框与 Undo；`GeneratedFolder = "Assets/Editor/Generated"`、`MaxTokens = 4096`、`BuildUserMessage`）、`GeneratedScriptResult.cs`（原始回复 / 代码 / 类名 / 建议保存路径 / 行数 / 字符数 / 五项检查 / 占位符明细 / 失败原因）、`GeneratedScriptParser.cs`（`Parse(reply, truncated)`：截断优先失败、代码提取优先 csharp 且含 `class` 的围栏块并兼容裸代码、类名优先 `public class`、`BuildSavePath` 防路径越界、`HasBalancedBraces` 忽略注释 / 字符串、占位符检测、全部纯函数文案）；`LLMResult` 新增 `FinishReason`，`LLMClient.SendChatStreamAsync` 新增可选 `maxTokens` 并回填 `finish_reason`；窗口「生成脚本」按钮 + `GenerateScriptAsync` + 「脚本生成」区（类名 / 保存路径 / 五项 `✓✗` 清单 / 逐行完整代码预览 / 复制脚本 / 同名提醒），`minSize` 440×640；新增 `ScriptGenerationPromptTests` 12 + `GeneratedScriptParserTests` 47（280 → **339**）；记录 `docs/practice/W5-01-gen-script-notes.md`；提交 `2a4dd26` + 文档 `923c481` |
| W5-02 写入文件与安全护栏 | ✅ 12-30 | 新增 `GeneratedScriptWriter.cs`（`InspectTarget` 两道目录护栏：只允许 `Assets/Editor/Generated/{合法标识符}.cs`，字符串层拒绝绝对 / 盘符 / `:` / 空段 / `.` / `..` / 子目录 / 非法文件名 + `Path.GetFullPath` 前缀校验；`TrySave` 未确认不覆盖、UTF-8 无 BOM、末尾补换行、自动建目录；确认 / 保存 / 取消 / 拒绝 / 失败文案）；窗口「保存到 Assets/Editor/Generated」+ `SaveGeneratedScript`（护栏 → `EditorUtility.DisplayDialog` 确认（同名提示覆盖不可撤销、按钮「覆盖保存」）→ 写盘 → `AssetDatabase.Refresh()`，**不自动执行**）；界面修正：顶部说明默认折叠 + 流程提示、`OnGUI` 外层滚动、输出区固定高度 `Clamp(窗高×0.45, 240, 520)` + 底部「—— 已到最底部（输出共 N 行 / M 字符）——」；`GeneratedScriptParser` 文案改「尚未保存 / 保存时会弹覆盖确认」；新增 `GeneratedScriptWriterTests` 19 + `AIAssistantWindowTests` 3（339 → **361**）；记录 `docs/practice/W5-02-save-guard-notes.md`；提交 `e03757f` + 文档 `23bd308` |
| W5-03 定义工具（Function Calling）Schema | ✅ 12-30 | 新增 `EditorToolDefinition.cs`（`ToolParameter` 参数 Schema 工厂 `String` / `EnumString` / `NumberArray` + `EditorToolDefinition`）、`EditorToolDefinitions.cs`（4 个工具 `create_object(prefabName,name,position)` / `rename_objects(keyword,prefix)` / `set_property(name,property,value)`（13 项枚举）/ `add_component(name,component)` 中文 Schema + `SystemPrompt` + 紧凑 / 缩进 JSON 导出）、`ToolCall.cs`；仓库根新增 `tools.json`（4 工具缩进版 5,416 字节 / 4,026 字符，单测逐字符比对防漂移）；`LLMResult` 新增 `ToolCalls` / `HasToolCalls`；`LLMClient.SendChatAsync` 新增可选 `toolsJson`（请求体追加 `"tools":[...],"tool_choice":"auto"`，不传时与旧请求体逐字节一致），`ParseResponse` 解析 `choices[0].message.tool_calls`（跳过残缺项，请求 / 响应 DTO 分离）；窗口「工具调用（只选择，不执行）」区 + 「测试工具选择」；真实接口两轮 5/5 返回预期 tool call；新增 `EditorToolDefinitionsTests` 23 + `ToolCallTests` 17 + `LLMClientTests` 10（361 → **411**）；记录 `docs/practice/W5-03-tool-schema-notes.md`；提交 `60873b5` + 文档 `76d781d` |
| W5-04 实现本地工具执行器与两轮回调 | ✅ 12-30 | 新增 `ToolArguments.cs`（手写最小 JSON 解析）、`ToolInvocation.cs`（`ToolKind` + 4 工具参数校验：未知工具 / 缺参 / 空值 / 类型 / `position` 三元组 / `property` 13 项枚举）、`ToolExecutionResult.cs`（`{"ok","tool","message","affected"}` + ✓/✗ 行 + 日志 + 统计）、`ToolConversation.cs`（多轮 messages：system / user / assistant(`tool_calls`) / tool，`arguments` 二次转义、缺失 id 用 `call_N`、`ToMessagesJson(systemPromptOverride)`）、`ToolAgentPrompt.cs`（执行 Prompt「未完成继续调用工具、完成再总结」、`MaxToolRounds = 3`、确认框与全部文案）、`ToolExecutor.cs`（**唯一改场景入口**：`create_object` 内置几何体或 `Assets/` 预制体、`rename_objects` 遍历激活场景含未激活且跳过已带前缀、`set_property` 13 项属性、`add_component` 反射按类名查找且已存在不重复添加；每次调用 `IncrementCurrentGroup` + `CollapseUndoOperations` 合成一个 Undo 组；找不到对象 / 组件 / 预制体 / 标签或参数非法只报错不改场景）；`LLMClient` 抽出 `SendRequestWithRetryAsync`，新增 `SendChatWithMessagesAsync` + `BuildMessagesRequestBody`；窗口「工具调用」区改「W5-04：确认后执行 + 结果回传」+ 「执行 AI 操作」+ `RunToolAgentAsync`（每轮 `DisplayDialog` 确认 → 执行 → 回传 → 继续 / 总结，到上限不带 tools 强制总结）；真实接口 3 轮跑通（`rename_objects` → `set_property` → 中文总结）；新增 `ToolInvocationTests` 25 + `ToolExecutionResultTests` 10 + `ToolConversationTests` 18 + `LLMClientTests` 5（411 → **469**）；记录 `docs/practice/W5-04-tool-executor-notes.md`；提交 `e70a9cf` + 文档 `b105251` |
| W5-05 端到端测试与失败场景 | ✅ 12-31 | 5 条自然语言指令真实接口端到端试跑 **5/5**（验收线 ≥ 4/5）：多步「给所有 Cube 加 Prop_ 前缀并标记 static」3 轮 3 调用、创建 `Player`、给 `Sphere` 加 `Rigidbody`、模糊「把场景整理一下」不调工具直接追问、错误对象 `Wall` 记 1 次失败并如实报错且场景不变；`ToolAgentPrompt.SystemPrompt` 末尾加模糊 / 错误指令护栏；`FormatCompletedStatus/Log` 新增 `failedCount`（有失败写「成功 X 个，失败 Y 个，失败调用未修改场景；成功的改动可 Ctrl+Z 撤销」）；窗口 `RunToolAgentAsync` 累加失败数；`ToolExecutor` 失败 / 异常时 `Undo.RevertAllDownToGroup(undoGroup)` 回滚本次 Undo 组且成功才 `CollapseUndoOperations`（失败不留空撤销记录）、异常文案「已回滚本次改动，场景未修改」、`set_property(tag)` 先用 `IsTagDefined`（`InternalEditorUtility.tags`）预校验；新增 `ToolExecutorTests` 18 个（真实 `ToolExecutor`：改名 / 属性 / 组件 / 创建 / 未知工具 / 非法参数 / 失败不留空 Undo 组 / 一次 Ctrl+Z 整体撤销；复用 EditMode 运行器临时 untitled 场景）；`ToolConversationTests` 18 → 20（469 → **489**）；无头 Unity 验证 489/489 passed；记录 `docs/practice/W5-05-e2e-failure-notes.md`；提交 `5bec679` + 文档 `54bc03b` |
| W5-06 第 5 周复盘 + 录制 demo | ✅ 12-31 | 本篇 `docs/weekly/week5.md`（量化数据：5 条指令 5/5、3 个生成脚本编译 0/0、4 轮真实接口试跑、测试 280 → 489）；`docs/demo/README.md`（demo v1 的 3 句旁白脚本 / 分镜时间轴 / 录制步骤 / 检查清单；视频 `docs/demo/demo-v1.mp4` 12-31 九思决定暂时跳过，需要时按清单录制）；`README.md` 新增「功能清单（v1 草稿）」并同步第 5 周完成状态；`AGENTS.md` 升 **v1.0**；`docs/ARCHITECTURE.md` 同步第 5 周完成；本次 W5-06 文档提交 |

- **开工天数：2 / 7**（12-30 提前开工、12-31 收尾；本周计划窗口 2027-01-13 ~ 01-19，属提前开工并提前收尾）。目标 ≥ 5 天未达，原因同前几周：任务拆分细、前 4 周已有测试与文档基础，AI 协作直接产出完整文件，两天内分段把 6 项做完，没有主动分散到每天。
- **本周提交**：12-30 ~ 12-31 共 **10 次**（截至 `54bc03b`，均已推送 `origin/main`）——W5-01 ~ W5-05 各 2 次（代码 + 文档）：`2a4dd26` → `923c481` → `e03757f` → `23bd308` → `60873b5` → `76d781d` → `e70a9cf` → `b105251` → `5bec679` → `54bc03b`；W5-06 为本次文档提交（1 次，不计入上方口径）。全仓库到 `54bc03b` 共 58 次提交（`git rev-list --count`）。
- **本周交付物**：`Assets/Editor/Core/` 新增 `ScriptGenerationPrompt.cs`、`GeneratedScriptResult.cs`、`GeneratedScriptParser.cs`、`GeneratedScriptWriter.cs`、`EditorToolDefinition.cs`、`EditorToolDefinitions.cs`、`ToolCall.cs`、`ToolArguments.cs`、`ToolInvocation.cs`、`ToolExecutionResult.cs`、`ToolConversation.cs`、`ToolAgentPrompt.cs`、`ToolExecutor.cs`；`Assets/Editor/UI/AIAssistantWindow.cs`（1560 → 2587 行：生成脚本入口与脚本生成 / 保存结果区、工具调用区只选择 / 确认后执行 + 结果回传、失败计数、界面布局修正）；`Assets/Tests/Editor/` 新增 `ScriptGenerationPromptTests.cs`、`GeneratedScriptParserTests.cs`、`GeneratedScriptWriterTests.cs`、`EditorToolDefinitionsTests.cs`、`ToolCallTests.cs`、`ToolInvocationTests.cs`、`ToolExecutionResultTests.cs`、`ToolConversationTests.cs`、`ToolExecutorTests.cs` 及 `LLMClientTests.cs` / `AIAssistantWindowTests.cs` / `GeneratedScriptParserTests.cs` 更新（共 489 个测试）；仓库根 `tools.json`；`docs/practice/W5-01 ~ W5-05` 五份记录、`docs/weekly/week5.md`、`docs/demo/README.md`、`AGENTS.md` v1.0、`docs/ARCHITECTURE.md`（§2 / §3 / §4.8 / §5 / §6.15 ~ §6.18 / §7.21 ~ §7.33）、`README.md`（功能清单草稿）。

### 本周关键数字

| 指标 | 结果 |
|---|---|
| 测试总数 | 280 → **489**（W5-01 +59、W5-02 +22、W5-03 +50、W5-04 +58、W5-05 +20） |
| 脚本生成试跑 | 3 / 3 需求通过五项检查，离线编译 **0 error / 0 warning**：`BatchRenameTool` 89 行 / 2,898 字符、`CreateCommonFoldersTool` 88 行 / 3,121 字符、`MissingScriptScanner` 113 行 / 3,936 字符 |
| 截断实测 | 超长综合需求 `max_tokens=1024` 截断并按失败处理（不展示 / 不复制）；`max_tokens=4096` 完整 371 行（`finish_reason=stop`） |
| 工具选择试跑 | W5-03 真实接口两轮 **5/5** 返回预期 tool call（`deepseek-flash`、`content=""`、`finish_reason=tool_calls`） |
| 多轮回调试跑 | W5-04 真实接口 **3 轮**跑通：`rename_objects{Cube, Prop_}` → `set_property{Prop_Cube, static, true}` → 中文总结（`prompt_tokens` 1,422 → 1,534 → 1,662） |
| 端到端指令试跑 | W5-05 真实接口 **5/5** 通过（验收线 ≥ 4/5）：正常多步 / 创建 / 加组件 / 模糊追问 / 错误对象如实报错 |
| 代码审查评测基线 | 沿用 W4-04 基线，未改 `ReviewPrompt` / 解析器：仍为 4 雷 5 轮全部检出（100%）、行号 20/20 精确、误报 0、降级 0 |
| 工具数量 / 属性枚举 | 4 个工具；`set_property` 13 项属性；`tools.json` 5,416 字节 / 4,026 字符 |
| `ToolExecutorTests` | 18 个（真实调用 `ToolExecutor`，不 mock Unity API） |
| `AIAssistantWindow.cs` | 1560 → **2587 行**（`minSize` 440×640） |
| 新增 Core 脚本 | 13 个（生成 4 + 工具 9，含 `ToolExecutor`） |

## 3. 最大收获（能讲给别人听）

1. **生成代码要「可验收」：显示 → 检查 → 确认保存，而不是让模型直接写工程**。W5-01 刻意只做「生成 → 校验 → 显示 → 复制」，不落盘：`ScriptGenerationPrompt.System` 用硬约束把输出压成「单个 ```csharp 代码块 + 单个 `public class` + 类名与文件名一致 + 写全 using + `[MenuItem]` + 无占位符 + 改场景 / 重命名 / 写文件前确认框与 Undo」，`GeneratedScriptParser` 做代码提取（优先 csharp 且含 `class` 的围栏块，兼容裸代码）、类名识别、`BuildSavePath` 只接受合法 C# 标识符防路径越界、五项静态检查、占位符检测与括号配平；踩到最关键的坑是默认 `max_tokens=1024` 会把较长脚本截在代码中间（`finish_reason="length"`）却仍按成功解析，用户看到「显示不全、复制出来明显错误」——修正为 `LLMResult.FinishReason` + 生成请求单独 `max_tokens=4096` + 截断 / 大括号不配平直接判失败不展示不复制，并把预览从「整段文字 + 固定估算高度」改为逐行绘制，彻底避免窄窗口 / 中文折行末尾被裁。W5-02 再把结果变成可用的工具文件，同时守红线：`GeneratedScriptWriter` 是唯一写盘点，`InspectTarget` 两道目录护栏（字符串层拒绝绝对路径 / 盘符 / `..` / 子目录 / 非法文件名 + `Path.GetFullPath` 前缀校验），越界路径连确认框都不弹；`TrySave` 未确认不覆盖、UTF-8 无 BOM、末尾补换行、自动建目录；窗口按「护栏 → `EditorUtility.DisplayDialog` 确认（同名提示覆盖不可撤销、按钮「覆盖保存」）→ 写盘 → `AssetDatabase.Refresh()`」执行，**不自动执行生成的脚本**。3 个真实需求全部五项检查通过且离线编译 0/0，超长综合需求 4096 完整 371 行。
2. **Tool Calling 的本质是「模型决策，本地执行，程序兜底」——四道闸门缺一不可**。① Schema 只定义不执行（W5-03）：4 个编辑器工具写中文 description + JSON Schema（`property` 用 13 项枚举、`position` 用固定 3 个 number 约束），导出仓库根 `tools.json` 并用单测逐字符比对防漂移；`LLMClient` 只在传入 `toolsJson` 时在请求体闭合括号前拼 `"tools":[...],"tool_choice":"auto"`（不传时与旧请求体逐字节一致），`ParseResponse` 把 `choices[0].message.tool_calls` 映射为 `ToolCall` 并跳过残缺项（`JsonUtility` 不支持嵌套原始 JSON，所以 tools 字段用字符串拼接、请求 DTO 与响应 DTO 拆开；`arguments` 是 JSON 字符串要再解析一次；`content` 为空、`finish_reason="tool_calls"` 也是成功）。② 执行前确认 + 每次调用一个 Undo 组（W5-04）：`ToolExecutor` 是唯一改场景入口，`IncrementCurrentGroup` + `CollapseUndoOperations` 把一次工具调用的多次 `RecordObject` / `RegisterCreatedObjectUndo` / `Undo.AddComponent` 合成一个组；校验全部在修改前完成。③ 结果回传闭环（W5-04）：`ToolAgentPrompt.SystemPrompt` 要求「未完成继续调用工具、完成再总结」，回传 `{"ok","tool","message","affected"}`，`affected` 给改名后的新名字，模型才能接着操作 `Prop_Cube`；最多 `MaxToolRounds = 3` 轮，到上限不带 tools 强制总结。初版 Prompt 只要求「一次返回多个调用」，模型第 1 轮只发 1 个 `rename_objects`、第 2 轮因不知道新名字就直接总结停住——真实试跑才暴露。④ 失败可读、可回滚（W5-05）：`Undo.RevertAllDownToGroup(undoGroup)` 回滚失败 / 异常前的部分修改，失败调用不留空撤销记录；`set_property(tag)` 先用 `InternalEditorUtility.tags` 校验（Unity 2022 赋未定义 tag 不抛异常，只打日志并静默不生效，单靠 catch 会误报成功）；模糊指令由 Prompt 护栏明确「不猜、不调工具、直接追问」；完成状态行在有失败时写「成功 X 个，失败 Y 个，失败调用未修改场景」。
3. **真实用户不会按 schema 说话，验收要用真实指令 + 真实场景 + 测试分工**。W5-05 用 5 条自然语言指令（含模糊「把场景整理一下」与错误「把 Wall 的 static 设为 true」）真实接口端到端试跑 5/5，离线脚本用同文案的模拟场景验证多轮决策（不能调 Unity API），真实场景读写与 Undo 由 `ToolExecutorTests` 18 个 + 窗口手测覆盖，三者互补：测试里踩到 EditMode 运行器先打开 untitled 临时场景、再 `NewScene(..., Additive)` 会抛 `InvalidOperationException` 的坑，改为复用运行器场景、TearDown 只销毁测试新增根物体 + `Undo.ClearAll()`（会清空用户当前撤销栈）、撤销断言前先 `Undo.FlushUndoRecordObjects()`；Unity 手测验证了每次调用一次 Ctrl+Z 整体撤销、失败 / 取消不产生撤销记录。同时也看清边界：工具集只有 4 个、多工具顺序执行不并行、模糊指令不做多轮澄清引导，这些都写进记录与 `AGENTS.md`。

## 4. 卡点与解决

| 卡点 | 怎么解决的 / 还没解决 | 以后怎么避免 |
|---|---|---|
| 默认 `max_tokens=1024` 把较长生成脚本截断（`finish_reason="length"`）却仍判成功 → 显示不全、复制错误 | `LLMResult` 新增 `FinishReason`；生成请求单独传 `max_tokens=4096`；`Parse(reply, truncated)` 截断优先失败、大括号不配平也失败，不展示 / 不复制半截脚本 | 生成长输出必须单独设 `max_tokens` 并把 `finish_reason` 纳入成功判定；截断优先于其他检查 |
| 生成脚本预览在 440 宽窗口 / 中文折行下末尾被裁且滚不到 | 代码预览与输出区代码块改为逐行等宽 `LabelField` 绘制，高度由 IMGUI 实际计算 | 不要用「整段 Label + 固定估算高度」显示长代码；逐行绘制最稳 |
| 窗口顶部约 1,200 字符说明把「保存脚本」按钮挤出可见范围；底部输出区被上方内容压扁 | 顶部说明默认折叠 + 一行流程提示；`OnGUI` 整体套外层滚动；输出区固定 `Clamp(窗高×0.45, 240, 520)` + 末尾「已到最底部」提示 | 窄窗口（440 宽）下所有新按钮先确认首屏可见；长说明一律折叠；滚动窗口里不要靠 `ExpandHeight` 分配剩余高度 |
| `JsonUtility` 不能嵌入原始 JSON 对象 / 不解析多态响应 | `tools` 字段在请求体闭合括号前字符串拼接；请求 DTO 与响应 DTO 拆开（`ResponseMessage` 才有 `tool_calls`）；空白 `toolsJson` 走旧路径逐字节一致（单测锁定） | 改请求体必须保留「不传时可回归」测试；响应新增字段先改 DTO 再改解析 |
| `tools.json` 与 C# 定义容易漂移 | 单测 `ToolsJsonFile_MatchesDefinitions` 与 `BuildToolsJsonFileContent()` 逐字符比对；改工具名 / 说明 / 参数后必须重新导出 | 把「改 Schema 后同步 `tools.json`」写进 `AGENTS.md` 已知坑与状态卡 |
| 多步指令模型第 1 轮只发 1 个工具、第 2 轮因不知道新名字就停下 | Prompt 改为「未完成继续调用工具、完成再总结」+ 结果回传 `affected`（改名后的新名字）+ 3 轮上限后强制总结 | 不能假设模型一次发完所有调用；工具结果要回传「下一步能用的新状态」 |
| 模糊指令 / 错误对象下模型可能乱猜或误报成功 | Prompt 末尾加「不要猜测、不要调用工具、直接请用户补充」护栏；执行器找不到对象只报错不改场景；完成状态行加 `failedCount` 写「成功 X 个，失败 Y 个」 | 失败要在界面与日志上由程序显式标出；错误指令必须实测，不能只测正常路径 |
| Unity 2022 赋未定义 `tag` 不抛 `UnityException`，只打 `Tag: xxx is not defined.` 并静默不生效 → 旧逻辑靠 catch 会误报成功 | `ExecuteSetProperty` 的 `tag` 分支先用 `IsTagDefined` 遍历 `InternalEditorUtility.tags` 预校验，保留 catch 兜底 | 涉及 Unity 枚举 / 标签 / 层等约束先查定义表，不靠异常判存在；异常路径要有测试 |
| EditMode 测试运行器先打开 untitled 临时场景，`SetUp` 再 `NewScene(..., Additive)` 抛 `InvalidOperationException: Cannot create a new scene additively with an untitled scene unsaved.`（W5-05 初版 18 个用例全部 SetUp 失败） | 激活场景 `path` 为空时直接复用它当测试场景；只有已保存场景才自建 Additive 并在 TearDown 关闭；TearDown 只销毁测试新增根物体 + `Undo.ClearAll()`；撤销断言先 `Undo.FlushUndoRecordObjects()` | EditMode 测试不要假设 `NewScene(Additive)` 可用；测试必须清理自己的物体与撤销栈（注意会清空用户撤销栈） |
| `ToolExecutor` 失败 / 批量修改中途异常可能残留部分改动或空 Undo 组 | 仅成功时 `CollapseUndoOperations`；失败 / 异常 `RollbackUndoGroup` → `Undo.RevertAllDownToGroup(undoGroup)`（回滚失败只打 Warning）；所有校验在修改前完成 | 所有改场景代码必须注册 Undo 并保证「一次调用 = 一个 Undo 组」；失败路径宁可回滚也不留半成品 |
| 无头 Unity 验证时 `com.boxqkrtm.ide.cursor` 依赖需联网导致启动失败 / 缺 `tools.json` 导致 `ToolsJsonFile_MatchesDefinitions` 失败 | 复制工程时带原 `Library`，在临时工程 `manifest.json` / `packages-lock.json` 移除该依赖并补 `tools.json`；跑完无头进程挂起需手动结束（不要误杀用户 Unity） | 无头验证用临时副本，不动真实工程与用户 Unity 实例 |
| 使用 AI 助手前 Clash Verge 系统代理导致证书错误；GitHub 推送偶发 `Empty reply` | 关系统代理；推送清代理环境变量 + 禁用 github 代理 + HTTP/1.1 直连重试 | 每次实测前确认系统代理已关；push 失败先重试直连 HTTP/1.1 |

## 5. 下周调整（最多 3 条，可执行）

- [ ] **第 6 周第一动作：先写 README 的「30 秒看懂」**（W6-03 第一步）——它是什么、给谁用、怎么跑；把第 5 周整理的「功能清单（v1 草稿）」扩成完整 README：截图 / 动图、功能列表、架构图、安装与配置 3 步、使用示例、已知限制、Roadmap；把本周录的 demo v1 接进 README。
- [ ] **先录 demo v1 再开始 W6 功能**：按 `docs/demo/README.md` 的 3 句脚本与分镜录 60–90 秒（编辑器对话 → 确认框 → 改场景 → Ctrl+Z 还原），剪掉等待片段；录完把 `docs/demo/demo-v1.mp4` 放进仓库并在 README / 本周记录补链接；录制中暴露的交互卡点直接记进状态卡遗留问题。（**12-31 实际：九思决定 demo 视频暂时跳过，直接开工 W6-01**）
- [ ] **沿用本周四条硬习惯**：改任何文案 / 常量 / Prompt / 接口 / 工具 Schema 全量 `Run All`（当前 489 个）；改 `EditorToolDefinitions` 后重新导出 `tools.json`；改 `ReviewPrompt` / 解析器 / 换模型后按 `AGENTS.md` §9 复跑 5 次评测；用 AI 助手前关 Clash 系统代理；push 先直连 HTTP/1.1 重试。

## 6. 需要 AI / 计划调整的事项

- **计划不用改**：第 5 周 6 项全部完成，第 6 周（打磨、文档、开源发布，20h / 6 项）按原计划进行；第 6 周 README 已存在，直接按「W6-01 设置页与状态提示」或先按本周建议录 demo v1 再开工。
- **第 6 周第一件事（可执行动作）**：读 `周计划/第06周-打磨与开源发布/README.md` 的 W6-03 节，先写 README「30 秒看懂」；功能清单草稿已在仓库 `README.md`「功能清单（v1 草稿）」一节，直接在其上扩写。
- **需要同步到状态卡的注意**：`AGENTS.md` 已升 **v1.0**——测试总数 489；第 5 周全部完成（W5-01 ~ W5-06）；已知坑新增 4 条（未定义 tag 预校验、EditMode 测试运行器临时场景与 Undo 清理、失败 / 异常回滚 Undo 组 + 失败不留空组、模糊指令护栏与失败计数文案）；`tools.json` 与 `EditorToolDefinitions` 必须同步；`Assets/Editor/Generated/` 与 `review-report*.md` 不入库；`docs/demo/README.md` 为 demo v1 脚本；`docs/demo/demo-v1.mp4` 为九思本机录制产物（录好后放入）。
- **遗留问题**：无代码遗留；待九思完成：① Excel「任务清单」W3-01 ~ W3-06、W4-01 ~ W4-06、W5-01 ~ W5-06 改「已完成」（不填工时），填「进度复盘」第 8 行；② 按 `docs/demo/README.md` 录 demo v1（60–90 秒）并放入 `docs/demo/demo-v1.mp4`（**12-31 决定暂时跳过，不阻塞第 6 周**）；③ 环境提醒（Clash 系统代理、push 直连重试）。

## 7. 验收对照

第 5 周交付 / 验收标准（第 5 周 README 顶部）：
- [x] 能生成可编译的 Editor 脚本——W5-01 / W5-02：3 个真实需求（`BatchRenameTool` 89 行 / `CreateCommonFoldersTool` 88 行 / `MissingScriptScanner` 113 行）五项检查全过、离线编译 0 error / 0 warning；保存后 `AssetDatabase.Refresh()` 编译且不自动执行
- [x] 能说「给所有 Cube 加 Prop_ 前缀」并自动完成——W5-04 真实接口 3 轮跑通（`rename_objects` → `set_property` → 总结）；W5-05 多步指令 3 轮 3 调用 + 窗口手测确认；W5-03 两轮 5/5 返回预期 tool call
- [x] 有安全护栏和 Undo——W5-02 目录护栏 + 确认框 + 不自动执行 + 覆盖保护；W5-04 `ToolExecutor` 唯一改场景入口 + 每次调用一个 Undo 组 + 找不到对象不改场景；W5-05 失败 / 异常回滚 Undo 组 + 失败不留空组 + `tag` 预校验 + 模糊指令不猜不调工具 + 失败计数文案；`ToolExecutorTests` 18 个验证一次 `Undo.PerformUndo` 整体撤销
- [x] W5-05 端到端验收线 5 条通过 ≥ 4 条——真实接口 **5/5**（多步改名 + 标记 static、创建 Player、加 Rigidbody、模糊指令追问、错误对象 Wall 如实报错且场景不变）
- [x] 错误指令不破坏场景、支持 Ctrl+Z——`ToolExecutorTests` + 窗口手测；失败 / 取消不产生撤销记录

W5-06 验收：
- [x] `docs/weekly/week5.md` 完成并有量化数据——本篇（5/5 指令、3/3 生成需求编译 0/0、4 轮真实接口试跑、测试 280 → 489）
- [x] 第一个 60–90 秒 demo 脚本与录制清单——`docs/demo/README.md`（3 句旁白 + 分镜时间轴 + 录制步骤 + 检查清单）
- [ ] ~~demo v1 视频文件已放入 `docs/demo/demo-v1.mp4` 并在 README 链接~~ —— **12-31 九思决定暂时跳过**（不阻塞第 6 周；脚本 / 分镜 / 录制清单见 `docs/demo/README.md`，需要时按清单补录）
- [x] README 功能清单草稿——仓库 `README.md`「功能清单（v1 草稿）」一节（六组功能 + 已知限制 + Roadmap 草稿）
- [x] 文档同步——`docs/ARCHITECTURE.md`（头部 / §2 / §3 / §4 / §5 / §7.7 / §7.8 / §8.3 / §10.1）、`README.md` 学习进度第 5 周完成、`AGENTS.md` v1.0 已更新
- [x] Excel「任务清单」已同步（12-31 核对：W3-01 ~ W5-06 均已「已完成」，不填工时）；「进度复盘」第 6 / 7 / 8 行的最大收获 / 主要卡点 / 下周调整待九思填写
