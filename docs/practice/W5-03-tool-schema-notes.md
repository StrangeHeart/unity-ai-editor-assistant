# W5-03 工具（Function Calling）Schema 与 tool_calls 解析记录

> 日期：2026-12-30 ｜ 对应代码：`60873b5` ｜ 任务：第 5 周 · W5-03「定义工具（Function Calling）Schema」

## 一、这一步要解决什么

W5-03 是 Tool Calling 的前半段：**只定义工具 Schema，只让模型「选工具 + 填参数」，不执行任何场景操作**（执行器与两轮回调是 W5-04）。

1. 定义 4 个编辑器工具的 JSON Schema（`create_object` / `rename_objects` / `set_property` / `add_component`），`description` 写清「什么时候用 + 参数语义 + 示例」；
2. 请求体支持 `tools` + `tool_choice:"auto"`，响应解析 `choices[0].message.tool_calls`；
3. 窗口新增「工具调用（W5-03：只选择，不执行）」区：输入指令 → 点「测试工具选择」→ 展示模型返回的工具名与参数 JSON，**场景不变**；
4. 交付物 `tools.json` 导出到仓库根目录，并由单测逐字符比对防止与代码漂移。

## 二、实现要点

### 1. 新增 `Assets/Editor/Core/EditorToolDefinition.cs`（191 行）

一个工具参数的 Schema 子集 + 一个工具定义，**不包含任何执行逻辑**，纯 `System.*` 实现。

| 成员 | 作用 |
|---|---|
| `ToolParameter` | 参数定义：`Name` / `Type` / `Description` / `Required` / `EnumValues` / `ItemType` / `MinItems` / `MaxItems`；构造校验非空 |
| `ToolParameter.String(name, description, required = true)` | 必填 / 可选字符串参数 |
| `ToolParameter.EnumString(name, description, values, required = true)` | 带 `enum` 限制的字符串参数（至少一个取值） |
| `ToolParameter.NumberArray(name, description, itemCount, required = true)` | 固定长度数字数组（`items.type = number` + `minItems` / `maxItems`，如 `position` 固定 3 个） |
| `EditorToolDefinition` | 工具定义：`Name` / `Description` / `Parameters`；构造校验工具名、说明非空，参数名不能重复 |
| `FindParameter(name)` / `GetRequiredParameterNames()` | 按名查参数；按定义顺序取必填参数名（生成 `required` 数组） |

### 2. 新增 `Assets/Editor/Core/EditorToolDefinitions.cs`（401 行）

4 个工具定义的**唯一数据源**，并负责导出 OpenAI / DeepSeek 兼容的 `tools` JSON：

| 工具 | 参数（全部必填） | 说明要点 |
|---|---|---|
| `create_object` | `prefabName`(string) / `name`(string) / `position`(number[3]) | 内置几何体名称或 `Assets/` 下预制体路径；`position` 为世界坐标，`minItems = maxItems = 3` |
| `rename_objects` | `keyword`(string) / `prefix`(string) | 名称包含 `keyword` 的物体加前缀；没给前缀时模型填保守默认 `Renamed_` |
| `set_property` | `name`(string) / `property`(enum 13 项) / `value`(string) | 属性枚举：`active`、`static`、`tag`、`layer`、`position.x/y/z`、`rotation.x/y/z`、`localScale.x/y/z`；`value` 一律写成字符串 |
| `add_component` | `name`(string) / `component`(string) | 组件类名（不含命名空间），已存在不重复添加 |

- 常量：`CreateObject` / `RenameObjects` / `SetProperty` / `AddComponent`（工具名）、`SetPropertyNames`（13 项枚举，W5-04 执行器按同一列表分派）、`All`（顺序即 `tools` 数组顺序）、`SystemPrompt`（只要求从给定工具里选一个并填参数，不输出多余解释）；
- 方法：`NamesText`（`create_object / rename_objects / set_property / add_component`）、`Find(name)`、`BuildToolsJson()`（紧凑单行，塞请求体）、`BuildToolsJson(pretty)`（2 空格缩进）、`BuildToolsJsonFileContent()`（缩进版 + 末尾换行，导出 `tools.json`）、`EscapeJsonString`（引号 / 反斜杠 / 控制字符转义）。

