# W4-02 审查 Prompt 与输出 Schema（JSON 数组 + 解析降级）记录

> 日期：2026-12-29 ｜ 对应代码：`0fe91e1` ｜ 任务：第 4 周 · W4-02「设计审查 Prompt 与输出 Schema」

## 一、这一步要解决什么

W4-01 已经把选中的 `.cs` 转成「带行号的全文」；W4-02 要让模型按**固定格式**返回审查意见，程序能**可靠解析**，解析失败也不丢内容：

1. 一套审查专用 System Prompt：固定六类审查项 + 硬约束 + 纯 JSON 数组 Schema（`line / severity / issue / suggestion`）；
2. 把审查请求接到窗口「审查选中脚本」按钮 / 菜单上：流式显示原始回复，结束后解析；
3. 解析成功 → 结构化问题列表 + 统计（高 / 中 / 低）+ Console 验收日志，并缓存结果给 W4-03 的列表 UI 用；
4. 解析失败 → **降级为纯文本**，保留模型原始回复并在输出区 / Console 说明原因，不丢回答。

## 二、实现要点

### 1. 新增 `Assets/Editor/Core/ReviewPrompt.cs`（102 行）

| 成员 | 作用 |
|---|---|
| `MaxIssues = 8` | 写入 Prompt 的条数上限（控制单次输出长度，降低 `max_tokens=1024` 截断概率） |
| `ReviewCategories` | 固定六类审查项：`GC/内存`、`空引用`、`性能`、`命名与可读性`、`Unity 生命周期`、`热更边界` |
| `FieldLine / FieldSeverity / FieldIssue / FieldSuggestion` | Schema 字段名常量（解析器与 Prompt 共用，避免两边写错） |
| `SampleOutput` | 一条**不涉及项目答案**的示例（防提示泄漏，不指向 BadExample 的 4 个雷） |
| `System` | 审查专用 System Prompt（1,145 字符）：角色 → 六类审查项 → 硬约束（只报有把握 / 必须引用左侧行号 / severity 只能是高·中·低 / 按严重度排序 / 各 ≤ 80 字 / 不猜上下文）→ 输出格式（只输出一个 JSON 数组，不包围栏、不解释；无问题输出 `[]`） |
| `BuildUserMessage(input)` | 拼 user message：`请审查下面的 Unity C# 脚本（共 N 行）。每行左侧的 \`N | \` 是行号……` + `文件：{AssetPath}` + 带行号全文（不截断）；`input == null` 抛 `ArgumentNullException` |

> 与 `SystemPrompt` 的关系：普通问答用三节 Markdown（结论 / 代码 / 注意事项），与审查要的「纯 JSON 数组」格式冲突，所以审查**单独一套 Prompt**，**不受窗口「使用 System Prompt」开关影响**。

### 2. 新增 `Assets/Editor/Core/CodeReviewResult.cs`（274 行）

| 类型 / 成员 | 作用 |
|---|---|
| `ReviewSeverity.Normalize(raw)` | 把 severity 归一到 `高 / 中 / 低`：识别中文三档、英文别名（high / critical / severe / blocker、medium / moderate / warning / warn、low / minor / info / suggestion）与中文同义词（严重 / 中等 / 警告 / 轻微 / 提示 / 建议）；空白 → 空串；无法识别 → **保留原文**（不因写法差异丢条目） |
| `ReviewSeverity.GetRank(severity)` | 排序权重：高 0、中 1、低 2、无法识别 3 |
| `ReviewIssue` | 一条问题：`Line`（1 起，对应带行号文本的 N）、`Severity`（已归一或原文）、`Issue`、`Suggestion` |
| `CodeReviewResult` | 一次审查结果：`IsSuccess` / `IsFallback`、`Issues`（永不为 null，保持模型输出顺序）、`RawText`（原始回复，成功失败都保留）、`Error`（中文原因）、`InvalidItemCount`（字段不全被丢弃条数）、`LineOutOfRangeCount` 与 `MaxLine`（行号越界保留但计数）、`Count / HighCount / MediumCount / LowCount / UnknownSeverityCount` |
| `Success(...)` / `Fallback(rawText, error)` | 两个静态构造入口 |
| `GetSortedIssues()` | 返回「严重度 高→中→低→无法识别，再按行号升序」的新列表（插入排序，稳定、不分配 LINQ），不改原顺序；W4-03 列表 UI 直接用 |

