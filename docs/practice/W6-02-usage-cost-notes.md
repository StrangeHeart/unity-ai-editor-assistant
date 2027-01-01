# W6-02 请求用量统计、费用估算与请求日志记录

> 日期：2027-01-01 ｜ 对应代码：`b4a3b0f` ｜ 任务：第 6 周 · W6-02「日志、token 统计与成本估算」

## 一、这一步要解决什么

窗口已经能对话、审查、生成脚本、用工具改场景，但每次请求花了多少 token、等了多久、大概多少钱，只能自己翻 Console 里 `[LLMClient] 请求成功：prompt_tokens=...` 那一行去估。W6-02 把「用量可见」做成三件交付物：

1. **记录**：每次请求（对话 / 审查 / 生成脚本 / 工具选择 / AI 操作的每一轮与强制总结轮）结束后记一条用量——模型、输入 / 输出 / 合计 token、耗时、尝试次数、成功与否、失败类别、费用估算；**只记统计字段，不记 API Key / 请求头**；
2. **显示**：窗口底部固定显示「请求用量与费用估算」区（最近一次请求的耗时、输入 / 输出 / 合计 token、费用估算；不随外层滚动滚走），Console 同时打印同一摘要；
3. **落盘**：每条记录以 JSON Lines 追加到 `{项目根}/Logs/ai-assistant-requests.jsonl`（`Logs/` 已在 `.gitignore` 里，属本机数据，不入库）。

## 二、实现要点

### 1. 新增 `Assets/Editor/Core/RequestUsageRecord.cs`（178 行）

一次请求的用量记录（不可变对象）+ `UsageScenario` 枚举（对话 / 审查 / 生成脚本 / 工具选择 / AI 操作）：

| 成员 | 说明 |
|---|---|
| `UsageScenario` | `Chat` / `Review` / `GenerateScript` / `ToolSelect` / `ToolOperation`（只用于中文标签，不参与请求逻辑） |
| 字段 | `Timestamp`（本地时间）、`Scenario`、`Model`（空 → `未配置`）、`PromptTokens` / `CompletionTokens` / `TotalTokens`、`TokensEstimated`、`DurationMilliseconds`、`IsSuccess`、`ErrorKind`、`Attempts`、`CostCny`；构造时负数钳到 0、`Attempts` 至少 1、成功时 `ErrorKind` 置空串 |
| `Create(scenario, model, result, requestText, completionText, timestamp)` | 纯函数：**失败 / 取消** → token 与费用记 0，保留 `LLMResult.Kind` 与耗时；**成功且服务端返回了 `usage`** → 直接用 `PromptTokens` / `CompletionTokens` / `TotalTokens`（`TotalTokens` 为 0 时用两者之和）；**成功但没有 `usage`（都 0）** → 用 `ContextPacker.EstimateTokens(字符数)`（2 字符 / token）粗估输入与输出并置 `TokensEstimated = true` |

`requestText` / `completionText` 只用于粗估，**不落日志**。

### 2. 新增 `Assets/Editor/Core/RequestCostEstimator.cs`（84 行）

按 token 估算单次请求费用（人民币，仅供参考，**不是账单**）：

| 成员 | 说明 |
|---|---|
| 单价常量 | `deepseek-chat` 输入 2 元 / 输出 8 元每百万 token；`deepseek-reasoner` 4 / 16；未知模型默认 2 / 8 |
| `Estimate(model, promptTokens, completionTokens)` | `输入 token × 输入单价 + 输出 token × 输出单价`（除以 1,000,000），token 负数按 0 |
| `ResolvePrice(model, out in, out out)` | 模型名小写后做包含匹配：含 `reasoner` → 推理模型价；含 `deepseek-chat` 或等于 `deepseek` → 对话模型价；其余 → 默认价（兼容代理给模型名加前后缀） |
| `IsKnownModel(model)` | 是否命中单价表；未命中时摘要 / 日志标注「默认单价」 |

纯函数、不读配置、不写文件。

### 3. 新增 `Assets/Editor/Core/RequestUsageLog.cs`（224 行）

用量记录的文案格式化与 JSON 行拼装（纯函数）：