### 3. 新增 `Assets/Editor/Core/ToolCall.cs`（164 行）

模型返回的一次工具调用模型（只承载数据，不执行）：

- 属性：`Id`（回传 tool 消息用，W5-04）、`Name`、`ArgumentsJson`（**是 JSON 字符串，需要再解析一次**才能得到参数对象，W5-04 负责）；构造把 null 归一为空串；
- 文案纯函数：`FormatInline()`（`工具名(参数 JSON)`）、`FormatCallsInline`（`；` 分隔，空为「（无）」）、`FormatNames`（`、` 分隔，用于请求成功日志）、`FormatSelectionStatus` / `FormatSelectionLog` / `FormatSelectionOutputNotice`（`模型选择了 N 个工具调用（W5-03 仅展示，不执行）：…`）、`FormatSelectionRequestLog`、`FormatNoToolCallStatus` / `FormatNoToolCallLog` / `FormatNoToolCallOutputNotice`（附 `finish_reason`，空白显示「未知」）、`FormatEmptyInstructionStatus` / `FormatEmptyInstructionLog`。

### 4. 修改 `Assets/Editor/Core/LLMClient.cs`（826 → 910 行）与 `LLMResult.cs`（121 → 143 行）

- `SendChatAsync(prompt, cancellationToken, systemPrompt, string toolsJson = null)`：新增可选 `toolsJson`；请求日志在 System Prompt 后追加「，已附带工具定义（N 字符）」；
- `BuildRequestBody(..., string toolsJson)`：`toolsJson` 为 null / 空白时**与旧请求体逐字节一致**；传入时在闭合 `}` 前拼接 `,"tools":[...],"tool_choice":"auto"}`（`JsonUtility` 不能嵌入原始 JSON，故用字符串拼接）；
- `ParseResponse`：解析 `choices[0].message.tool_calls` → `MapToolCalls` 映射为 `ToolCall[]`，**跳过残缺项**（null / 缺 `function` / 空工具名）；未返回时为空数组；`content` 为空也视为成功（Tool Calling 响应 `content` 通常为空、`finish_reason = "tool_calls"`）；
- DTO 拆分：请求仍用 `ChatMessage { role, content }`；响应改用新的 `ResponseMessage { role, content, tool_calls }` + `ToolCallDto { id, type, function }` + `ToolCallFunctionDto { name, arguments }`，**避免请求体多出 `tool_calls: null`**；
- `LLMResult`：新增 `ToolCalls`（`IReadOnlyList<ToolCall>`，永不为 null）与 `HasToolCalls`；`Success(..., ToolCall[] toolCalls = null)`；`Failure` 为空数组；`WithAttempts` 保留 `ToolCalls`；
- 请求成功日志在 `HasToolCalls` 时追加 `，tool_calls=N（工具名、…）`；
- 流式 `SendChatStreamAsync` 暂不支持 `tool_calls` 增量（工具选择轮走非流式，最终总结轮 W5-04 再定是否流式）。

### 5. 修改 `Assets/Editor/UI/AIAssistantWindow.cs`（2073 → 2299 行）

- 操作栏下方新增 `DrawToolCallArea()`（标题「工具调用（W5-03：只选择，不执行）」）：
  - 「测试工具选择」按钮（112×22，带 tooltip，`_isSending` 时禁用）+ 一行提示「输入框写「把 Cube 改名」等指令 → 点左侧按钮看模型选哪个工具」；
  - 状态：正在请求（「（正在请求模型选择工具…）」）/ 有结果（HelpBox 内逐条 `N. 工具名` + 参数 JSON，无参数显示「（无参数）」）/ 尚无结果 / 状态提示行；
