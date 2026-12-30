# W5-04 本地工具执行器与两轮回调记录

> 日期：2026-12-30 ｜ 对应代码：`e70a9cf` ｜ 任务：第 5 周 · W5-04「本地工具执行器与两轮回调」

## 一、这一步要解决什么

W5-03 只让模型「选工具 + 填参数」，不执行；W5-04 把 tool call 真正落到 Unity Editor API，并把执行结果回传给模型总结——完成 Tool Calling 的**执行闭环**：

1. 解析 `arguments` JSON（它是 JSON **字符串**，要二次解析）并校验参数，未知工具 / 缺参 / 类型不对 / 枚举非法统一转中文原因；
2. 新增 `ToolExecutor`：`create_object` / `rename_objects` / `set_property` / `add_component` 四个工具唯一改场景的入口，**每个调用合并成一个 Undo 组**（Ctrl+Z 一次撤销整个调用），找不到对象 / 组件 / 预制体 / 标签只报错不改场景；
3. `ToolConversation` 维护多轮 `messages`（`system` → `user` → `assistant(tool_calls)` → `tool` → …），`LLMClient` 新增 `SendChatWithMessagesAsync` 用完整 messages 数组发非流式请求；
4. 窗口「执行 AI 操作」：每轮 tool_calls 先弹确认框（列出工具名与参数 JSON），确认后执行、结果作为 `role:"tool"` 回传，模型继续或总结；**最多 3 轮工具调用**，到上限后不带 tools 再请求一次强制总结。

## 二、实现要点

### 1. 新增 `Assets/Editor/Core/ToolArguments.cs`（544 行）

手写最小 JSON 解析器（纯 `System.*`，不依赖 `JsonUtility`——`JsonUtility` 不能解析顶层任意值 / 动态键）：

| 成员 | 作用 |
|---|---|
| `TryParse(json, out arguments, out error)` | 解析顶层 JSON 对象；空 / 非对象 / 非法 JSON / 尾随内容返回中文原因 |
| `Contains(key)` | 是否存在某参数 |
| `TryGetScalarString(key, out value, out error)` | 取标量并转成文本：字符串原样；数字用 `FormatNumber`（整数值不带 `.0`）；布尔 `true` / `false`；`null` 失败；对象 / 数组失败并说明实际类型 |
| `TryGetNumberArray(key, expectedCount, out values, out error)` | 取固定长度数字数组（如 `position` 必须 3 个）；元素可为数字或**数字字符串**（模型偶尔给 `"0"`）；不是数组 / 长度不对 / 某元素非数字都返回带下标的中文原因 |
| `FormatNumber(double)`（internal） | 整数用 `0`，否则 `0.###`（`InvariantCulture`） |

转义支持 `\"` `\\` `\/` `\b` `\f` `\n` `\r` `\t` `\uXXXX`；对象内未知字段忽略（不报错），值允许嵌套对象 / 数组跳过。

### 2. 新增 `Assets/Editor/Core/ToolInvocation.cs`（204 行）

把 `ToolCall` 解析成「类型明确、参数已就绪」的执行请求（**只校验，不改场景**）：

- `ToolKind` 枚举：`Unknown` / `CreateObject` / `RenameObjects` / `SetProperty` / `AddComponent`；
- 属性：`Kind` / `ToolName` / `CallId` / `PrefabName` / `ObjectName` / `Position`（`float[3]`）/ `Keyword` / `Prefix` / `Property` / `Value` / `Component`；
- `TryParse(call, out invocation, out error)`：null 调用 → `工具调用为空。`；未知工具 → `未知工具：xxx（只支持 …）。`；参数按 `EditorToolDefinitions` 同一套名字与 13 项枚举校验；文本参数 trim 后为空 → `参数 xxx 不能为空。`；`position` 必须 3 个数字。

### 3. 新增 `Assets/Editor/Core/ToolExecutionResult.cs`（128 行）

一次工具调用的结果与三种输出（纯 `System.*`）：

- 属性：`CallId` / `ToolName` / `Success` / `Message` / `Affected`（受影响对象名列表，永不为 null）；
- `Ok(callId, toolName, message, affected = null)` / `Fail(callId, toolName, message)`；
- `ToToolMessageContent()`：回传模型的 `role:"tool"` 消息 content——`{"ok":true,"tool":"rename_objects","message":"…","affected":["Prop_Cube"]}`；失败 `ok:false` 且不带 `affected`；
- `FormatLine()`：`✓ 已将 2 个物体改名：…` / `✗ 当前场景中没有…`；
- `FormatLog(index)`：`[AI 操作] 执行 #1 rename_objects ✓：…`；
- `FormatSummary(results)`：`成功 X 个，失败 Y 个`；空 / null → `未执行`；跳过 null 项。

