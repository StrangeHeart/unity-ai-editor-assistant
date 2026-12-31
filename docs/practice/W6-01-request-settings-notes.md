# W6-01 设置页请求参数与窗口状态条记录

> 日期：2026-12-31 ｜ 对应代码：`e7b9730` ｜ 任务：第 6 周 · W6-01「设置页与状态提示」

## 一、这一步要解决什么

W5 结束时窗口已经能对话、审查、生成脚本、用工具改场景，但请求参数（温度 / 最大 token / 超时）全写死在代码里，界面也看不出当前是「就绪」「请求中」还是「出错」。W6-01 做三件事：

1. **设置面板可配置**：设置页在原有连接参数（Base URL / 模型名 / API Key 掩码）基础上新增请求参数区——**温度**（0~2 滑块）、**最大 token**（64~8192）、**超时**（1~300 秒），存 `EditorPrefs`；
2. **改完无需重启即生效**：窗口每次发请求前通过 `LLMRequestSettings.CreateClient(config)` 重新读取参数创建客户端，不重编译、不重启 Unity，下一次请求立即按新参数发出；
3. **状态可见**：窗口顶部新增状态条「就绪 / 请求中…（当前操作）/ 出错：原因」与当前生效参数摘要（模型 · 温度 · 最大 token · 超时），五条请求链路（发送 / 审查 / 生成脚本 / 工具选择 / AI 操作）全部接入。

## 二、实现要点

### 1. 新增 `Assets/Editor/Core/LLMRequestSettings.cs`（147 行）

纯静态设置类，只做「读 / 写 / 钳制 / 创建客户端 / 文案」，不直接发请求，便于单测：

| 成员 | 说明 |
|---|---|
| `Temperature` / `MaxTokens` / `TimeoutSeconds` | 三个 `EditorPrefs` 属性（键 `UnityAiAssistant.Request.Temperature` / `.MaxTokens` / `.TimeoutSeconds`），get 时也钳制，坏值不会进入请求 |
| 默认值 | 温度 `1.0`（与不传 temperature 时服务端默认一致）、最大 token `1024`（= `LLMClient.DefaultMaxTokens`）、超时 `30`（= `LLMClient.DefaultTimeoutSeconds`） |
| 范围 | 温度 `0 ~ 2`（保留两位小数，NaN 退回默认）、最大 token `64 ~ 8192`、超时 `1 ~ 300` |
| `ClampTemperature` / `ClampMaxTokens` / `ClampTimeoutSeconds` | 钳制纯函数（写设置页越界提示、单测用） |
| `ResetToDefaults()` | 三项恢复默认 |
| `CreateClient(LLMConfig)` | 每次请求读取最新参数并 `new LLMClient(config, timeoutSeconds, DefaultMaxRetries, DefaultRetryBaseDelayMilliseconds, Temperature, MaxTokens)` |
| `FormatSummary(...)` | 单行摘要，如 `温度 0.5 · 最大 2048 tokens · 超时 60s`（窗口顶部参数行与设置页状态提示共用） |

### 2. `Assets/Editor/Core/LLMClient.cs`（988 → 1053 行）

- **构造**新增两个尾参 `double? temperature = null, int defaultMaxTokens = DefaultMaxTokens`；校验温度 0~2 / 非 NaN、`defaultMaxTokens > 0`；新增只读属性 `Temperature`（`double?`）与 `DefaultRequestMaxTokens`（**避免与常量 `DefaultMaxTokens` 重名**——离线编译时报过属性重名的错）。
- **请求体**：`BuildRequestBody(..., string toolsJson, double? temperature = null)` 与 `BuildMessagesRequestBody(..., double? temperature = null)` 在闭合括号前用 `StringBuilder extras` 拼接，温度排在 `tools` 之前；`temperature == null` 时旧请求体**逐字节不变**（既有精确 JSON 断言全部保留）。温度数字用 `FormatTemperature`（`ToString("0.##", CultureInfo.InvariantCulture)`，0.7 → `0.7`、1.0 → `1`），避免中文系统出现逗号小数点。
- **`maxTokens` 默认值**：`SendChatStreamAsync` 与 `SendChatWithMessagesAsync` 的 `maxTokens` 默认从 `DefaultMaxTokens` 改为 `0`，传 0 时使用客户端 `_defaultMaxTokens`（设置值），负值抛 `ArgumentOutOfRangeException`；`SendChatAsync` 直接用 `_defaultMaxTokens`。
- **日志第一行参数摘要**（验收反馈后补充）：新增 `FormatRequestParamsLog(temperature, maxTokens, timeoutSeconds)` → `temperature=0.5，max_tokens=2048，超时=60s`（未设置温度时 `temperature=未设置`），三条请求日志的第一行都带上它，请求体日志保持原样。

### 3. `Assets/Editor/UI/AIAssistantSettingsWindow.cs`（368 → 460 行）