- `SelectTool()` → `SelectToolAsync()`：取输入框指令（为空只写状态 + Warning，不发请求）→ `ResetToolCallState()` → 读配置（无效写 `[配置错误]`）→ 非流式 `SendChatAsync(instruction, token, EditorToolDefinitions.SystemPrompt, EditorToolDefinitions.BuildToolsJson())` → 成功时存 `_lastToolCalls` 并写状态行 / Console / 输出区摘要；**没有返回 tool call 时**输出 `[工具选择] 模型没有返回 tool call（finish_reason=…）` 并把模型原始回复追加到输出区；取消 / 失败 / 未预期异常与普通发送同路径（保留已输出内容、按钮恢复「发送」）；`finally` 复位 `_isSending` / `_isSelectingTool`；
- 新增字段：`_lastToolCalls`、`_lastToolCallStatus`、`_isSelectingTool`；`ResetToolCallState()` 供新请求与 `Clear()` 复用；
- 顶部流程提示与折叠说明补 W5-03 一行；`OnGUI` 调用顺序：`DrawHeader → DrawInputArea → DrawReviewInputArea → DrawActionBar → DrawToolCallArea → DrawGenerateResultArea → DrawReviewResultArea → DrawOutputArea`。

### 6. 仓库根 `tools.json`

由 `EditorToolDefinitions.BuildToolsJsonFileContent()` 导出：4 个工具、2 空格缩进、末尾换行、UTF-8 无 BOM（5,416 字节 / 4,026 字符）；`EditorToolDefinitionsTests.ToolsJsonFile_MatchesDefinitions` 读取仓库文件与 `BuildToolsJsonFileContent()` **逐字符比对**，防止 `tools.json` 与代码漂移（改工具定义后必须重新导出）。

### 7. 测试（361 → 411）

- 新增 `Assets/Tests/Editor/EditorToolDefinitionsTests.cs`（316 行，**23 个**）：4 个工具顺序与 snake_case 名、`Find`、`NamesText`、`SystemPrompt` 非空、每个工具的参数名 / 必填 / 类型（`position` 数组约束、`set_property` 13 项枚举）、description 足够清晰、所有参数有说明、紧凑 JSON 单行含 4 个 function、`required` 数组、枚举值、缩进版格式、文件内容末尾单换行、`EscapeJsonString` 转义、`tools.json` 与定义逐字符一致、重复参数名 / 空名 / 工厂参数校验；
- 新增 `Assets/Tests/Editor/ToolCallTests.cs`（175 行，**17 个**）：构造 null 归一、`FormatInline`、多调用拼接与空列表、`FormatNames`、选择状态 / 日志 / 输出区摘要 / 请求日志、无 tool call 文案（含空 `finish_reason`）、空指令文案；
- `LLMClientTests.cs` 新增 **10 个**（11 → 21）：带 tools 追加 `tools` + `tool_choice`、空白 tools 与旧请求体逐字节一致、system + tools 顺序、stream + tools、解析单 / 多 / 残缺 tool_calls、同时有 content、无 tool_calls 返回空、`WithAttempts` 保留 `ToolCalls`。

## 三、离线校验与真实接口试跑

- 离线编译（`.scratch/w2-02-compilecheck`，排除本机 `Assets/Editor/Generated/` 测试产物）：**0 warning / 0 error**。
- 断言校验（`.scratch/w5-03-verify`）：**97 passed / 0 failed**（`LLMClient` 里依赖 `JsonUtility` 的解析脱离 Unity 抛异常，由 Unity EditMode 测试覆盖）。
- 真实接口试跑（`.scratch/w5-03-tool-trial`，`env -u HTTP_PROXY ... dotnet run`，请求体与 `LLMClient` 一致：`stream=false`、`max_tokens=1024`、`tools` 4 个 + `tool_choice:"auto"`；响应 `model=deepseek-flash`、`content=""`、`finish_reason="tool_calls"`，`tool_calls[i]` 带 `index` 字段）：**两轮均 5/5 返回预期 tool call**。