### 4. 新增 `Assets/Editor/Core/ToolConversation.cs`（153 行）

多轮工具对话的 messages 历史（OpenAI / DeepSeek 兼容），**字符串拼接 + 统一转义**（`JsonUtility` 不能嵌入原始 JSON 数组，且纯 `System.*` 可离线单测）：

- 结构：`{"role":"assistant","content":"","tool_calls":[{"id":"call_xxx","type":"function","function":{"name":"…","arguments":"{\"keyword\":\"Cube\"}"}}]}` + `{"role":"tool","tool_call_id":"call_xxx","content":"{\"ok\":true,…}"}`；
- 约束：`assistant.tool_calls[i].id` 与 `tool.tool_call_id` 必须一致——模型 id 缺失 / 空白时用 `EffectiveCallId(call, index)` 生成 `call_1` 起兜底 id，两边用同一个；
- `arguments` 为空补 `"{}"`；`content` 为空仍保留空字符串字段；
- `MessageCount`（含 system）、`AddAssistantToolCalls(content, calls)`、`AddToolResult(callId, content)`、`ToMessagesJson(systemPromptOverride = null)`（传入时用新 system 替换原 system，用于强制总结轮）、`BuildSystemMessage` / `BuildUserMessage` / `BuildAssistantToolCallsMessage` / `BuildToolMessage` / `Quote`（静态，测试可直接断言）。

### 5. 新增 `Assets/Editor/Core/ToolAgentPrompt.cs`（185 行）

执行阶段 Prompt 与全部文案（纯函数）：

- `MaxToolRounds = 3`：最多 3 轮「模型请求工具 → 本地执行 → 回传结果」，不含到上限后的强制总结轮；
- `SystemPrompt`：任务含多个操作时先调工具完成一步、看到结果再决定下一步；**未全部完成就继续调用工具**（一次可返回一个或多个）；全部完成再用中文总结；只调提供的工具、失败如实说明；
- `SummaryInstruction`：达到上限后追加到 System Prompt 末尾，要求不再调用工具、直接总结；
- `ConfirmTitle = "确认执行 AI 操作"` / `ConfirmOkButton = "执行"` / `ConfirmCancelButton = "取消"`；
- `FormatConfirmMessage(calls, round)`：`AI 准备执行 N 个工具调用（第 R 轮）：\n\n1. 工具名\n   参数：{…}\n\n执行后会修改当前场景，可用 Ctrl+Z 撤销。`；
- 请求 / 每轮 / 待确认 / 已取消 / 已执行 / 轮次上限 / 完成 / 无 tool call / 停止 / 空指令的状态行与 Console 日志（如 `FormatCompletedStatus(modelRounds, executedCount)` → `AI 操作完成：共 R 轮模型请求，执行 N 个工具调用（可 Ctrl+Z 撤销）。`）。

### 6. 新增 `Assets/Editor/Core/ToolExecutor.cs`（615 行）

**唯一修改场景的地方**（`UnityEditor` / `UnityEditor.SceneManagement` / `UnityEngine`）：

`Execute(ToolCall call)`：`ToolInvocation.TryParse` 失败 → `Fail(parseError + "（未做任何修改）")`；否则 `Undo.IncrementCurrentGroup()` → 组名 `AI 操作：{工具名}` → 分派 → `finally Undo.CollapseUndoOperations(group)`（一个调用 = 一个 Undo 组）；任何异常兜底为 `Fail("执行时发生异常：…（场景可能未完整修改，请检查或用 Ctrl+Z 撤销）")`。

| 工具 | 实现与护栏 |
|---|---|
| `create_object` | 内置几何体（`Cube` / `Sphere` / `Capsule` / `Cylinder` / `Plane` / `Quad`，大小写不敏感）或 `Assets/` 下 `.prefab`（`AssetDatabase.LoadAssetAtPath` + `PrefabUtility.InstantiatePrefab`）；创建后设名字与世界坐标；`Undo.RegisterCreatedObjectUndo`；找不到预制体 / 不支持的 prefabName 只报错 |
| `rename_objects` | 遍历**当前激活场景**全部 GameObject（含未激活、根 → 子）；名称**包含** `keyword`（区分大小写）才匹配；**跳过已带该前缀的物体**（防 `Prop_Prop_Cube`）；全部已带前缀时返回成功说明「没有需要改名的物体…（未做修改）」；逐个 `Undo.RecordObject` 后改名；`affected` 为新名字列表；找不到任何匹配 → 失败「当前场景中没有名称包含「…」的物体（未做任何修改）」 |
| `set_property` | 按完整名称精确查找（区分大小写）；13 项：`active`（`SetActive`）、`static`（`isStatic`）、`tag`（未定义标签 `UnityException` → 报错）、`layer`（0~31 整数）、`position.x~z`、`rotation.x~z`（欧拉角）、`localScale.x~z`；布尔接受 `true/false/1/0`（不区分大小写）；数字 `float.TryParse` 且拒绝 `NaN` / 无穷；非法值只报错不改 |
| `add_component` | 反射按**类名**（不含命名空间）查找 `Component` 子类：排除抽象 / 泛型定义 / 动态程序集，同名类型优先 `UnityEngine*`（0）→ `Assembly-CSharp*`（1）→ 其他（2）；已存在则不重复添加（返回成功说明「已有组件 X，未重复添加」）；`Undo.AddComponent` 失败报错 |