### 3. 新增 `Assets/Editor/Core/ReviewResultParser.cs`（746 行）

**为什么不用 `JsonUtility`**：不支持顶层数组（必须包 `{"items":[...]}` 壳）；类型不匹配时行为不直观、无法逐条校验 / 跳过非法条目；且需要离线可测的纯逻辑（不依赖 Unity ECall）。

自带最小 JSON 游标（`JsonCursor`）：字符串（含 `\" \\ \/ \b \f \n \r \t \uXXXX` 转义）、数字、对象、数组、`true/false/null`；容忍对象 / 数组末尾多余逗号；未知字段与嵌套值 `SkipValue` 跳过。

容错策略（对应验收「解析成功 / 失败降级纯文本」）：

| 情况 | 结果 |
|---|---|
| 回复为空 / 全空白 | 降级，`回复为空` |
| 包在 ` ```json ` 围栏里 / 前后有说明文字 | 先剥第一个围栏（围栏内有 `[` 时），再按**括号配对**提取第一个完整 JSON 数组（字符串里的括号不计）→ 仍可成功 |
| 合法数组、全部字段齐全 | 成功；`line` 取整数、`severity` 归一、`issue/suggestion` trim |
| 数组里混入非对象 / 缺字段 / `line` 非正或非整数 / 字段为空白 | 该条丢弃并计入 `InvalidItemCount`，其余照常 |
| 数组非空但**全部**不合格 | 降级（`没有字段齐全的问题条目`），避免误显示为「0 条问题」 |
| `[]` | **成功、0 条**（「未发现问题」是合法结论，不算解析失败） |
| 找不到 `[` / 数组未闭合（被截断）/ 语法错 / 数组后有多余内容 | 降级，附中文原因（如 `JSON 数组未闭合（可能回复被截断）`） |
| `line` 写成 `"19"` 或 `19.0 / 1.9e1` | 接受（值为整数）；`19.5`、`abc`、`0`、负数 → 丢弃该条 |
| `line > maxLine`（调用方传脚本总行数） | **保留**（模型可能数错行，供人工核对），计入 `LineOutOfRangeCount`；`maxLine = 0` 不校验 |

`TryExtractJsonArrayText(reply, out arrayText, out error)` 为公开纯函数（单测直接覆盖）。

### 4. `AIAssistantWindow.cs` 接入（+283 行）

- **状态字段**：`_lastReviewResult`（最近一次解析结果）、`_lastReviewedInput`（对应的输入快照，配对给 W4-03 定位）；`Clear()` 时一并清空。
- **入口**：「审查选中脚本」按钮与菜单 `Tools/AI 助手/审查选中脚本` 从 W4-01 的「只准备输入」升级为 `ReviewSelectedScript()` → `ReviewSelectedScriptAsync()`，**真实发起审查请求**：
  1. `_reviewInput == null` → `Debug.LogWarning("[AI 助手] 无法审查选中脚本：{原因}")`，不发请求；
  2. `LLMConfig.Load()` 无效 → 输出区写 `[配置错误]`；
  3. `ReviewPrompt.BuildUserMessage(input)` → `LLMClient.SendChatStreamAsync(userMessage, delta, token, ReviewPrompt.System)`，**流式显示模型原始回复**；
  4. `Debug.Log` 打印 `ScriptReviewInput.FormatLog(input)`（与 W4-01 同口径）+ `FormatReviewRequestLog(input, userMessage)`；
  5. 成功 → `ReviewResultParser.Parse(result.Content, input.LineCount)` → 缓存 → `Debug.Log(FormatReviewResultLog(review))` → 输出区追加 `FormatReviewOutputNotice(review)` 与 tokens 行；
  6. 取消 / 失败 / 未预期异常与普通发送同路径（保留已输出内容、按钮恢复「发送」）；取消时日志改为 `[AI 助手] 审查请求已停止：点击停止到结束耗时 X ms，已保留 N 字符，按钮已恢复为「发送」。`。
- **纯逻辑静态方法**（`internal static`，单测覆盖）：
  - `FormatReviewRequestLog(input, userMessage)`：null → `[AI 助手] 审查请求：未准备审查输入。`；否则 `[AI 助手] 审查请求：{路径}；带行号脚本 X 字符；审查 System Prompt Y 字符；user message Z 字符；整条请求估算约 T tokens。`（`ContextPacker.EstimateTokens`，2 字符 ≈ 1 token）；
  - `FormatReviewResultLog(result)`：成功 `解析成功，共 N 条问题（高 X / 中 Y / 低 Z[ / 未识别严重度 U]）[；字段不全已跳过 M 条][；行号超出范围 R 条（共 L 行）]；原始回复 K 字符。`；降级 `结构化解析失败（原因），已降级为纯文本显示；原始回复 K 字符。`；null → `审查结果：未解析。`；
  - `FormatReviewOutputNotice(result)`：0 条 `[审查结果] 解析成功：未发现问题（模型返回空数组 []）。`；有 N 条 `[审查结果] 解析成功：共 N 条问题（高 X / 中 Y / 低 Z[ …]）；结果已缓存，W4-03 将展示为可点击列表。`；降级 `[降级显示] 结构化解析失败（原因），已按纯文本保留上面的原始回复；请查看原文或重试。`。

### 5. 测试

| 文件 | 用例数 | 覆盖 |
|---|---|---|
| `ReviewPromptTests.cs`（新） | 8 | Prompt 角色 / 六类审查项 / 四个 Schema 字段 / 不猜 / 行号规则 / `[]` / 条数上限 / 样例可被解析器解析；`BuildUserMessage` null 抛异常、含行数·文件名·带行号首尾行 |
| `ReviewResultParserTests.cs`（新） | 48（17 `[Test]` + 31 `[TestCase]`） | 正常数组 / 围栏 / 说明文字 / `[]` / 空回复 / 纯文本 / 对象 / 截断 / 语法错 / 尾逗号 / 缺字段丢弃 / 全不合格降级 / 行号 0·负·非数字·字符串·整浮点·小数 / 非对象元素 / 嵌套未知字段 / severity 别名 31 组 / 未知 severity 保留 / 越界计数 / 转义（引号·反斜杠·换行·`\uXXXX`）/ trim / 空白 issue 丢弃 / `GetSortedIssues` 排序与不改原序 / 各计数 |
| `AIAssistantWindowTests.cs`（+9） | 12 → 21 | `FormatReviewResultLog`（成功 / null / 降级 / 跳过·越界·未识别附加段）、`FormatReviewOutputNotice`（0 条 / 多条 / 降级）、`FormatReviewRequestLog`（正常 / null） |

测试总数：**146 → 211**。

## 三、实测数据（BadExample.cs）

离线校验程序（不依赖 Unity，调用同一套 Core 类与窗口静态方法）对真实脚本跑出：

- `BadExample.cs`：33 行、1,072 字符、带行号后 1,231 字符
- 审查 System Prompt：1,145 字符
- 审查 user message：1,328 字符
- 整条请求估算：约 **1,237 tokens**（≈ (1,145 + 1,328) / 2）

离线校验覆盖 90+ 项断言（Prompt 要素、解析成功 / 各类降级、severity 别名 12 组、窗口 3 个格式化方法），结果 **ALL PASSED**。

## 四、验收步骤与结果（2026-12-29，九思在 Unity 中验证通过）

1. Ctrl+R 刷新：Console **0 error / 0 warning**；Test Runner → EditMode → Run All：**211 passed**。
2. 关掉 Clash 系统代理，选中 `Assets/Scripts/Test/BadExample.cs`，打开 `Window/AI 助手`，点「审查选中脚本」（或菜单 `Tools/AI 助手/审查选中脚本`）。
3. Console 依次出现：
   - `[AI 助手] 审查输入：Assets/Scripts/Test/BadExample.cs；文件名 BadExample.cs；总行数 33 行；字符数 1,072 字符；带行号后 1,231 字符（约 616 tokens）。`
   - `[AI 助手] 审查请求：Assets/Scripts/Test/BadExample.cs；带行号脚本 1,231 字符；审查 System Prompt 1,145 字符；user message 1,328 字符；整条请求估算约 1,237 tokens。`
   - `[AI 助手] 审查结果：解析成功，共 N 条问题（高 X / 中 Y / 低 Z）；原始回复 K 字符。`
4. 输出区**流式**显示模型原始 JSON，末尾追加 `[审查结果] 解析成功：…结果已缓存，W4-03 将展示为可点击列表。` 与 tokens 行。
5. 取消选中后点按钮：Console 打 Warning `[AI 助手] 无法审查选中脚本：…`，不发请求；请求中可点「停止」中止，日志 `[AI 助手] 审查请求已停止：…`。

## 五、设计取舍与边界

| 事项 | 取舍 | 原因 |
|---|---|---|
| Prompt 复用 | 审查独立 `ReviewPrompt.System`，不复用 `SystemPrompt.Default`，不受窗口开关影响 | 三节 Markdown 与纯 JSON 数组格式冲突；审查要稳定的机器可读输出 |
| JSON 解析 | 自写最小解析器（746 行），不用 `JsonUtility` | 顶层数组限制、无法逐条校验跳过、离线单测需要纯逻辑 |
| 失败处理 | 一律降级为纯文本并保留原始回复，**不丢内容**、不弹错误框 | 验收要求「解析失败降级纯文本」；模型偶发不守格式时用户仍能看到回答 |
| 非法条目 | 逐条丢弃并计数（`InvalidItemCount`），只有**全部**不合格才整体降级 | 避免一条字段缺失就让整次审查不可用 |
| `[]` | 视为成功 0 条，不算降级 | 「未发现问题」是合法结论 |
| severity 归一 | 中英文别名统一到高 / 中 / 低，无法识别保留原文并计数 | 模型常写 `high/medium/low`，不应因此丢条目 |
| 行号越界 | 保留条目、只计数提示 | 模型可能数错行，保留便于人工核对；越界不等于无效 |
| 输出长度 | `MaxIssues = 8`、每条 ≤ 80 字，`max_tokens` 仍为 1024 | 降低长 JSON 被截断 → 解析失败 → 降级的概率；截断时降级路径兜底 |
| 样例 | 样例不指向 BadExample 的 4 个雷 | 避免给评测素材提示泄漏 |

**边界**：`ReviewIssue` 只有 Schema 四字段，不强制模型输出 `category`（六类审查项仅写在 Prompt 里，不校验归属）；解析器不是完整 JSON 解析器（不支持注释、单引号字符串、`NaN` 等非标准扩展）；`GetSortedIssues` 只排序不改原数据，W4-03 展示顺序由 UI 决定。

## 六、下一步

- W4-03：把缓存的 `_lastReviewResult` 展示成可点击的问题列表（按 `GetSortedIssues()` 排序、严重度着色、点击定位到脚本行 / 预览区高亮）。
- 提醒：`BadExample.cs` 的「雷 N」注释仍会随审查输入发给模型，**W4-04 正式评测前必须去掉**（去掉后 4 个雷仍保留在代码中，行号会变，需重新核对）。