| 成员 | 输出示例 / 说明 |
|---|---|
| `EmptySummary` | `最近一次请求：尚无（完成一次请求后，这里显示耗时、输入 / 输出 token 与费用估算）` |
| `DescribeScenario` | `对话` / `审查` / `生成脚本` / `工具选择` / `AI 操作` |
| `FormatDuration(ms)` | 不足 1 分钟 `1.23s`（两位小数）；满 1 分钟 `1 分 5.00 秒`；负数按 0 |
| `FormatCost(cny)` | 固定 4 位小数：`¥0.0051`（不变文化；NaN / Infinity 按 0） |
| `FormatMetrics(record)` | 成功：`对话 · 模型 deepseek-chat · 耗时 1.23s · 输入 1,422 / 输出 286 / 合计 1,708 tokens（服务端 usage） · 费用约 ¥0.0051`（重试过追加 ` · 共尝试 N 次`；未知模型追加 `（默认单价）`；粗估 token 追加 `（按粗估 token）`）；失败：`… · 失败（Timeout）`（失败不显示费用） |
| `FormatSummary(record)` | `最近一次请求：` + `FormatMetrics`；null → `EmptySummary` |
| `FormatConsoleLog(record, logPath, writeError)` | `[AI 助手] 请求用量：{指标}；已追加到请求日志 {路径}`；写入失败时改为 `…；请求日志写入失败：{原因}` |
| `BuildJsonLine(record)` | 一行 JSON（不含换行）：`time` / `scenario` / `model` / `promptTokens` / `completionTokens` / `totalTokens` / `tokensEstimated` / `durationMs` / `attempts` / `success` / `errorKind` / `costCny`；字符串做 JSON 转义；**没有任何 Key / 请求头字段** |

### 4. 新增 `Assets/Editor/Core/RequestUsageWriter.cs`（93 行）

整个用量功能**唯一写文件的地方**：

- 路径：`ResolveLogPath(Application.dataPath)` → `{项目根}/Logs/ai-assistant-requests.jsonl`（`dataPath` 为空返回空串）；
- `TryAppend(dataPath, record, out logPath, out error)`：目录不存在自动创建，追加一行 JSON + `\n`（UTF-8 **无 BOM**）；成功返回 true 并给出完整路径；失败返回 false + 中文原因（不抛异常）；
- 常量 `LogFolderName = "Logs"`、`LogFileName = "ai-assistant-requests.jsonl"`、`LogRelativePath`、`HintText`（`请求明细追加到 Logs/ai-assistant-requests.jsonl（不记录 API Key / 请求头）。`）；
- 只依赖 `System.IO`，不依赖 Unity API，测试可传临时目录直接验证落盘与追加。

### 5. `Assets/Editor/Core/LLMResult.cs`（143 → 171 行）

- 新增 `DurationMilliseconds`（`long`，本次 `Send*` 调用从开始到返回的总耗时，含重试与退避等待；未测量为 0）；
- 新增 `internal LLMResult WithDuration(long)`（负数按 0，其余字段原样复制）；
- `WithAttempts` 同步保留 `DurationMilliseconds`。

### 6. `Assets/Editor/Core/LLMClient.cs`（1053 → 1071 行）

- 三个 `Send*`（`SendChatAsync` / `SendChatWithMessagesAsync` / `SendChatStreamAsync`）用 `Stopwatch` 包住发送与重试，返回 `result.WithDuration(stopwatch.ElapsedMilliseconds)`；
- 流式重试循环抽成 `private SendChatStreamWithRetryAsync(...)`，让耗时只在外层公开入口统计一次；请求体、解析、重试与错误分类逻辑**未动**。

### 7. `Assets/Editor/UI/AIAssistantWindow.cs`（2726 → 2796 行）

- 字段 `_lastUsageSummary`；新增 `RecordRequestUsage(scenario, model, result, requestText, completionText)`：`RequestUsageRecord.Create` → 更新底部摘要 → `RequestUsageWriter.TryAppend(Application.dataPath, ...)` → 打 `[AI 助手] 请求用量：…`（写日志失败改 `Debug.LogWarning`，不影响请求结果）；
- 五条链路共 6 处调用：`SendAsync`（对话）、`ReviewSelectedScriptAsync`（审查）、`GenerateScriptAsync`（生成脚本）、`SelectToolAsync`（工具选择）、`RunToolAgentAsync` 的**每一轮**与**强制总结轮**（AI 操作）；都在拿到 `result` 后、更新状态条之前调用；
- 新增 `DrawUsageFooter()`：放在 `OnGUI` 外层滚动**之外**（窗口底部固定可见）——标题「请求用量与费用估算」、摘要行（`wordWrappedMiniLabel`）、日志提示行；
- 帮助文案补充底部用量区说明。

### 8. 测试（519 → 556）

| 文件 | 新增 | 覆盖 |
|---|---|---|
| `Assets/Tests/Editor/RequestUsageLogTests.cs`（新建，372 行，26 个） | 26 | 单价表（chat / reasoner / 未知 / 含前缀后缀 / 空模型）、`Estimate` 计算与负数钳制、`RequestUsageRecord.Create`（服务端 usage 优先 / 成功无 usage 按字符粗估并标 `TokensEstimated` / 失败记 0 与错误类别 / 取消）、`DescribeScenario`、`FormatDuration`（秒 / 分秒 / 负数）、`FormatCost`（4 位小数 / 负数 / NaN）、`FormatMetrics`（成功 / 重试 / 未知模型 / 粗估 / 失败）、`FormatSummary`（null → 占位）、`FormatConsoleLog`（带路径 / 写失败）、`BuildJsonLine` 字段与转义、**断言 JSON 行不含 `key` / `authorization` / `bearer` 字段** |
| `Assets/Tests/Editor/RequestUsageWriterTests.cs`（新建，171 行，9 个） | 9 | `ResolveLogPath`（正常 / 空 / 上溯）、`TryAppend` 新建目录并落盘、追加两条、UTF-8 无 BOM、空记录 / 空路径失败原因、写入失败返回 false 不抛异常、磁盘行可被 `BuildJsonLine` 对照 |
| `Assets/Tests/Editor/LLMClientTests.cs`（519 → 548 行，40 → 42 个） | 2 | `WithDuration` 设置耗时与负数钳制、`WithAttempts` 保留 `DurationMilliseconds` |

