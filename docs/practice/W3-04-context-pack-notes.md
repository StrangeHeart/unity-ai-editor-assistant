# W3-04 上下文打包：实测记录与设计说明

> 日期：2026-12-25 ｜ 相关代码：`Assets/Editor/Core/ContextPacker.cs`、`Assets/Editor/UI/AIAssistantWindow.cs`
> 目标：选中 Project 里的 `.cs` 脚本后提问，模型回答能引用该脚本真实存在的类名 / 方法；超大文件被截断并有提示。

## 1. 实测数据（Unity 2026-12-25 16:55 前后）

### 1.1 附上选中脚本

选中 `Assets/Editor/UI/AIAssistantWindow.cs`，Console 日志：

```text
[AI 助手] 上下文打包：Assets/Editor/UI/AIAssistantWindow.cs；已截断，原文 21,297 字符，仅发送前 7,955 字符（13,342 字符未发送）；脚本约 3,978 tokens；System Prompt 未启用；整条请求估算约 4,007 tokens（含问题 58 字符），服务端 usage.prompt_tokens=2409。
```

| 项 | 值 | 说明 |
|---|---|---|
| 原文 | 21,297 字符 | 完整脚本 |
| 实际发送 | 7,955 字符 | 预算 8,000；在 8,000 内回退到最近的换行处（不切断一行代码），所以是 7,955 而不是刚好 8,000 |
| 未发送 | 13,342 字符 | 超出预算被截断，输出区与 Prompt 中均有提示 |
| 脚本 token 估算 | 3,978 | 按 `CharsPerToken = 2` 向上取整（7,955 / 2） |
| 整条请求估算 | 4,007 | 脚本 7,955 + 问题 58 = 8,013 字符 / 2 |
| 服务端 `usage.prompt_tokens` | 2,409 | 真实输入 token（本次 System Prompt 未启用） |
| 估算 / 实际 | ≈ 1.66 倍 | 实际约 3.33 字符 / token（代码 + 英文为主），2 字符/token 偏保守 |

**结论**：

- 截断按预期生效：超过 8,000 字符的文件只发送开头部分，并在 Prompt 头部与代码块末尾注明「已截断、剩余 N 字符未发送」，避免模型误以为看到了完整文件。
- 换行回退逻辑生效：7,955 说明截断点落在换行处。
- token 估算只是**偏保守的粗估**（代码/英文内容会高估约 1.6 倍；中文较多时更接近真实值），用于窗口预算提示足够，精度以服务端 `usage.prompt_tokens` 为准，不参与截断决策。

### 1.2 未附带脚本（关闭「附上选中脚本」开关）

```text
[AI 助手] 上下文打包：未附带脚本（未启用）；服务端 usage.prompt_tokens=25。
```

| 对比 | `usage.prompt_tokens` |
|---|---|
| 附上 `AIAssistantWindow.cs`（截断到 7,955 字符） | 2,409 |
| 未附带脚本（同一类短问题） | 25 |

**结论**：附带脚本后输入 token 从 25 涨到 2,409（约 96 倍），直观说明「把多少代码塞进上下文 = 花多少 token / 钱 + 多少延迟」，这就是需要预算上限与截断提示的原因。

> 备注：本次两次请求的 `System Prompt 未启用`（W3-03 对比时关了开关，`EditorPrefs` 记住了选择）。若要同时验收三节输出结构，请重新勾选「使用 System Prompt」；勾选后 System Prompt 本身是 643 个中文/符号字符，实测 2 字符/token 的估算对它反而偏低估，`usage.prompt_tokens` 会比估算略高，属预期。

## 2. 实现要点

