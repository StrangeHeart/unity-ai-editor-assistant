# Unity 编辑器 AI 助手（unity-ai-editor-assistant）

> **在 Unity 编辑器里，用自然语言完成「审代码 → 写 Editor 脚本 → 改场景」的本地 AI 助手。**
> 模型只负责提议，动作在本地执行：改场景先弹确认框、每次工具调用一个 Undo 组、失败自动回滚；每次请求的 token、耗时与费用估算在窗口底部可见。

`Unity 2022.3.17f1c1` · `C# · Editor-only（Assembly-CSharp-Editor）` · `OpenAI 兼容接口（默认 DeepSeek）` · `556 个 EditMode 测试` · `v1.0（2027-01-01）` · `MIT`

## 30 秒看懂

| | |
|---|---|
| **它是什么** | 一个 Unity 编辑器窗口（菜单 `Window/AI 助手`）：接上任意 OpenAI 兼容接口（默认 DeepSeek），在编辑器里对话提问、审查选中脚本、生成 Editor 工具脚本、用自然语言操作场景，并记录每次请求的用量与费用。 |
| **给谁用** | Unity 编辑器开发 / 工具开发的学习者；想给 Editor 加 AI 能力、但**不放心让模型直接乱改工程**的团队。 |
| **解决什么问题** | 网页版聊天看得到代码却碰不到编辑器；全自动 Agent 能改工程却不敢放手。这个项目把模型放进编辑器，并给它套上**四道闸门**，让「AI 能动手」和「工程安全」同时成立。 |

**四道闸门**

1. **只读先审** —— 选中 `.cs` → 带行号全文审查 → 结构化问题卡片（高 / 中 / 低，可点击定位到行）→ 导出 Markdown 报告。不改任何文件。
2. **生成但不乱写** —— 自然语言需求 → 生成单个 `public class` 的 Editor 脚本（含 `using` 与 `[MenuItem]`）→ 五项静态检查 + 逐行预览；只允许保存到 `Assets/Editor/Generated/{类名}.cs`，保存前必弹确认，**不自动执行**。
3. **改场景先确认** —— 模型只返回 `tool_calls`（工具名 + 参数），本地弹确认框后才执行；每次调用一个 Undo 组，`Ctrl+Z` 一次撤一个；找不到对象 / 参数非法只报错不改场景，失败 / 异常自动回滚且不留空撤销记录。
4. **用量透明** —— 每次请求（对话 / 审查 / 生成脚本 / 工具选择 / AI 操作的每轮与总结轮）都记录模型、输入 / 输出 token（优先服务端 `usage`，缺失按字符粗估并标注）、耗时、尝试次数与费用估算；窗口底部固定显示，明细追加到 `Logs/ai-assistant-requests.jsonl`（**不含 API Key / 请求头**）。

**用数字说话（均可复现）**

| 指标 | 结果 | 依据 |
|---|---|---|
| EditMode 测试 | **556 / 556 通过**（离线编译 0 warning / 0 error） | Unity Test Runner → EditMode → Run All |
| 代码审查评测（`BadExample.cs`，26 行 / 4 个埋雷） | 5 轮**每轮 4/4 检出**、行号 **20/20 精确**、**误报 0**、解析降级 0 | `docs/practice/W4-04-eval-record.md` |
| 生成 Editor 脚本（3 个真实需求） | 五项检查全通过，离线编译 **0 error / 0 warning** | `docs/practice/W5-01-gen-script-notes.md` |
| 自然语言操作场景（5 条真实指令，含模糊指令与错误对象） | **5 / 5** 符合预期（模糊指令直接追问，错误对象如实报错且场景不变） | `docs/practice/W5-05-e2e-failure-notes.md` |

## 发布版本

