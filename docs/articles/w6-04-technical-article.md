# 模型只提议，程序做动作：我在 Unity 编辑器里给 AI 装了四道闸门

> 一个 Editor-only 的 Unity 编辑器 AI 助手：接任意 OpenAI 兼容接口（默认 DeepSeek），在编辑器里完成「审代码 → 写 Editor 脚本 → 改场景」。代码在 [GitHub](https://github.com/StrangeHeart/unity-ai-editor-assistant)，556 个 EditMode 测试全绿。

## 一、为什么做：网页聊天碰不到编辑器，全自动 Agent 又不敢用

在浏览器里和 AI 聊 Unity 代码，体验是这样的：它看得懂 `Update` 里每帧 `GetComponent` 有问题，但看不到你选中了哪个脚本，也改不了你场景里的 `Cube (1)`。你只能复制、粘贴，再复制、再粘贴。另一条路是全自动 Agent：能调工具、能改工程，看起来很酷，但看到它「顺手」删掉场景对象、留下半截脚本之后，我就知道自己不会在日常项目里用它。

所以这个项目的目标很具体：**把模型放进 Unity 编辑器里，同时给它套上四道闸门**——

1. **只读先审**：选中 `.cs` → 带行号全文送审 → 结构化问题卡片（高 / 中 / 低，可点击定位到行）→ 导出 Markdown。不改任何文件。
2. **生成但不乱写**：自然语言 → 单个 `public class` 的 Editor 脚本 → 五项静态检查 + 逐行预览；只允许保存到 `Assets/Editor/Generated/{类名}.cs`，保存前必弹确认，**不自动执行**。
3. **改场景先确认**：模型只返回 `tool_calls`，本地弹确认框后才执行；每次调用一个 Undo 组，失败或异常自动回滚，不留空撤销记录。
4. **用量透明**：每次请求的模型、输入输出 token、耗时、费用估算都在窗口底部可见，明细追加到 `Logs/ai-assistant-requests.jsonl`（不含 Key）。

前三道管「别乱来」，第四道管「花了多少」。四道加起来，模型从「司机」变成「副驾驶」：它只提议，动作在本地执行。

![主窗口：审查结果卡片 + 底部请求用量](../images/01-main-window.png)

*主窗口：审查 `BadExample.cs` 的问题卡片，底部固定显示最近一次请求的用量与费用估算。*

## 二、架构：把该锁死的入口都锁成唯一

技术栈很朴素：Unity 2022.3.17f1c1、C#、Editor-only 程序集（`Assets/Editor` → `Assembly-CSharp-Editor`），不会进入 Player 构建。整个工程只有两层：

```text
窗口层（EditorWindow）
  AIAssistantWindow           对话 / 审查 / 脚本生成 / 工具调用 / 底部用量
  AIAssistantSettingsWindow   连接参数 / 请求参数 / Key
        │
核心层（Core，纯逻辑，可离线单测）
  LLMClient · LLMConfig · LLMRequestSettings · SseParser
  Prompt 与解析器 · ToolExecutor · RequestUsage*
        │
本地：%APPDATA% 配置 · Logs/*.jsonl · Assets/Editor/Generated/
```

核心层不依赖 UI，纯逻辑尽量写成静态纯函数；UI 不解析 JSON、不直接改场景。更关键的是三个「唯一入口」：

- `ToolExecutor` 是唯一能改场景的入口：必须经确认框、每个调用独立 Undo 组、校验全在修改之前。
- `GeneratedScriptWriter` 是唯一写生成脚本的入口：先在两道目录护栏里校验目标路径，越界连确认框都不弹。
- `RequestUsageWriter` 是唯一写用量日志的入口：结构上只拿得到统计字段，**拿不到 API Key**。

约束不靠自觉，靠结构：入口唯一，测试就能钉死它；测试钉死，后面加功能才不怕破窗。

## 三、关键难点一：SSE 流式输出，坑都在字节层面

流式本身不难，难的是网络分块可以切在**任何位置**：行中间、JSON 中间、甚至一个汉字的三个 UTF-8 字节中间。我们先 `curl -N` 抓了一份 201 行的真实响应，确认只有 5 类行：首块只有 `delta.role`、中间增量、空内容块、末尾带 `finish_reason` 和 `usage` 的块、`data: [DONE]`。

实现定了 4 条约束：

- **按字节缓冲、按行解码**：只在遇到 `0x0A` 时把整行按 UTF-8 解码。UTF-8 多字节里不会出现 `0x0A`，所以「找换行 → 整行解码」天然不会切出半个汉字。
- **处理 `[DONE]`**：收到就置 `IsDone`，忽略同批后续字节。
- **收尾补一次解析**：最后一行可能没有换行符，流关闭时补解析。
- **不依赖响应里的 `model`**：抓包里请求的是 `deepseek-chat`，返回的 `model` 却是服务端路由名；一切以请求配置为准。

还有两个真实体验问题。重试要克制——**只在还没输出任何内容时重试**，已经吐出半截再重试会拼出两段乱码；用户点「停止」时要取消请求并保留已输出内容，不能把已经生成的字全清掉。这些约束都配了单测：汉字跨块、末尾没有换行、`[DONE]` 后还有残余字节、空内容块穿插……全都钉在测试里。

## 四、关键难点二：Tool Calling 的闭环，安全感来自回滚

只暴露 4 个编辑器工具：`create_object`、`rename_objects`、`set_property`、`add_component`，每个都写中文 Schema，并导出与代码逐字符比对的 `tools.json` 防漂移。解析时三个细节：`arguments` 是 JSON **字符串**，要再解析一次；`content` 为空也可能是成功的工具调用；一次响应可能返回多个 `tool_calls`。

真正的坑在安全闭环：

![确认执行 AI 操作：工具名 + 参数 + 撤销提示](../images/02-tool-confirm.png)

- **先校验、再修改**：找对象、解析值、校验标签都在任何 `RecordObject` 之前完成，没找到就报错返回，场景一个字节都不动。
- **每次调用一个 Undo 组**，成功才 `CollapseUndoOperations`；失败或异常时 `Undo.RevertAllDownToGroup` 回滚，并把「没改就失败」的空 Undo 组清掉，撤销栈里不会多一条按了没反应的「AI 操作」。
- **一个 Unity 2022 的隐藏坑**：给物体赋未定义标签不会抛异常，只在 Console 打一行警告然后静默不生效。旧逻辑靠 `catch` 会把失败误报成成功——现在 `tag` 在修改前先对照内置标签表校验。
- **模型不按 Schema 说话**：指令模糊时，Prompt 明确要求它「不猜、不调工具、直接追问」；对象不存在时，把执行器的中文错误作为 `tool` 消息回传，模型会如实说明失败，而不是编一个结果。到 3 轮上限强制不带 tools 总结，避免无限循环。

这套闭环也反过来约束了「生成脚本」：模型输出先过五项静态检查，大括号不配平或 `finish_reason=length` 直接判失败——不展示、不复制半截代码；保存必须弹确认，落盘后只刷新 `AssetDatabase`，不自动执行。三个真实需求生成的工具脚本（89 / 88 / 113 行）全部检查通过、离线编译 0 error / 0 warning。

![执行后：场景真的改了，且可 Ctrl+Z](../images/03-tool-summary.png)

*确认执行后：Hierarchy 里已改名、Static 已勾选，状态行写明共 3 轮模型请求、3 个工具调用，每次都可 Ctrl+Z 单独撤销。*

## 五、关键难点三与收获：别用感觉说话，用评测和用量说话

Prompt 调得好不好，不能凭「感觉这次很准」。我准备了一个 26 行的埋雷脚本 `BadExample.cs`（空引用、每帧 `new List`、每帧 `GetComponent`、public 字段命名），去掉泄露答案的注释后固定跑 5 轮：每轮 **4/4 全检出**、行号 **20/20 精确**、21 条问题 **0 误报**、0 次解析降级。换 Prompt 或换模型之前，先看这份基线会不会掉——评测让「变好了吗」变成可回答的问题。

同一套思路也用在用量上：服务端 `usage` 优先，缺失才按「2 字符 ≈ 1 token」粗估并明确标注；单价写成 DeepSeek 公开价（`deepseek-chat` 输入 2 / 输出 8 元每百万 token，`deepseek-reasoner` 4 / 16）并注明「是估算不是账单」。窗口底部一直显示最近一次请求；透明本身就是安全感的一部分。

回头看，这个项目最大的收获不是写了多少行 C#，而是三句话：

1. **模型只负责决策，程序负责动作与兜底**。模型输出是候选，不是结果。
2. **护栏要写进结构，不要写进约定**。唯一入口 + 自动回滚 + 测试，比「小心一点」可靠得多。
3. **输出倒逼输入**。为了写清「为什么这么设计」，每个当时「能跑就行」的选择都得重新想一遍；想不清楚的地方，就是还没真懂的地方。

项目地址：<https://github.com/StrangeHeart/unity-ai-editor-assistant>。克隆下来不配 Key 也能跑 556 个 EditMode 测试；如果它能让你在「让 AI 动手」和「工程安全」之间少纠结一点，欢迎点个 Star 或提 Issue。
