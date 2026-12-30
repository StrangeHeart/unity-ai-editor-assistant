# W5-01 自然语言生成 Editor 脚本（只生成不保存）记录

> 日期：2026-12-30 ｜ 对应代码：`2a4dd26` ｜ 任务：第 5 周 · W5-01「自然语言生成 Editor 脚本」

## 一、这一步要解决什么

前四周做完了「问答」和「代码审查」两个闭环，第 5 周起让助手**写工具**：用户用一句自然语言描述需求，模型生成一个可直接放进 `Assets/Editor/` 编译运行的 Unity Editor 工具脚本。W5-01 只做「生成 + 校验 + 显示 + 复制」这一半，**不写任何文件**（落盘、确认框与目录护栏留给 W5-02）：

1. 输入需求（如「批量给选中的物体加前缀」）→ 点操作栏「生成脚本」→ 用生成专用 Prompt 流式请求模型；
2. 模型只输出一个 ```csharp 代码块 → 解析器提取代码、识别类名、给出建议保存路径 `Assets/Editor/Generated/{类名}.cs`；
3. 程序化检查五项（含 using / `using UnityEngine;` / `using UnityEditor;` / `[MenuItem]` / 无占位符），在窗口逐条显示 `✓ / ✗`；
4. 窗口「脚本生成」区**完整显示全部代码**并支持「复制脚本」；解析失败或回复被截断时降级保留原始回复，不展示 / 复制半截脚本。

## 二、实现要点

### 1. 新增 `Assets/Editor/Core/ScriptGenerationPrompt.cs`（81 行）

生成任务专用的 System Prompt 与输出约定（与 `SystemPrompt` 的三节 Markdown、`ReviewPrompt` 的纯 JSON 数组都不同）：

| 成员 | 作用 |
|---|---|
| `GeneratedFolder = "Assets/Editor/Generated"` | 生成脚本的统一保存目录（相对项目根；W5-01 只显示路径，W5-02 才写入） |
| `CodeFence = "```csharp"` | 要求模型使用的代码围栏语言标记（只输出一个这种代码块） |
| `MaxTokens = 4096` | 生成请求的 `max_tokens`（默认 1024 对完整 Editor 工具脚本偏小，常会在代码中间截断） |
| `System`（1,076 字符） | 角色（资深 Unity 编辑器扩展工程师 / Unity 2022.3 LTS + C# 9 + .NET Standard 2.1）→ **硬约束**（只用真实 API，旧 API 用新写法；恰好一个 `public class`、类名 PascalCase 且与文件名一致；写全 using；至少一个 `[MenuItem("Tools/...")]`；不得 TODO / `NotImplementedException` / `...` 省略 / 占位注释；Editor-only；改场景物体 / 批量重命名 / 写文件前必须 `EditorUtility.DisplayDialog` 弹确认框并 `Undo.RegisterCompleteObjectUndo`（创建用 `Undo.RegisterCreatedObjectUndo`、销毁用 `Undo.DestroyObjectImmediate`），不能在 MenuItem 之外自动执行；不联网、不读写项目外路径、不碰密钥；关键逻辑写简短中文注释 + `Debug.Log` 摘要）→ **输出格式**（只输出一个 ```csharp 代码块，代码块外不写解释） |
| `BuildUserMessage(requirement)` | `请按下面的需求生成一个 Unity Editor 工具脚本。\n目标目录：Assets/Editor/Generated（类名将与文件名一致）\n需求：{去首尾空白}`；`null` 抛 `ArgumentNullException`，空白抛 `ArgumentException` |

> 为什么把安全底线写进 Prompt：生成的是**会改场景 / 批量重命名 / 写文件**的编辑器工具，模型容易直接改 `transform.name` 或 `File.WriteAllText`；Prompt 与 `AGENTS.md` 红线 3 对齐，先要求模型自己带确认框与 Undo，窗口检查清单只做静态提示，不代替 W5-02 的落盘确认。