- **v1.0**（2027-01-01，首个公开版本）：[GitHub Release v1.0](https://github.com/StrangeHeart/unity-ai-editor-assistant/releases/tag/v1.0) · [Release Notes 源稿](docs/release/v1.0.md) · [MIT 许可证](LICENSE) · 556 个 EditMode 测试
- 仓库已公开：<https://github.com/StrangeHeart/unity-ai-editor-assistant>；demo 视频暂未录制，需要时按 [`docs/demo/README.md`](docs/demo/README.md) 补录

## 技术文章

- 掘金：《模型只提议，程序做动作：我在 Unity 编辑器里给 AI 装了四道闸门》 → <https://juejin.cn/post/7725440102507905051>（2027-01-01 发布，作者 九思152）
- 本地源稿：[`docs/articles/w6-04-technical-article.md`](docs/articles/w6-04-technical-article.md)；发布指南：[`docs/articles/w6-04-publish-guide.md`](docs/articles/w6-04-publish-guide.md)

## 界面截图

> 以下为 Unity 2022.3.17f1c1 实机截图（Windows）；截图里不出现任何 API Key。

![主窗口：审查结果 + 底部请求用量](docs/images/01-main-window.png)

*① 主窗口：顶部状态条（就绪 / 当前参数）+ 审查结果卡片（可点击定位）+ 底部「请求用量与费用估算」。*

| | |
|---|---|
| ![确认执行 AI 操作](docs/images/02-tool-confirm.png) | ![执行结果与完成状态](docs/images/03-tool-summary.png) |
| ② 模型提出工具调用，执行前弹确认框：工具名 + 参数 +「执行后会修改当前场景，可用 Ctrl+Z 撤销」 | ③ 确认后执行：Hierarchy 里名字与 Static 真的改了，输出区给出两次 `set_property` 的执行结果与「AI 操作完成：共 3 轮模型请求，执行 3 个工具调用（可 Ctrl+Z 撤销）」，底部状态行同步显示 |

![脚本生成区](docs/images/04-generate-script.png)

*④ 脚本生成区：类名 / 保存路径 / 五项检查 ✓ / 完整代码预览 /「复制脚本」「保存到 Assets/Editor/Generated」。*

## 功能列表

| # | 功能 | 你能做什么 | 入口 | 状态 |
|---|---|---|---|---|
| 1 | 对话提问 | 输入问题 → 流式逐字显示回复 → 结束显示 token 用量；失败有中文原因与退避重试；请求可随时停止并保留已输出内容 | 窗口 `Window/AI 助手`「发送 / 停止」 | ✅ W1 ~ W3 |
| 2 | System Prompt 与固定输出结构 | 默认带固定三节输出（`## 结论` → `## 代码` → `## 注意事项`），窗口开关可对比有无 System Prompt | 窗口开关「使用 System Prompt」 | ✅ W3-03 |
| 3 | 上下文打包 | 附上 Project 选中的 `.cs` 脚本（8,000 字符预算截断 + token 估算 + 截断提示） | 窗口开关「附上选中的 .cs 脚本」 | ✅ W3-04 |
| 4 | 代码块渲染与一键复制 | 回复里的 ``` 代码块带标题栏与「复制代码」（只复制正文，不含围栏） | 输出区代码块 | ✅ W3-05 |
| 5 | 代码审查 | 选中 `.cs` → 带行号审查输入 → 结构化问题清单（高 / 中 / 低、可点击定位到行、单条 / 全部复制）→ 导出 Markdown 报告（`review-report.md`）；解析失败降级纯文本并保留原回复 | 按钮「审查选中脚本」/ 菜单 `Tools/AI 助手/审查选中脚本` | ✅ W4-01 ~ W4-05 |
| 6 | 生成 Editor 脚本 | 自然语言描述需求 → 生成完整可编译的 Editor 脚本（单个 `public class` + using + `[MenuItem]`）→ 五项静态检查 + 逐行完整预览 + 复制；`finish_reason=length` / 大括号不配平按失败处理（不展示 / 不复制半截脚本） | 按钮「生成脚本」 | ✅ W5-01 |
| 7 | 生成脚本保存与护栏 | 只允许保存到 `Assets/Editor/Generated/{类名}.cs`；保存前必弹确认（同名提示覆盖不可撤销）；保存后 `AssetDatabase.Refresh()` 刷新编译，**不自动执行** | 按钮「保存到 Assets/Editor/Generated」 | ✅ W5-02 |
| 8 | Tool Calling 工具选择 | 4 个编辑器工具（`create_object` / `rename_objects` / `set_property` / `add_component`）的中文 Schema 与仓库根 `tools.json`；只展示模型选了哪个工具与参数，不改场景 | 按钮「测试工具选择」 | ✅ W5-03 |
| 9 | 自然语言操作场景（确认后执行） | 一句话让 AI 用工具改场景：每轮先弹确认框（工具名 + 参数）→ 本地执行 → 结果回传模型 → 继续或总结（最多 3 轮）；每次工具调用一个 Undo 组，Ctrl+Z 一次撤销；状态行写明成功 / 失败个数 | 按钮「执行 AI 操作」 | ✅ W5-04 / W5-05 |
| 10 | 失败护栏 | 模糊指令不猜、不调工具、直接追问；找不到物体 / 组件 / 预制体 / 标签或参数非法只报错不改场景；失败 / 异常自动回滚本次 Undo 组且不留空撤销记录 | 自动生效 | ✅ W5-05 |
| 11 | 配置与 Key 安全 | Key 三级优先（环境变量 / 设置页临时 Key 仅内存 / 仓库外本地配置），界面只显示掩码；`baseUrl` / `model` 可配置 | 菜单 `Window/AI 助手设置` | ✅ W2 |
| 12 | 测试与质量 | 556 个 EditMode 测试（请求体精确 JSON、SSE、解析容错、目录护栏、工具校验、真实执行器与 Undo、请求用量与费用估算等）；代码审查评测基线：4 雷 5 轮全部检出、行号 100% 精确、误报 0 | Unity Test Runner → EditMode → Run All | ✅ W2 ~ W6 |
| 13 | 请求参数与状态提示 | 设置页可改温度（0~2）/ 最大 token（64~8192）/ 超时（1~300 秒），应用后**无需重启即生效**；窗口顶部显示「就绪 / 请求中…（操作）/ 出错：原因」与当前参数摘要；请求日志第一行直接列出生效参数 | 菜单 `Window/AI 助手设置`「请求参数」区；窗口顶部状态条 | ✅ W6-01 |
| 14 | 请求用量与费用估算 | 每次请求结束记录模型 / 输入·输出 token（优先服务端 `usage`，缺失按字符粗估并标注）/ 耗时（含重试）/ 尝试次数 / 费用估算（DeepSeek 公开价目，仅供参考）；窗口底部固定显示最近一次请求的用量与费用，Console 同步打印；明细以 JSON Lines 追加到 `Logs/ai-assistant-requests.jsonl`（**不含 API Key / 请求头**） | 窗口底部「请求用量与费用估算」区；`Logs/ai-assistant-requests.jsonl` | ✅ W6-02 |

## 架构图

```mermaid
flowchart LR
  subgraph UI["窗口层（EditorWindow）"]
    W["AIAssistantWindow<br/>输入框 · 审查结果 · 脚本生成<br/>工具调用 · 输出区 · 底部用量"]
    S["AIAssistantSettingsWindow<br/>连接参数 · 请求参数 · Key 操作"]
  end

  subgraph CORE["核心层（Core，纯逻辑可离线测）"]
    CFG["LLMConfig<br/>Key 三级优先 · 掩码"]
    RS["LLMRequestSettings<br/>温度 · 最大 token · 超时"]
    CLIENT["LLMClient<br/>请求体 · SSE · 重试 · 耗时"]
    PROMPT["Prompt 与解析<br/>SystemPrompt · ContextPacker<br/>审查 / 生成 / 工具 Prompt 与解析器"]
    TOOLS["工具执行<br/>ToolInvocation 参数校验<br/>ToolExecutor（唯一改场景入口）"]
    USAGE["请求用量<br/>RequestUsageRecord · RequestCostEstimator<br/>RequestUsageLog · RequestUsageWriter"]
  end

  subgraph STORE["本地存储"]
    CFGFILE[("%APPDATA%/UnityAiAssistant<br/>ai-assistant.json（仓库外）")]
    LOGFILE[("Logs/ai-assistant-requests.jsonl<br/>已 gitignore · 不含 Key")]
    GEN[("Assets/Editor/Generated/类名.cs<br/>确认后写入 · 不自动执行")]
    PREF[("EditorPrefs<br/>请求参数 · 配置路径")]
  end

  API(("LLM API<br/>OpenAI 兼容 /chat/completions"))
  SCENE[("Unity 场景 / 选中脚本")]

  W --> RS
  W --> CFG
  S --> CFG
  S --> RS
  RS -->|"CreateClient 快照"| CLIENT
  W --> PROMPT
  PROMPT --> CLIENT
  CLIENT -->|"HTTPS / SSE"| API
  W -->|"用户确认后"| TOOLS
  TOOLS -->|"Undo 组 / 失败回滚"| SCENE
  W -->|"保存确认后"| GEN
  W --> USAGE
  CLIENT -->|"DurationMilliseconds"| USAGE
  USAGE --> LOGFILE
  CFG --> CFGFILE
  RS --> PREF
```

**一次「执行 AI 操作」怎么走**：输入自然语言 → `ToolAgentPrompt` + `ToolConversation` 拼多轮 messages（带 4 个工具的 Schema）→ `LLMClient.SendChatWithMessagesAsync`（非流式）→ 模型只返回 `tool_calls` → `ToolInvocation` 校验参数 → **弹确认框** → `ToolExecutor` 在本地执行（每次调用一个 Undo 组，`create_object` / `rename_objects` / `set_property` / `add_component`）→ 结果作为 `tool` 消息回传 → 模型继续调用或输出中文总结（最多 3 轮，到上限强制不带 tools 总结）；全程每次请求结束后 `RecordRequestUsage` 更新窗口底部用量并追加 JSONL。

**分层约束**（详见 [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md)）：

- `Core` 不依赖 `UI`，纯逻辑优先写成可离线单测的静态方法；`UI` 不解析 JSON、不直接改场景。
- **唯一改场景入口** `ToolExecutor`：必须经确认框、每个调用独立 Undo 组、失败 / 异常回滚。
- **唯一写用量日志入口** `RequestUsageWriter`：只写统计字段，结构上不持有 Key。
- 仅 Editor 程序集（`Assets/Editor/` → `Assembly-CSharp-Editor`），不会进入 Player 构建。

## 三步安装与配置

### 第 1 步：拿到工程

```bash
git clone https://github.com/StrangeHeart/unity-ai-editor-assistant.git
```

Unity Hub → **Add** → 选择该目录 → 用 **Unity 2022.3.17f1c1** 打开（首次导入约 1–2 分钟）。
> 如果首次打开时因网络无法解析 `Packages/manifest.json` 里的 Cursor IDE 包（`com.boxqkrtm.ide.cursor`），删掉那一行即可——它只影响用 Cursor 打开脚本，不影响任何功能。
> 想直接放进自己的工程：把 `Assets/Editor/Core` 与 `Assets/Editor/UI` 两个目录拷进任意 Unity 2022.3 工程即可（只依赖 `UnityEditor` / `UnityEngine`）。

### 第 2 步：配置模型与 Key

打开菜单 `Window/AI 助手设置`：

- **连接参数**：`baseUrl` 默认 `https://api.deepseek.com`，`model` 默认 `deepseek-chat`；换其他 OpenAI 兼容服务只改这两项。
- **API Key**（三种方式，优先级从高到低）：
  1. 环境变量 `DEEPSEEK_API_KEY`（本机自用推荐）；
  2. 设置页输入后点「**临时使用（仅本次会话）**」——只存内存，不写磁盘，脚本重编译后失效；
  3. 设置页输入后点「**保存到本地配置（仓库外）**」——写入 `%APPDATA%\UnityAiAssistant\ai-assistant.json`，不在仓库内、不会被提交。
- 界面只显示掩码（`****` + 后 4 位）；配置文件的字段如下（`apiKey` 换成你自己的，**不要提交到 Git**）：

```json
{
  "provider": "deepseek",
  "baseUrl": "https://api.deepseek.com",
  "model": "deepseek-chat",
  "apiKey": "<你的 API Key>"
}
```

- **请求参数**（可选）：温度 0~2（默认 1.0）、最大 token 64~8192（默认 1024）、超时 1~300 秒（默认 30）；点「应用请求参数」后**无需重启，下一次请求立即生效**。

### 第 3 步：打开窗口开始用

菜单 `Window/AI 助手` → 顶部状态条显示「就绪 · 温度 … · 最大 … tokens · 超时 …s」→ 在输入框提问，或选中脚本后点「审查选中脚本」/「生成脚本」/「执行 AI 操作」。
想确认环境没问题：`Window → General → Test Runner → EditMode → Run All` 应为 **556 passed**（不需要 Key）。

> 常见问题：开着系统代理时 Unity 请求模型可能报「HTTPS 证书校验失败（Unable to complete SSL connection）」——关掉系统代理 / Clash，让 `api.deepseek.com` 直连即可。

## 使用示例

### 示例 1 · 代码审查：4 个埋雷全部命中

选中 `Assets/Scripts/Test/BadExample.cs`（26 行，内置命名 / 空引用 / 每帧 `new List` / 每帧 `GetComponent` 4 个典型问题）→ 点「审查选中脚本」→ 审查结果区按严重度列出卡片（点卡片或「定位」跳到对应行）→「导出报告 (.md)」写出 `review-report.md`。
实测 5 轮：每轮 4/4 检出、行号 20/20 精确、误报 0、解析降级 0。

### 示例 2 · 生成 Editor 脚本：从一句话到可编译脚本

输入「写一个批量给选中物体加前缀的编辑器工具」→ 点「生成脚本」→「脚本生成」区给出类名、保存路径（`Assets/Editor/Generated/{类名}.cs`）、五项检查 ✓ 与逐行完整代码 → 点「保存到 Assets/Editor/Generated」→ 确认后落盘并 `AssetDatabase.Refresh()`，**不自动执行**。
真实试跑：`BatchRenameTool`（89 行）、`CreateCommonFoldersTool`（88 行）、`MissingScriptScanner`（113 行）均五项检查通过、离线编译 0 error / 0 warning。

### 示例 3 · 自然语言改场景：确认后执行，可 Ctrl+Z

场景里放 `Cube`、`Cube (1)`、`Sphere`，输入「给所有 Cube 加 Prop_ 前缀并标记 static」→ 点「执行 AI 操作」：

1. 第 1 轮确认框：`rename_objects {"keyword":"Cube","prefix":"Prop_"}` → 点「执行」→ `Cube` → `Prop_Cube`、`Cube (1)` → `Prop_Cube (1)`；
2. 第 2 轮确认框：`set_property`（`static = true`）→ 点「执行」→ Static 勾选；
3. 模型输出 `[AI 总结]`，状态行「AI 操作完成：共 3 轮模型请求，执行 3 个工具调用（可 Ctrl+Z 撤销）」；
4. 按 `Ctrl+Z` 还原——每次工具调用是一个独立 Undo 组。

护栏实例：输入「把 Wall 的 static 设为 true」（场景里没有 `Wall`）→ 执行返回 `✗ 当前场景中找不到名为「Wall」的物体（未做任何修改）` → 模型如实说明失败，状态行「成功 0 个，失败 1 个，失败调用未修改场景」，场景不变。输入「把场景整理一下」（模糊指令）→ 模型不调用工具、直接请你补充明确信息。

### 示例 4 · 请求用量与费用：窗口底部 + JSONL 日志

每次请求结束后，窗口底部固定显示（数值为示例）：

```text
最近一次请求：对话 · 模型 deepseek-chat · 耗时 1.23s · 输入 1,422 / 输出 286 / 合计 1,708 tokens（服务端 usage） · 费用约 ¥0.0051
请求明细追加到 Logs/ai-assistant-requests.jsonl（不记录 API Key / 请求头）。
```

Console 同步打印 `[AI 助手] 请求用量：…；已追加到请求日志 <项目根>\Logs\ai-assistant-requests.jsonl`。文件每行一条 JSON（示例）：

```json
{"time":"2027-01-01 19:10:00","scenario":"对话","model":"deepseek-chat","promptTokens":1422,"completionTokens":286,"totalTokens":1708,"tokensEstimated":false,"durationMs":1230,"attempts":1,"success":true,"errorKind":"","costCny":0.005132}
```

费用按 DeepSeek 公开价目估算（`deepseek-chat` 输入 2 / 输出 8 元每百万 token，`deepseek-reasoner` 4 / 16，未知模型按默认价并标「默认单价」）——**是估算不是账单**；服务端没返回 `usage` 时 token 标「按字符粗估」（2 字符 / token）。

## 测试与质量

- **556 个 EditMode 测试**（`Assets/Tests/Editor/`）：请求体逐字节 JSON 断言、SSE 断行与 `[DONE]` 解析、错误分类与退避重试、Key 三级优先与掩码、审查解析 / 行号定位 / 报告转义、生成脚本五项检查与目录护栏、4 个工具 Schema 与 `tools.json` 逐字符比对、参数校验、真实 `ToolExecutor` 的改名 / 属性 / 组件 / 创建与 Undo 撤销、请求用量 / 费用估算 / 日志落盘（断言 JSON 行不含 `key` / `authorization` / `bearer`）。
- **真实接口试跑**：代码审查 5 轮 × 4/4；生成脚本 3 个需求；工具选择两轮 5/5；端到端 5 条自然语言指令 5/5。
- **无头 Unity**：`-batchmode -runTests -testPlatform EditMode` 全量 556/556 通过。
- 细节与踩坑见 [`docs/practice/`](docs/practice/)，架构与调用流程见 [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md)。

## 已知限制

- **平台**：只在 Windows + Unity 2022.3.17f1c1 上验证过；其他 Unity 版本 / macOS 未测试。
- **接口**：只支持 OpenAI 风格的 `/chat/completions`（默认 DeepSeek）；流式只用于对话 / 审查 / 生成脚本，工具选择与执行是非流式；其他厂商的工具调用字段兼容性未验证。
- **工具集**：目前 4 个（`create_object` / `rename_objects` / `set_property` / `add_component`），顺序执行、不支持并行调用；不支持删除物体、复杂预制体实例化；每个任务最多 3 轮工具调用。
- **生成脚本**：只保存到 `Assets/Editor/Generated/`，不自动执行；编译是否通过靠 Unity 刷新后看 Console；只生成 Editor 脚本，不生成运行时脚本。
- **代码审查**：评测基线只覆盖 26 行小文件与单个模型（`deepseek-chat`）；审查输入超过 8,000 字符只提示不截断，可能受模型上下文限制；审查项固定为六类，其他维度不保证。
- **上下文打包**：超过 8,000 字符只保留开头并提示，不会自动分段。
- **会话**：单窗口单会话，关窗即清空对话（请求日志与生成文件保留）。
- **费用**：估算值仅供参考、不是账单；单价为代码内常量，缓存命中折扣 / 代理加价不体现。
- **网络**：不内置代理；系统代理拦截 HTTPS 时可能报证书校验失败。
- **语言**：界面与 Prompt 均为中文。

## Roadmap

| 版本 / 时间 | 内容 | 状态 |
|---|---|---|
| v1.0（第 6 周 · 作品化） | 设置页请求参数与窗口状态条（W6-01） | ✅ |
| | 请求用量、费用估算与请求日志（W6-02） | ✅ |
| | 项目叙事 README、截图与架构图（W6-03） | ✅ |
| | 发布一篇技术文章（W6-04，掘金：[链接](https://juejin.cn/post/7725440102507905051)） | ✅ |
| | GitHub Release v1.0 与发布材料（W6-05；[GitHub Release](https://github.com/StrangeHeart/unity-ai-editor-assistant/releases/tag/v1.0) · [Release Notes](docs/release/v1.0.md)，demo 视频按需补录） | ✅ 2027-01-01 |
| | 第 6 周复盘与发布数据、第 7 周决定（W6-06；[week6.md](docs/weekly/week6.md)） | ✅ 2027-01-01 |
| 第 7 周（加分作品） | AI NPC 对话 Demo（2027-01-01 确认按原计划进行；作品集页 + STAR 面试话术） | 计划中 |
| v1.x | 更多编辑器工具与参数类型；工具开关 / 风险分级（只读 / 需确认）；场景快照与一键回滚；用量按天 / 按项目汇总与预算告警；可配置的模型单价表 | 计划中 |

## 项目文档导航

| 文档 | 内容 |
|---|---|
| [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) | 从建项到当前的改动时间线、调用流程、每个脚本的职责与维护约定（改代码前先看） |
| [`docs/practice/`](docs/practice/) | 每个任务的实现记录与实测数据（评测、试跑、踩坑） |
| [`docs/weekly/`](docs/weekly/) | 第 1 ~ 6 周周复盘（[week6.md](docs/weekly/week6.md) 含第 6 周发布数据与第 7 周决定） |
| [`docs/demo/README.md`](docs/demo/README.md) | demo v1 旁白 / 分镜 / 录制清单（视频 12-31 决定暂时跳过，W6-05 复核仍不录，需要时按清单补录） |
| [`docs/images/`](docs/images/) | README 截图与截图说明（[`docs/images/README.md`](docs/images/README.md)） |
| [`docs/articles/`](docs/articles/) | W6-04 技术文章：源稿 [`w6-04-technical-article.md`](docs/articles/w6-04-technical-article.md)（掘金：[链接](https://juejin.cn/post/7725440102507905051)）与发布指南 [`w6-04-publish-guide.md`](docs/articles/w6-04-publish-guide.md) |
| [`docs/release/v1.0.md`](docs/release/v1.0.md) | v1.0 Release Notes 源稿（同步用于 GitHub Release 正文） |
| [`tools.json`](tools.json) | 4 个编辑器工具的 JSON Schema 导出（与 `EditorToolDefinitions` 逐字符比对） |
| [`AGENTS.md`](AGENTS.md) | 项目约定 v1.6：环境、命名、红线、验收、已知坑、评测基线 |

## 目录结构

```text
Assets/
  Editor/
    Core/            核心逻辑：LLMClient / LLMConfig / LLMRequestSettings / SystemPrompt / ContextPacker / SseParser / SseDownloadHandler / 审查 / 脚本生成 / 工具调用 / 请求用量（可离线单测）
    UI/              AIAssistantWindow（主窗口） / AIAssistantSettingsWindow（设置）
  Tests/Editor/      556 个 EditMode 测试
  Scripts/Test/      BadExample.cs（代码审查评测用的 26 行埋雷脚本）
  Scenes/            SampleScene
Packages/            依赖清单（Unity 2022.3.17f1c1，2D 模板）
ProjectSettings/     Unity 工程设置
docs/                架构文档 / 周复盘 / 练习记录 / demo 脚本 / README 截图 / 技术文章 / 发布说明
tools.json           4 个编辑器工具的 JSON Schema
LICENSE              MIT 许可证
AGENTS.md            项目约定
README.md            本文件
```

## 开发与协作约定

- `Library/`、`Temp/`、`Logs/`、`UserSettings/` 等本机目录不入库；`review-report*.md`、`Assets/Editor/Generated/` 为运行产物，已在 `.gitignore`。
- **任何 API Key / Token / 本地密钥文件不得提交**；Key 永不进入请求日志与用量记录。
- 改动后跑全量 EditMode 测试（556 个）；改审查 Prompt / 解析器 / 模型 / `max_tokens` 后，按 `AGENTS.md` §9 用 `BadExample.cs` 复跑 5 次评测。
- 完整规范见 [`AGENTS.md`](AGENTS.md)；架构与调用链见 [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md)。

## 许可证

[MIT](LICENSE) © 2027 StrangeHeart

## 学习背景与进度

本项目是 8 周「Unity × AI」学习计划的主作品（2026-12-16 ~ 2027-02-09）：

| 周 | 主题 | 状态 | 复盘 |
|---|---|---|---|
| 第 1 周 | 工具与规范就位，跑通第一个 LLM 请求 | ✅ 6/6 | [`week1.md`](docs/weekly/week1.md) |
| 第 2 周 | 编辑器里发出第一个 LLM 请求（最小闭环，40 测试） | ✅ 6/6 | [`week2.md`](docs/weekly/week2.md) |
| 第 3 周 | 流式输出 + 上下文打包（116 测试） | ✅ 6/6 | [`week3.md`](docs/weekly/week3.md) |
| 第 4 周 | 代码审查（280 测试） | ✅ 6/6 | [`week4.md`](docs/weekly/week4.md) |
| 第 5 周 | 生成 Editor 脚本 + Tool Calling（489 测试） | ✅ 6/6 | [`week5.md`](docs/weekly/week5.md) |
| 第 6 周 | 作品化：设置页 / 用量与成本 / README / 技术文章 / Release（556 测试） | ✅ 6/6 | [`week6.md`](docs/weekly/week6.md) |

各任务的实现细节与踩坑记录在 [`docs/practice/`](docs/practice/)，架构与调用流程见 [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md)。