落盘相关用例写系统临时目录并在 `finally` 清理。

## 三、设计取舍与边界

- **优先服务端 `usage`，缺失才粗估**：`usage` 是服务商真实计数；流式 `[DONE]` 前一般会带 `usage`，但代理 / 个别兼容接口不返回或返回 0，此时用 `ContextPacker.EstimateTokens`（2 字符 / token，与 W3-04 同一口径）兜底并**显式标注**「按字符粗估」，避免把粗估当真实用量。
- **费用是估算，不是账单**：单价按 DeepSeek 公开价目写死常量，仅用于窗口与日志参考；缓存命中折扣、错峰优惠、阶梯价、代理加价都不体现；未知模型按默认价并标「默认单价」。不引入配置文件（改单价要改代码 + 测试锁定）。
- **失败请求 token 记 0**：失败 / 取消没有可信的 token 与费用，只留耗时、尝试次数与错误类别，方便看「重试了多少次、等了多久」。
- **耗时含重试与退避**：`Stopwatch` 覆盖整个 `Send*`，所以 `DurationMilliseconds` 是用户真实等待时间；需要单次耗时看 `[LLMClient]` 逐次日志。
- **日志是 JSON Lines 且只写统计字段**：字段固定、文件名固定（`Logs/ai-assistant-requests.jsonl`），方便之后用脚本汇总；`RequestUsageRecord` 从结构上就不持有 Key，窗口也不把 Key 传进去，**日志里没有 Key / Authorization / Bearer**；写日志失败只打 Warning，不影响请求结果。
- **为什么放 `Logs/`**：Unity 已把 `Logs/` 当本机缓存目录并写入 `.gitignore`，请求记录含本机使用习惯，不适合入库；窗口底部与 Console 都给出路径，验收 / 排查时直接找得到。
- **窗口底部固定可见**：放在外层 `ScrollView` 之外（与 W5-02 的「输出区不要被上方内容挤走」同一考虑），只占两行高度；显示的是最近一次请求，不保留历史（历史在 jsonl 文件里）。
- **边界**：不做跨请求汇总 / 预算告警 / 按天统计（留给后续可选任务）；不改 `LLMConfig`（费用单价不进配置）；不改请求体与响应解析。

## 四、验证

- 离线编译（`.scratch/w2-02-compilecheck`）：**0 warning / 0 error**。
- Unity 无头测试（`.scratch/w5-05-unity`，`-batchmode -runTests -testPlatform EditMode`）：**556 / 556 passed**（新增 `RequestUsageLogTests` 26、`RequestUsageWriterTests` 9、`LLMClientTests` +2）。
- Unity 验收（2027-01-01，九思验证通过）：
  1. 编译通过（新增 4 个 Core 文件与 2 个测试文件），Console 无编译错误；
  2. 关 Clash 系统代理后，`Window/AI 助手` 发送一条消息 → 窗口底部出现「请求用量与费用估算」：`最近一次请求：对话 · 模型 deepseek-chat · 耗时 X.XXs · 输入 … / 输出 … / 合计 … tokens（服务端 usage） · 费用约 ¥0.0xxx`，下方提示日志路径；
  3. Console 出现 `[AI 助手] 请求用量：…；已追加到请求日志 F:\Projects\unity-ai-editor-assistant\Logs\ai-assistant-requests.jsonl`；
  4. 打开 `Logs/ai-assistant-requests.jsonl`：每行一条 JSON（`time` / `scenario` / `model` / token / `durationMs` / `attempts` / `success` / `errorKind` / `costCny`），**没有 API Key、Authorization、Bearer 等字段**；
  5. 再点「审查选中脚本」或「生成脚本」→ 文件追加第二条（`scenario` 分别为 `审查` / `生成脚本`），窗口底部刷新为最近一次；
  6. Test Runner EditMode Run All：**556 passed**。

验收前预判并说明过：日志里出现「按字符粗估」说明该次响应没带 `usage`（属正常兜底）；生成脚本的 `max_tokens` 是 `max(设置值, 4096)`，与设置页不同属预期（W6-01 约定）。

## 五、下一步

- **W6-03** 写「30 秒看懂」的项目 README：把功能清单草稿扩成完整 README（截图 / 架构图 / 三步安装 / 已知限制 / Roadmap / 项目叙事）；费用单价表、窗口底部截图、请求日志示例可作为「可信度」素材引用。