辅助：`CollectSceneObjects` / `CollectRecursive`、`FindSceneObject`、`MarkSceneDirty`（`EditorSceneManager.MarkSceneDirty`）、`TryParsePrimitive`、`TryParseBool`、`TryParseFloat`、`FindComponentType`、`GetAssemblyPriority`、`FormatFloat`（`0.###`）、`FormatVector`；常量 `UndoPrefix = "AI 操作："`。

> 设计取舍：`set_property` / `add_component` 按名字精确查找（不做模糊匹配、不猜名字），找不到就报错让模型如实说明；`rename_objects` 是唯一按关键字批量匹配的工具，所以用「跳过已带前缀」防重复执行叠加。

### 7. 修改 `Assets/Editor/Core/LLMClient.cs`（910 → 988 行）

- 抽出 `SendRequestWithRetryAsync(url, requestJson, token)`：`SendChatAsync` 与新增的 `SendChatWithMessagesAsync` 共用同一套重试 / 取消 / 超时 / 解析；
- 新增 `SendChatWithMessagesAsync(messagesJson, cancellationToken, toolsJson = null, maxTokens = DefaultMaxTokens)`：`messagesJson` 空抛 `ArgumentException`、`maxTokens <= 0` 抛 `ArgumentOutOfRangeException`；请求日志 `POST {url}（多轮消息，已附带工具定义（N 字符）| ，不带 tools（总结轮））`；
- 新增 `BuildMessagesRequestBody(model, messagesJson, maxTokens, toolsJson)`：`{"model":"…","messages":<messagesJson>,"stream":false,"max_tokens":N[,"tools":<toolsJson>,"tool_choice":"auto"]}`（字段顺序与旧请求体一致，`messages` / `tools` 字符串拼接）。

### 8. 修改 `Assets/Editor/UI/AIAssistantWindow.cs`（2299 → 2581 行）

- 「工具调用」区标题改为「工具调用（W5-04：确认后执行 + 结果回传）」；按钮行：「执行 AI 操作」（112×22，tooltip）→ `RunToolAgent` + 「仅测试选择」（88×22）→ `SelectTool`；提示「写「给所有 Cube 加 Prop_ 前缀并标记 static」→ 点「执行 AI 操作」」；
- 状态：正在执行（「（正在执行 AI 操作：请求 → 确认 → 执行 → 回传结果…）」）/ 正在选择 / 有结果（每条调用下方追加 `_lastToolResults[i].FormatLine()` 的 ✓ / ✗ 行）/ 尚无结果 / 状态提示行；
- 新增字段：`_lastToolResults`、`_isRunningToolAgent`；`ResetToolCallState()` 同时清 `_lastToolResults`；
- `RunToolAgentAsync()` 主链路：
  1. 输入为空只写状态 + Warning；`ResetToolCallState()`；读配置（无效写 `[配置错误]`）；`toolsJson = EditorToolDefinitions.BuildToolsJson()`；`ToolConversation(ToolAgentPrompt.SystemPrompt, instruction)`；
  2. 置 `_isSending` / `_isRunningToolAgent` / 新 CTS，打 `FormatRequestLog`，输出区写 `> [AI 操作] 指令` 与 `[工具] 附带 4 个工具定义…`；
  3. 循环（`round < MaxToolRounds`）：`SendChatWithMessagesAsync(conversation.ToMessagesJson(), token, toolsJson)`；
     - 失败：取消 → `FormatStoppedStatus` + 输出区停止提示（已执行的改动保留）；其他 → 状态行 `AI 操作失败（第 R 轮）：…` + 输出区 `[请求失败]`；
     - 无 tool call：第 1 轮 → `FormatNoToolCall*` + 原始回复；第 2 轮起 → `[AI 总结] …` + `FormatCompletedStatus`；都附 tokens 行；
     - 有 tool call：存 `_lastToolCalls`、状态 `FormatPendingConfirmStatus`、打 `FormatToolCallsLog`、输出区 `[模型第 R 轮] 请求调用 N 个工具：…` → `EditorUtility.DisplayDialog(ConfirmTitle, FormatConfirmMessage(calls, round), ConfirmOkButton, ConfirmCancelButton)`；取消 → `FormatConfirmCancelledStatus` + `[已取消]` 输出并结束（场景不变）；确认 → `conversation.AddAssistantToolCalls(result.Content, calls)` → 逐个 `ToolExecutor.Execute` → 记 `_lastToolResults` / `conversation.AddToolResult(EffectiveCallId(call, i), exec.ToToolMessageContent())` / `executedCount++` / `Debug.Log(exec.FormatLog(i+1))` / 输出区 `[执行 #n] ✓/✗ …` → 状态行 `第 R 轮已执行 N 个工具调用（成功 X 个，失败 Y 个），正在回传结果…`；
  4. 循环跑满仍未结束 → `FormatRoundLimitStatus` + `[轮次上限]` 输出 → 不带 tools、用 `SystemPrompt + "\n" + SummaryInstruction` 再请求一次 → 成功追加 `[AI 总结]` 与 `FormatCompletedStatus`；取消 / 失败按同口径提示；
  5. `finally` 复位 `_isSending` / `_isRunningToolAgent` / `_stopRequested`，释放 CTS，用户点过停止时打日志，`Repaint()`；