### 2. 新增 `Assets/Editor/Core/GeneratedScriptResult.cs`（166 行）

一次生成的解析结果（只描述结果，不写文件）：

| 成员 | 作用 |
|---|---|
| `RawText` / `Code` / `ClassName` / `SavePath` | 模型原始回复（成功 / 失败都保留）；规范化后的完整 C# 代码（去首尾空白、统一 `\n`、去围栏）；识别出的类名；建议保存路径 |
| `LineCount` / `CharCount` | 代码行数与字符数（规范化后） |
| `HasUsing` / `HasUnityEngineUsing` / `HasUnityEditorUsing` / `HasMenuItem` / `HasPlaceholder` | 五项静态检查结果 |
| `PlaceholderHits` | 占位符命中明细（如 `TODO ×1`、`省略占位 ×2`） |
| `Error` / `IsSuccess` | 解析失败的中文原因；`Error` 为空即成功 |
| `PassesChecks` / `FailedCheckCount` | 五项是否全部通过 / 未通过项数（解析失败时为 0） |

### 3. 新增 `Assets/Editor/Core/GeneratedScriptParser.cs`（657 行）

纯字符串处理、不依赖 Unity API，是生成链路的「收卷」环节：

- **`Parse(reply, truncated = false)`**：
  - `truncated = true`（模型回复因 `max_tokens` 被截断，`finish_reason = "length"`）→ 直接失败：`模型回复达到 max_tokens 上限被截断（finish_reason = length），脚本不完整；请重试或把需求拆小`；
  - 提取代码：优先「csharp / cs / c# 且含 `class` 声明」的围栏块（复用 W3-05 的 `CodeBlockParser.ExtractCodeBlocks`），其次任意含 `class` 的围栏块，再次第一个非空代码块；没有围栏但整段含 `class` 时整段当代码；
  - 规范化 → 识别类名（优先第一个 `public class`，其次任意 `class`）→ `HasBalancedBraces` 检查大括号成对（忽略 `//`、`/* */` 注释、普通 / 逐字 / `$@` 字符串与字符字面量里的括号）→ 计算五项检查与占位符命中（`TODO`、`NotImplementedException`、注释里的 `...` / `…` / `省略` / `占位`）；
  - 失败原因分别给出：`模型没有返回可用的脚本内容`、`未在生成的代码中找到 class 声明（无法确定类名与保存路径）`、`生成的代码大括号不匹配，脚本不完整（可能回复被截断或输出中断）；请重试`；原始回复始终保留在 `RawText`。
- **`BuildSavePath(className)`**：`Assets/Editor/Generated/{类名}.cs`；类名为空或不是合法 C# 标识符（含空格、路径分隔符、`..` 等）返回空串，防路径越界。
- **纯函数文案**：`FormatChecklist`（五行 `✓ / ✗` 清单）、`FormatSummary`（类名 / 保存路径并注明「W5-02 起才写入，当前不保存」/ 行数 / 字符数 / 检查结论）、`FormatExistingFileNote`（同名文件提醒）、`FormatGenerateRequestLog`（需求字符数、生成 Prompt 字符数、user message 字符数与 token 粗估）、`FormatParseLog` / `FormatFallbackLog`（Console 日志）、`FormatOutputNotice`（输出区 `[生成结果]` / `[降级显示]` 摘要）、`FormatCopyScriptLog` / `FormatCopyStatus`（复制文案）、`FormatEmptyRequirementStatus` / `FormatEmptyRequirementLog`（输入为空提示）。
- `SaveFolder = ScriptGenerationPrompt.GeneratedFolder` 与 Prompt 保持同一目录口径。

### 4. `LLMResult.cs` / `LLMClient.cs`（截断修正）