| 环节 | 做法 | 原因 |
|---|---|---|
| 选中脚本解析 | `Selection.activeObject` → `AssetDatabase.GetAssetPath` → 校验不是文件夹、以 `.cs` 结尾 → 读盘 `File.ReadAllText(path, UTF8)` | 只支持 Project 里的 `.cs` 文件；场景对象 / 文件夹 / 其他资源给出可读原因，不阻塞发送 |
| 读盘时机 | 发送时 `SendAsync` 重新读一次；窗口状态提示用 `Selection.selectionChanged` 事件刷新缓存 | 窗口展示要实时，发送内容要拿磁盘最新版本（不复用可能过期的缓存） |
| 预算与截断 | 单文件 `MaxScriptChars = 8,000` 字符；超限截到上限内，尽量回退到最近换行（回退不越过预算的一半） | 防止一次塞太大导致贵、慢、抓不住重点；不切断一行代码；换行太靠前时不回退，防止内容被截得过短 |
| 拼接顺序 | user message = 说明 + `【选中脚本】路径（用量、截断信息）` + ```` ```csharp ```` 代码块 +（截断注释）+ `【问题】` | 脚本在前、问题在后；说明里明确要求引用脚本中真实存在的类名 / 方法名 / 字段名；截断信息同时给人和模型看 |
| token 估算 | `EstimateTokens(chars) = ceil(chars / 2)`（`CharsPerToken = 2`） | 纯逻辑、无依赖；窗口显示「整条请求估算约 N tokens」，回复里再显示服务端真实 `prompt_tokens` 对照 |
| 请求链路 | 只把拼好的字符串作为 `prompt` 传给现有 `LLMClient.SendChatStreamAsync`，不改客户端 | 流式、超时、重试、取消、System Prompt 全部复用；请求体在 Console 日志里可完整核对 |
| UI 提示 | 选中时蓝色提示（未截断）/ 黄色警告（已截断，写明只发前 N 字符、剩余 M 字符不发）；选不中时黄色提示原因且仍可发送；开关存 `EditorPrefs`，默认开，请求中禁用 | 状态与发送行为一致；切换开关不用点「发送」就能看到影响 |

## 3. 验证步骤（复现）

1. `Window/AI 助手`，确认「附上选中的 .cs 脚本」默认勾选（同时确认「使用 System Prompt」已勾选）。
2. Project 窗口选 `Assets/Editor/Core/SystemPrompt.cs`（< 8,000 字符）→ 蓝色提示，无截断。
3. 改选 `Assets/Editor/UI/AIAssistantWindow.cs`（> 8,000 字符）→ 黄色提示：只发送前 ~7,9xx 字符，剩余 N 字符不会发给模型。
4. 提问如「`FormatStoppedMessage` 返回什么文案？`GetPrimaryButtonState` 有哪几种状态？」→ 回答引用真实方法名与文案；输出区顶部有 `[上下文] 已附带脚本：…`；Console 有结构检查行与 `[AI 助手] 上下文打包：… usage.prompt_tokens=…`。
5. 取消勾选「附上选中脚本」→ 黄色提示消失；发送后 Console 为 `未附带脚本（未启用）`，`prompt_tokens` 明显变小。
6. 在 Project 选文件夹 / 非 `.cs` 资源，或在 Hierarchy 选场景对象 → 黄色提示未附带的原因；重开窗口开关状态保留。

## 4. 已知边界与后续

- **截断只保留文件开头**：超长文件后半部分的方法模型看不到；若它回答「未见某方法实现」，属于预期，可提示它或缩小文件。后续可升级为按方法 / 行号选段（`ContextPacker` 的 `Pack` / `BuildUserMessage` 已是纯函数，替换截断策略不影响 UI 与 `LLMClient`）。
- **只支持单个选中 `.cs` 文件**：多选、场景对象上的 `MonoBehaviour` 脚本、`TextAsset` 等暂不自动解析；选不中时会明确提示，不影响发送。
- **token 粗估口径**：2 字符/token 对代码/英文高估约 1.66 倍（实测），对中文略低估；若后续要做多文件预算分配，建议按「非 ASCII 字符 vs ASCII 字符」分开估算。
- **未做上下文裁剪/相关性筛选**：当前是「选中什么发什么 + 长度上限」，不是「自动找相关文件」；这属于后续 RAG / 多文件打包的范围。