| # | 指令 | 工具 | 模型填的参数 | completion_tokens |
|---|---|---|---|---|
| 1 | 把 Cube 改名 | `rename_objects` | `{"keyword": "Cube", "prefix": "Renamed_"}` | 56 |
| 2 | 给所有名字里包含 Cube 的物体加上 Prop_ 前缀 | `rename_objects` | `{"keyword": "Cube", "prefix": "Prop_"}` | 55 |
| 3 | 在场景里创建一个叫 Player 的 Cube，位置在 (0, 1, 0) | `create_object` | `{"prefabName": "Cube", "name": "Player", "position": [0, 1, 0]}` | 79 |
| 4 | 把 Cube 的 static 设为 true | `set_property` | `{"name": "Cube", "property": "static", "value": "true"}` | 70 |
| 5 | 给 Cube 添加 Rigidbody 组件 | `add_component` | `{"name": "Cube", "component": "Rigidbody"}` | 57 |

> 观察：`arguments` 是 **JSON 字符串**（值里带空格），W5-04 解析时不能直接当对象用；`prompt_tokens` 约 1,369 ~ 1,386（tools JSON 4,026 字符 + System Prompt + 指令），每轮缓存命中约 1,152。

## 四、验收步骤与结果（2026-12-30，九思在 Unity 中验证通过）

1. Ctrl+R 后 Console 0 error / 0 warning，Test Runner EditMode **411 passed**。
2. 窗口输入「把 Cube 改名」→ 点「工具调用」区「测试工具选择」→ 区域显示 `1. rename_objects` 与参数 JSON，Console 出现 `[工具选择] 模型返回 1 个 tool call：rename_objects(…)`；**场景里的物体没有被改名**（W5-03 只选择不执行）。
3. 清空后输入与场景无关的问题（如「你好」）→ 点「测试工具选择」→ 状态行提示「模型没有返回 tool call（finish_reason=…）」，原始回复在输出区。

## 五、设计取舍与边界

- **Schema 与执行彻底分离**：W5-03 没有任何 `UnityEditor` 场景写操作，模型只返回结构化选择；执行器、确认与 Undo 全部留给 W5-04，便于先验证「模型选得对不对」再接执行。
- **`tools.json` 与代码双份存在**：人读 `tools.json` 评审，代码以 `EditorToolDefinitions` 为唯一数据源；用单测逐字符比对把两份钉在一起，避免只改一边。
- **请求 DTO 与响应 DTO 分开**：`ChatMessage` 不加 `tool_calls` 字段，保证不传 tools 时请求体与旧版逐字节一致；响应侧独立 `ResponseMessage` 才能解析 `tool_calls`。
- **字符串拼接 `tools` 字段**：`JsonUtility` 不支持嵌套原始 JSON，`BuildRequestBody` 在闭合括号前拼 `"tools":[...],"tool_choice":"auto"`；空白 tools 直接返回旧 JSON（测试锁定）。
- **流式暂不支持 tool_calls**：SSE 的 `delta.tool_calls` 是分片增量（参数按片段拼接），W5-03 工具选择轮走非流式，避免半截 JSON 参数；W5-04 工具调用轮同样先走非流式。
- **`value` 一律字符串**：`set_property` 的 `value` 用 `string` 而非多类型 union，Schema 简单、模型不易填错；类型转换与非法值报错由 W5-04 执行器负责。
- **边界**：不校验模型填的参数是否合法（只展示）；不处理多工具并行执行；`tool_calls` 中 `id` 缺失时为空串（W5-04 回传 tool 消息时需要 id）。

## 六、下一步

- **W5-04 本地工具执行器与两轮回调**：`Assets/Editor/Tools/ToolExecutor` 按同一套参数名解析 `arguments` JSON → 调 Unity Editor API 执行（改场景前确认 + `Undo` 注册，找不到对象报错不硬改）→ 把结果作为 `role:"tool"` 消息回传 → 让模型总结；先把 `LLMClient` 的请求体扩展为可携带 assistant `tool_calls` 消息 + tool 消息（或新增专用方法）。