- `LLMResult` 新增 `FinishReason` 属性（`stop` / `length` 等；失败时为空串），`Success(..., int attempts = 1, string finishReason = null)` 与 `WithAttempts` 同步保留。
- `LLMClient.SendChatStreamAsync` 新增可选参数 `int maxTokens = DefaultMaxTokens`（≤ 0 抛 `ArgumentOutOfRangeException`），请求体按传入值写 `max_tokens`，日志标注 `max_tokens=…`；流式与非流式成功结果都回填 `finish_reason`（`Choice` 加 `finish_reason` 字段），成功日志同时打印 `finish_reason=…`。
- 窗口把 `result.FinishReason == "length"` 作为 `truncated` 传给解析器：**截断按解析失败处理**，不再把半截代码当成功结果展示与复制。

### 5. `AIAssistantWindow.cs`（1560 → 1932 行）

- **操作栏**：「审查选中脚本」旁新增「生成脚本」按钮（`Width 78`），发送中禁用；`GenerateScript()` 不等待，主链路在 `GenerateScriptAsync()`。
- **生成主链路**：取输入框需求（空白只写状态行 + Warning，不发请求）→ `ResetGeneratedScriptState()` 清上一次结果 → 读配置（无效写状态行与输出区，不发请求）→ `BuildUserMessage` → `SendChatStreamAsync(..., ScriptGenerationPrompt.System, ScriptGenerationPrompt.MaxTokens)` 流式追加原始回复 → 成功后 `GeneratedScriptParser.Parse(result.Content, truncated)` 存入 `_lastGeneratedScript`，输出区追加 `[生成结果]` / `[降级显示]` 摘要与 `（tokens: …, finish_reason=…）`；取消 / 失败与普通发送一致（保留已输出内容、按钮恢复「发送」）。**不写任何文件**。
- **「脚本生成（W5-01）」区**（`DrawGenerateResultArea`，位于操作栏与审查结果区之间）五种状态：尚无结果（正在生成时提示「正在生成脚本…」）/ 解析失败（Warning HelpBox + 原始回复保留在输出区）/ 成功（HelpBox 摘要 + 同名提醒 + 五行检查清单 + 「复制脚本」按钮 + 状态行 + 代码预览）/ 复制后按钮 1.5 秒显示「已复制 ✓」。
- **代码预览逐行绘制**（修正显示不全）：等宽 `codeStyle` 下按行 `GUILayout.Label`，每行高度由 IMGUI 按实际可用宽度自动计算；外层默认样式 `ScrollView` 高度按 `EstimateCodePreviewHeight` 估算后 `Clamp(140, max(300, 窗高 × 0.55))`，内容多时可滚动查看全部代码，底部标注「共 N 行：上方预览区已完整绘制全部代码（可滚动查看），点「复制脚本」得到同样完整的代码。」Tab 只按 4 空格显示，复制仍是原文 `Code`（不含围栏）。输出区代码块同样改为逐行绘制。
- **`CopyGeneratedScript()`**：`systemCopyBuffer = _lastGeneratedScript.Code`，置 `_copiedGeneratedScript` / 1.5 秒计时，写状态行与 Console 日志，`Repaint()`；`OnEditorUpdate` 到期清理并重绘。
- **`HasExistingGeneratedFile(savePath)`**：只读检查项目根目录下该路径是否已存在同名脚本（异常按不存在），存在时 HelpBox 追加「W5-02 保存时会提示覆盖」提醒。
- **新增字段**：`_lastGeneratedScript`、`_isGenerating`、`_generatedCodeScroll`、`_lastGenerateStatus`、`_copiedGeneratedScript`、`_copiedGeneratedFlashUntil`；`ResetGeneratedScriptState()` 供新一次生成与「清空」复用；`minSize` 440×580 → **440×640**。
- 请求日志：`[生成] 使用脚本生成 System Prompt（1,076 字符），max_tokens=4096（避免完整脚本被截断）；要求只输出一个 ```csharp 代码块…；建议保存目录 Assets/Editor/Generated（W5-01 只显示不保存）。`

### 6. 测试（280 → 339）

| 文件 | 用例数 | 覆盖 |
|---|---|---|
| `ScriptGenerationPromptTests.cs`（新） | 12 | `System` 角色 / 单文件单类 / using / `[MenuItem]` / 无占位符 / 确认框与 Undo / 真实 API 与不联网不碰密钥 / 只输出一个 csharp 代码块；`GeneratedFolder` 与 `CodeFence`；`BuildUserMessage` 内容、trim、`null` 与空白异常；`MaxTokens` 大于默认值 |
| `GeneratedScriptParserTests.cs`（新） | 47 | 正常围栏脚本提取类名 / 保存路径 / 五项检查；`csharp` / `cs` / `c#` 别名；裸代码；多代码块优先 csharp 且含 class；CRLF 与空行；带修饰符 / 基类 / 非 public / 泛型类名；空输入 / 空代码块 / 无 class / 围栏内无 class 各自失败原因；缺 `UnityEditor` / 缺 `[MenuItem]` / 无 using 的失败项数；TODO / `NotImplementedException` / 省略注释 / 占位注释 / 多处占位明细；`BuildSavePath` 合法与非法类名；清单 / 摘要 / 同名提醒 / 请求日志 / 解析日志 / 降级日志 / 输出区提示 / 复制文案 / 空需求文案；**截断（`truncated=true`）返回失败并保留 `RawText`**；**大括号不配对判失败**；字符串 / 字符 / 注释里的括号不误判；`HasBalancedBraces` 负深度 |