- 字段 `_temperature` / `_maxTokens` / `_timeoutSeconds`，`ReloadFields()` 从 `LLMRequestSettings` 读值；`minSize` 480 × 580；
- `DrawRequestSettings()`：温度 `Slider`（右侧两位小数标签）、最大 token / 超时 `IntField`、范围说明（引用 `ScriptGenerationPrompt.MaxTokens`，提示生成脚本至少 4096）、按钮「应用请求参数」/「恢复默认请求参数」；
- `ApplyRequestSettings()`：先钳制、再写入、越界时状态提示追加「超出范围的值已自动钳制到允许范围」，并提示「无需重启，下一次请求立即生效」；
- 模型字段标签改为「模型名（Model）」；模型名 / Base URL / API Key（密码框 + 掩码）沿用 W2-04 原有实现。

### 4. `Assets/Editor/UI/AIAssistantWindow.cs`（2587 → 2726 行）

- **顶部状态条**：`internal enum HeaderStatusKind { Ready, Busy, Error }`；`SetHeaderStatus(kind, detail)`、`ResetBusyHeaderStatus()`（`finally` 兜底恢复到「就绪」）、`ApplyResultHeaderStatus(LLMResult)`（成功或 Cancelled → 就绪，其余 → 出错）、纯函数 `FormatHeaderStatus(kind, detail)`（`就绪` / `请求中…（发送）` / `出错：原因`，原因空为 `出错：未知错误`）与 `GetHeaderStatusMessageType(kind)`（Info / Error / None）。`DrawHeader()` 在「向大模型提问」标题后显示状态 HelpBox 与参数摘要行。
- **参数摘要**：`_headerConfigSummary` 由 `RefreshHeaderSummary()` 生成（`LLMConfig.Load()` + `LLMRequestSettings.FormatSummary()`），只在 `OnEnable()` 与 `OnFocus()` 刷新，**不在 OnGUI 每帧读配置 / 文件**。
- **五条链路全部接入状态**：发送（`SendAsync`）、审查（`ReviewSelectedScriptAsync`）、生成脚本（`GenerateScriptAsync`）、工具选择（`SelectToolAsync`）、AI 操作（`RunToolAgentAsync`）：配置失败 / 异常 → 出错；开始时 `SetHeaderStatus(Busy, 操作名)`；结果 → `ApplyResultHeaderStatus`；`finally` → `ResetBusyHeaderStatus()`；确认框取消 → 就绪。
- **创建客户端**：5 处 `new LLMClient(config)` 全部替换为 `LLMRequestSettings.CreateClient(config)`。
- **生成脚本**：`scriptMaxTokens = Math.Max(LLMRequestSettings.MaxTokens, ScriptGenerationPrompt.MaxTokens)`（≥ 4096），避免用户把最大 token 调小后长脚本被截断；该请求日志里的 `max_tokens` 会是 max 值（如 4096），属预期。
- 帮助文案补充顶部状态条与设置页参数说明。

### 5. 测试（489 → 519）

| 文件 | 新增 | 覆盖 |
|---|---|---|
| `Assets/Tests/Editor/LLMRequestSettingsTests.cs`（新建，202 行，11 个） | 11 | 温度 / 最大 token / 超时钳制、温度四舍五入与 NaN、摘要文案、默认值与客户端常量一致、EditorPrefs 存取（含越界自动钳制）、恢复默认、`CreateClient` 读取设置值、**设置 0.5 / 2048 / 60 → 客户端 → 拼流式与多轮两条请求体均含 `"max_tokens":2048,"temperature":0.5}`** + 日志首行摘要 |
| `Assets/Tests/Editor/LLMClientTests.cs`（368 → 519 行，26 → 40 个） | 14 | 带 / 不带 temperature 的请求体（流式与多轮）、温度数字格式、温度与 tools 的先后顺序、`FormatRequestParamsLog` 带 / 不带温度、构造参数校验（温度越界 / NaN、`defaultMaxTokens` ≤ 0） |
| `Assets/Tests/Editor/AIAssistantWindowTests.cs`（273 → 313 行，24 → 29 个） | 5 | `FormatHeaderStatus`：就绪 / 请求中（带操作名与空操作名）/ 出错（带原因与空原因）、`GetHeaderStatusMessageType` 映射 |

存取 `EditorPrefs` 的用例都在 `finally` 里恢复原值，不污染本机设置。

## 三、验收时发现的问题与修正（日志看不到参数）

九思按验收步骤操作到第 3 步时反馈：「没有看到 Console 里的请求体应含 `"max_tokens":2048` 和 `"temperature":0.5`」。