- 顶部流程提示与折叠说明补 W5-04 一段；`Clear()` 经 `ResetToolCallState()` 清 `_lastToolResults`。

### 9. 测试（411 → 469）

- 新增 `Assets/Tests/Editor/ToolInvocationTests.cs`（299 行，**25 个**）：4 个工具参数解析（含 `position` 数字字符串、`set_property` 布尔 / 数字转文本、trim、忽略多余参数、字符串转义）、null / 未知 / 空工具名、空参数 / 非法 JSON / 非对象 / 尾随内容、缺参 / 空文本 / null 值 / 类型不符、`position` 长度 / 非数组 / 元素非数字带下标、`property` 非法枚举列出允许值、空组件名；
- 新增 `Assets/Tests/Editor/ToolExecutionResultTests.cs`（138 行，**10 个**）：`ToToolMessageContent`（带 / 不带 `affected`、失败 `ok:false` 无 `affected`、转义）、构造 null 归一、`FormatLine` 前缀、`FormatLog`、`FormatSummary`（成功 / 失败计数、空 / null → 未执行、跳过 null 项）；
- 新增 `Assets/Tests/Editor/ToolConversationTests.cs`（233 行，**18 个**）：system + user 顺序、空白 system 省略、assistant 消息与 `tool_calls` 数组（多调用保序、空 arguments → `{}`、null 调用占位）、tool 消息 id 与转义、`EffectiveCallId`（有 id / 兜底 `call_N`）、`ToMessagesJson` 替换 system（有 / 无原 system）、完整两轮角色顺序、`Quote` 转义、`SystemPrompt` 含继续与总结、`FormatConfirmMessage`（列表 / 空参数 / 空列表）、状态与日志文案一致性；
- `LLMClientTests.cs` 新增 **5 个**（21 → 26）：`BuildMessagesRequestBody` 无 tools 字段顺序、带 tools 追加 `tools` + `tool_choice`、空白 tools 忽略、model 名转义、`messagesJson` 原样保留（含 tool 消息）。

## 三、真实接口试跑（`.scratch/w5-04-trial`）

用与 `LLMClient` 相同的请求体（`stream=false`、`max_tokens=1024`、4 个 tools + `tool_choice:"auto"`、完整多轮 messages）对指令「给所有 Cube 加 Prop_ 前缀并标记 static」试跑：

| 轮次 | 返回 | 工具与参数 | prompt / completion tokens |
|---|---|---|---|
| 第 1 轮 | `finish_reason=tool_calls`，1 个调用（`content` 里写着「我将同时执行这两个操作」，但只发了 1 个） | `rename_objects {"keyword": "Cube", "prefix": "Prop_"}` | 1,422 / 65 |
| 第 2 轮（回传 `{"ok":true,…,"affected":["Prop_Cube"]}`） | `finish_reason=tool_calls`，1 个调用 | `set_property {"name": "Prop_Cube", "property": "static", "value": "true"}` | 1,534 / 82 |
| 第 3 轮（回传第二条结果） | `finish_reason=stop`，中文总结 | —（`已完成以下两步操作：…影响对象：Prop_Cube`） | 1,662 / 79 |