测试总数：**280 → 339**。

### 7. `.gitignore`

追加 `/Assets/Editor/Generated/` 与 `/Assets/Editor/Generated.meta`：生成脚本由 W5-02 起写入此处，属于本机产出，不入库。

## 三、真实接口试跑（2026-12-30，`deepseek-chat`，System 1,076 字符，`max_tokens=4096`）

| # | 需求 | 类名 | 行数 / 字符 | completion_tokens | finish_reason | 五项检查 | 离线编译生成脚本 |
|---|---|---|---|---|---|---|---|
| 1 | 批量重命名：给当前场景中所有名字以 Cube 开头的物体加上 Prop_ 前缀（改名前弹确认框，并用 Undo 支持撤销） | `BatchRenameTool` | 89 行 / 2,898 字符 | 631 | stop | 全部通过 | 0 error / 0 warning |
| 2 | 创建常用文件夹：在 Assets 下创建 Art、Scripts、Scenes、Prefabs 四个文件夹，已存在则跳过 | `CreateCommonFoldersTool` | 88 行 / 3,121 字符 | 675 | stop | 全部通过 | 0 error / 0 warning |
| 3 | 检查缺失 Script：找出当前场景中所有挂载了 Missing Script（缺失脚本）的物体，在 Console 里列出名称 | `MissingScriptScanner` | 113 行 / 3,936 字符 | 840 | stop | 全部通过 | 0 error / 0 warning |

**截断实测**：用一个综合长需求（缺失脚本扫描 + 确认框 + Undo 移除 + 导出 Markdown + 批量重命名 + 统计）对比 `max_tokens`：

- `max_tokens=1024`：回复在代码中间停住（`finish_reason=length`），解析器按失败处理并提示「达到 max_tokens 上限被截断…请重试或把需求拆小」，不展示 / 复制半截脚本；
- `max_tokens=4096`（`ScriptGenerationPrompt.MaxTokens`）：同一需求完整输出 371 行，`finish_reason=stop`，全部检查通过。

## 四、离线校验

- 离线编译预检（`.scratch/w2-02-compilecheck/Check.csproj`：netstandard2.1 / C# 9，引用全部 `Assets/Editor` 与 `Assets/Tests/Editor` + Unity 2022.3 DLL）：**0 error / 0 warning**。
- `.scratch/w5-01-verify` 控制台程序直接调用 `ScriptGenerationPrompt` 与 `GeneratedScriptParser`：**85 项断言全部通过**（提取 / 类名 / 保存路径 / 五项检查 / 占位符 / 截断与大括号 / 全部文案）。
- 生成脚本本身用 Unity 2022.3 DLL 离线编译（`.scratch/w5-01-gen-trial/CompileGenerated.csproj`）：三份试跑脚本均 0 error / 0 warning。