**审查结论：请求体没丢参数**——`SendAsync` → `CreateClient`（0.5 / 2048 / 60）→ `SendChatStreamAsync(maxTokens = 0 → _defaultMaxTokens = 2048)` → `BuildRequestBody(..., temperature: 0.5)`，请求体结尾必然是 `…,"max_tokens":2048,"temperature":0.5}`；设置窗口、窗口顶部参数行、客户端、请求体、日志逐层核对均正确。

**原因**：请求体是一整条长 JSON，前面是 System Prompt（2,000+ 字符）+ 用户问题，`max_tokens` 与 `temperature` 排在最末尾；原日志第一行只写 `max_tokens=2048`、没写 temperature，Console 列表里长日志不展开、不滚动到底就看不到尾部，容易误判成「没带参数」。

**修正**（同属 W6-01 提交 `e7b9730`）：新增 `FormatRequestParamsLog`，把生效参数放到每条请求日志**第一行**：

```
[LLMClient] POST https://api.deepseek.com/chat/completions（流式，temperature=0.5，max_tokens=2048，超时=60s，已使用 System Prompt 2,xxx 字符）
请求体: {…,"stream":true,"max_tokens":2048,"temperature":0.5}
```

这样不展开请求体就能核对参数；并补了 3 个测试（`FormatRequestParamsLog` 2 个 + 设置 → 客户端 → 请求体链路 1 个），测试 516 → **519**。

**排查提示（写入验收步骤）**：若第一行显示 `temperature=1，max_tokens=1024，超时=30s` → 设置没点到「应用请求参数」；若第一行完全没有 `temperature=` → Unity 还没编译到新代码。

## 四、验证

- 离线编译（`.scratch/w2-02-compilecheck`）：**0 warning / 0 error**（期间修过一次 `DefaultMaxTokens` 属性与常量重名 → 属性改名 `DefaultRequestMaxTokens`）。
- Unity 无头测试（`.scratch/w5-05-unity`，`-batchmode -runTests -testPlatform EditMode`）：**519 / 519 passed**（含新增 `LLMRequestSettingsTests` 11、`LLMClientTests` +14、`AIAssistantWindowTests` +5；日志无编译错误）。
- Unity 验收（2026-12-31，九思验证通过）：
  1. 窗口顶部显示状态条「就绪」与当前参数行（模型 · 温度 · 最大 token · 超时）；
  2. 设置页把温度改 0.5、最大 token 改 2048、超时改 60 并点「应用请求参数」→ 回窗口顶部参数行立即更新（不重启、不重编译）；
  3. 发送请求时状态条变蓝「请求中…（发送）」，Console 最新 `[LLMClient] POST …（流式，temperature=0.5，max_tokens=2048，超时=60s，…）`，请求体末尾 `"max_tokens":2048,"temperature":0.5`；
  4. 制造失败（如断开网络 / 错误配置）→ 状态条变红「出错：原因」；
  5. 生成脚本时请求 `max_tokens` 为 `max(设置值, 4096)`；「恢复默认请求参数」后回到 1.0 / 1024 / 30；
  6. Test Runner EditMode Run All **519 passed**。

## 五、设计取舍与边界

- **为什么存 `EditorPrefs` 而不是配置文件**：三项请求参数是「本机偏好」，与窗口开关（System Prompt / 附上选中脚本）、配置路径同一套做法；不写进仓库、不写进项目文件，也不用改 `LLMConfig` 的本地 JSON（Key 相关仍只在仓库外配置文件 / 环境变量）。
- **为什么默认温度 1.0、默认 max_tokens 1024**：与未接入设置前完全一致（旧请求体与旧默认值都不变），升级后已有行为零回归；`Client` 的 `temperature` 默认 `null` 保证「不传就不带该字段」的旧行为仍可被测试锁定。
- **「无需重启」的实现方式**：参数在每次请求前 `CreateClient` 时快照进客户端实例；已发出的请求不受设置变化影响，下一次请求生效。
- **生成脚本的 max_tokens 取较大值**：用户把最大 token 调小（如 512）时，生成请求仍至少 4096，避免长脚本截断；该请求日志显示 max 值，与设置值不同属预期。
- **状态条刷新时机**：参数行只在 `OnEnable` / `OnFocus` 刷新（不在 `OnGUI` 每帧读配置 / 文件），从设置页切回 AI 窗口时自动更新；`ResetBusyHeaderStatus` 只负责把「请求中」恢复为「就绪」，失败原因保留到下一次状态变更。
- **边界**：超时对非流式是总时长、对流式是「多久没收到新内容」的空闲超时（沿用 W3-01）；Base URL / 模型名仍需在设置页点「保存到本地配置（仓库外）」才落盘；本任务不做日志文件 / token 成本统计（留给 W6-02）。

## 六、下一步

- **W6-02** 日志、token 统计与成本估算：记录每次请求的模型、输入 / 输出 token、耗时（不记录 Key）；窗口底部显示本次费用估算（优先读 `usage`，没有就按字符数粗估）。