**关键发现**：初版 System Prompt（「如果任务包含多个操作，请在同一次回复中返回多个工具调用」）下，模型第 1 轮只返回 1 个 `rename_objects`，收到结果后第 2 轮直接总结说「不知道改名后的名字，没法设 static」——**任务没做完就停了**。两处修正：① System Prompt 改为「先完成一步、看到结果再决定下一步；未全部完成就继续调用工具」；② 工具结果回传 `affected`（改名后的新名字），模型才能接着对 `Prop_Cube` 设属性。修正后 3 轮跑通。因此窗口不写死「两轮」，而是 `MaxToolRounds = 3` 的循环 + 到上限强制总结。

## 四、离线校验与验收

- 离线编译（`.scratch/w2-02-compilecheck`，排除本机 `Assets/Editor/Generated/`）：**0 warning / 0 error**。
- 断言校验（`.scratch/w5-04-verify`）：**122 passed / 0 failed**（`ToolArguments` / `ToolInvocation` / `ToolExecutionResult` / `ToolConversation` / `ToolAgentPrompt` / `BuildMessagesRequestBody` 等纯逻辑；`ToolExecutor` 的 Unity API 调用与窗口交互由 Unity 测试 / 手工验收覆盖）。
- Unity 验收（2026-12-30，九思验证通过）：
  1. Ctrl+R 后 Console 0 error / 0 warning，Test Runner EditMode **469 passed**；
  2. 场景有名为 `Cube` 的物体，输入「给所有 Cube 加 Prop_ 前缀并标记 static」→ 点「执行 AI 操作」→ 第 1 轮确认框含 `1. rename_objects` 与 `参数：{"keyword": "Cube", "prefix": "Prop_"}` → 「执行」→ `Cube` 变 `Prop_Cube`；
  3. 第 2 轮确认框含 `1. set_property` 与 `Prop_Cube / static / true` → 「执行」→ Inspector 里 Static 勾上；
  4. 第 3 轮输出区出现 `[AI 总结]`，状态行 `AI 操作完成：共 3 轮模型请求，执行 2 个工具调用（可 Ctrl+Z 撤销）。`；
  5. 按两次 Ctrl+Z 依次撤销 static 与改名；
  6. 失败 / 取消：不存在的物体 → `✗ 当前场景中找不到名为…的物体（未做任何修改）`，模型如实说明；确认框点「取消」→ 状态 `已取消执行：未对场景做任何修改。`，场景不变。

## 五、设计取舍与边界

- **执行器只认当前激活场景**：不碰 Project 资源（`create_object` 只读取 `Assets/` 下的预制体来实例化）、不保存场景、不执行任何脚本；`AssetDatabase.Refresh` 也不调用。
- **一个工具调用 = 一个 Undo 组**：`Undo.IncrementCurrentGroup` → 工具内部多次 `RecordObject` → `CollapseUndoOperations`，所以批量改名 / 改多个物体一次 Ctrl+Z 整体回退；确认框里也写明可用 Ctrl+Z 撤销。
- **找不到就报错，不硬改**：`set_property` / `add_component` 精确按名查找，`rename_objects` 无匹配即失败，`tag` 未定义 / `layer` 越界 / `position` 非数字都只返回失败结果并强调「未做任何修改」。
- **`rename_objects` 幂等保护**：跳过已带前缀的物体，重复执行不会叠成 `Prop_Prop_Cube`；全部已带前缀时按成功返回并说明「未做任何修改」。
- **轮次上限 3**：真实试跑显示多操作指令模型倾向一轮只调一个工具；3 轮覆盖「改名 + 设属性」类两步任务，到上限后不带 tools 强制总结，避免无限循环和额外消耗。
- **确认框是执行前的唯一闸门**：每轮 tool_calls 都弹一次（取消即终止整个流程，已执行的轮次保留在场景中，可用 Ctrl+Z 撤销）。
- **流式暂不参与工具轮**：工具调用轮全部非流式（需要完整 `tool_calls`）；最终总结也是非流式，输出区追加 `[AI 总结]`。
- **边界**：不支持多工具并行执行（顺序执行）；`add_component` 依赖反射，同名类型按程序集优先级挑选；不生成嵌套物体 / 不修改父子关系；不保存场景（需用户自己 Ctrl+S）。

## 六、下一步

- **W5-05 / W5-06**（按第 5 周 README）：补齐安全与体验收尾（如撤销提示、失败重试提示、工具集扩展或文档 / 作品集整理），并以第 5 周复盘收尾。