## 五、验收步骤与结果（2026-12-30，九思在 Unity 中验证通过）

1. Unity 重新导入后 Console **0 error / 0 warning**；Test Runner → EditMode → Run All：**339 passed**。
2. 关掉 Clash 系统代理，打开 `Window/AI 助手`，输入框写需求（如「批量给选中的物体加前缀」）→ 点操作栏「生成脚本」，输出区实时流式显示原始回复。
3. 结束后「脚本生成（W5-01）」区显示类名、保存路径（注明「W5-02 起才写入，当前不保存」）、行数 / 字符数、五行 `✓` 检查清单与完整代码预览（可滚动查看末尾）；Console 输出 `[AI 助手] 生成结果：解析成功，类名 …；保存路径 Assets/Editor/Generated/….cs（仅显示，未保存）；N 行 / M 字符；检查全部通过；原始回复 K 字符。`。
4. 点「复制脚本」→ 按钮 1.5 秒「已复制 ✓」，粘贴到新建 `.cs` 文件可编译运行；状态行与 Console 给出类名与字符数。
5. 长需求生成时显示区**不再截断**，复制出的代码与预览完全一致；输入框为空点「生成脚本」只提示不发请求；解析失败 / 截断时 HelpBox 显示失败原因、原始回复保留在输出区；「清空」或新一次生成清掉旧结果与复制提示；`Assets/Editor/Generated/` 下不会被写入任何文件。

## 六、设计取舍与边界

| 事项 | 取舍 | 原因 |
|---|---|---|
| 只生成不保存 | 结果显示保存路径与同名提醒，但不写文件 | 任务边界（落盘 / 覆盖确认 / 目录护栏是 W5-02）；避免模型代码未经确认进入工程触发编译错误 |
| 专用 Prompt | 单独的 `ScriptGenerationPrompt`，不复用 `SystemPrompt` / `ReviewPrompt` | 三个任务的输出契约完全不同（三节 Markdown / 纯 JSON / 单文件 C#） |
| `max_tokens=4096` | 单独常量，仅生成请求传入；其他请求仍用默认 1024 | 完整 Editor 工具脚本常见 600~900 tokens，稍复杂就超过 1024；不影响问答与审查的既有基线 |
| 截断判定 | `finish_reason=length` 优先，另加大括号配平兜底 | 服务端不一定总能给出 `length`（如输出中断），配平检查能兜住「没有结尾 `}`」的半截代码 |
| 静态检查不编译 | 只做五项字符串检查，编译由 Unity 导入验收 | 编辑器内无法安全地即时编译任意生成代码；检查项只提示人工审核，不与编译等价 |
| 代码预览逐行绘制 | 每行一个等宽 `Label`，高度由 IMGUI 计算；滚动区高度随窗口自适应 | 整段文字 + 固定估算高度在窄窗口 / 中文折行时会低估高度导致末尾被裁且滚不到 |
| 降级保留原文 | 解析失败 / 截断时 `RawText` 仍在输出区完整显示 | 不丢内容，用户可手动检查或重试 |

**边界**：W5-01 不校验生成代码能否编译（需 W5-02 落盘后由 Unity 导入验证）；类名与保存路径只做格式校验（防止路径越界），不检查是否与项目中已有类重名（窗口仅给同名文件提醒）；`Assets/Editor/Generated/` 已加入 `.gitignore`，即便手工把生成脚本放进去也不会入库；`HasBalancedBraces` 只处理括号配平，不替代完整语法检查。

## 七、下一步

- W5-02：保存确认与目录护栏——把生成的脚本写入 `Assets/Editor/Generated/<类名>.cs`：保存前弹确认框、写盘前做目录护栏（只允许 `Assets/Editor/Generated/` 内、`.cs` 后缀、合法类名）、同名文件覆盖确认、写入后 `AssetDatabase.Refresh()` 并提示编译结果；继续遵守「生成脚本不自动执行」红线。
