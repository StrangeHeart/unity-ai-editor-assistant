# W3-03 · System Prompt 对比记录（有 / 无 System Prompt）

> 日期：2026-12-25 ｜ 对应提交：`62fc334`（`feat(core): System Prompt 与输出格式约定（W3-03）`）  
> 关联代码：`Assets/Editor/Core/SystemPrompt.cs`、`LLMClient.BuildRequestBody`、`AIAssistantWindow.SendAsync`  
> 目标：同一问题在「勾选 / 取消勾选」System Prompt 下各跑一次，比较输出结构是否明显更稳定。

## 1. System Prompt 写了什么（`SystemPrompt.Default`，643 字符）

按第 1 周四要素模板（角色 / 背景 / 任务 / 约束 / 输出格式）组织：

| 段落 | 内容要点 |
|---|---|
| 角色与背景 | 资深 Unity 工具工程师，熟悉 Unity 2022.3 LTS / C# 9 / Editor 扩展；回答会被直接复制到工程 |
| 回答范围 | 主要回答 Editor 脚本、C# 代码审查、报错排查、概念与实现方案；无关问题一句话说明超出范围 |
| 硬约束 | 只用 Unity 2022.3 + .NET Standard 2.1 真实 API、不臆造；代码完整可直接编译（不要伪代码 / TODO / `...` 省略）；缺失依赖要列类型与目录；旧 API 用新写法；信息不足先写假设；简体中文、不寒暄、不复述问题 |
| 输出格式 | 固定三节（标题文字与顺序不可变）：`## 结论`（1-3 句）→ `## 代码`（一个 ` ```csharp ` 代码块，无代码则写「无代码：<原因>」）→ `## 注意事项`（2-4 条一行一条） |

三节标题以常量定义在 `SystemPrompt` 中（`ConclusionHeading` / `CodeHeading` / `NotesHeading`），窗口与测试都引用同一组常量。

## 2. 实验方法

- 入口：`Window/AI 助手`，输入框下方新增开关「使用 System Prompt（Unity 资深工具工程师 + 固定输出：结论 / 代码 / 注意事项）」，默认勾选，状态存 `EditorPrefs`（重开窗口保留上次选择）。
- 对照组：**同一问题**，先取消勾选发送一次（清空输出），再勾选发送一次。
- 观测点：
  1. Console 请求体日志：`[LLMClient] POST …（流式，未使用 System Prompt / 已使用 System Prompt 643 字符）` + `请求体: {...}`；
  2. 输出区回复的实际结构（是否按三节、代码是否在 ` ```csharp ` 代码块中、篇幅）；
  3. 成功后 Console 自动打印结构检查：`[AI 助手] System Prompt：已启用/未启用；输出结构检查：…。`（由 `SystemPrompt.FindMissingSections` 判定）。

## 3. 对比结果（2026-12-25 实测）

测试问题：`审查 FindObjectOfType<Camera>() 的写法`

| 项目 | 未勾选（无 System Prompt） | 勾选（有 System Prompt） |
|---|---|---|
| 请求体 `messages` | 仅 1 条 `{"role":"user","content":"审查 FindObjectOfType<Camera>() 的写法"}` | `[{"role":"system","content":"…643 字符…"}, {"role":"user","content":"…"}]`，system 在最前 |
| Console 请求日志 | `（流式，未使用 System Prompt）` | `（流式，已使用 System Prompt 643 字符）` |
| 结构检查日志 | `[AI 助手] System Prompt：未启用；输出结构检查：缺少或顺序不对：结论、代码、注意事项。` | `[AI 助手] System Prompt：已启用；输出结构检查：完整（结论 → 代码 → 注意事项）。` |
| 输出区观察 | 顺序不对、内容繁多（自由发挥） | 按「结论 → 代码 → 注意事项」三节输出，结构固定；代码位于 ` ```csharp ` 代码块中 |
| 开关持久化 | — | 重开窗口仍保持上次勾选状态（默认开启） |

补充：请求体 JSON 中的换行被 `JsonUtility` 正确转义为 `\n`，中文原样 UTF-8；`role:"system"` 排在 `user` 之前，符合 OpenAI 兼容接口约定。

## 4. 结论

1. **固定输出结构从「模型自由发挥」变成「可约束、可检测」**：有 System Prompt 时三节齐全且顺序正确；无 System Prompt 时同一问题结构发散，`FindMissingSections` 报告三节全缺或乱序。
2. **结构检测可作为后续功能的地基**：W3-05 的代码块识别 / 一键复制可以直接按 `## 代码` 与 ` ```csharp ` 常量切分，而不用猜模型格式。
3. **对比成本可控**：未勾选时请求体与 W3-03 之前**逐字节一致**（只有 user 消息），不存在隐藏差异；开关只在窗口侧快照，请求进行中改动不影响已发出的请求。
4. **后续可复测的问法**（同样用开关对比，结果可追加到本文件）：
   - 代码生成类：「用 Unity Editor API 写一个菜单项，统计选中文件夹下所有 .cs 文件的 TODO 数量」
   - 概念解释类：「为什么 Unity 里在 Update 中 new List 会产生 GC？」

## 5. 复现步骤

1. 关闭 Clash Verge 系统代理（避免 `HTTPS 证书校验失败`）。
2. 打开 `Window/AI 助手`，确认顶部有 System Prompt 开关（默认勾选）。
3. 取消勾选 → 输入问题 → 发送 → 看 Console 请求体与结构检查日志、输出区结构。
4. 清空 → 勾选 → 同一问题再发送 → 对比两份日志与输出。
5. 期望：勾选那次 `输出结构检查：完整（结论 → 代码 → 注意事项）`，未勾选那次出现缺少/顺序不对。

## 6. 相关测试（纯逻辑，不联网）

- `SystemPromptTests`（6 个）：Prompt 含角色 / 范围 / 约束 / 语言要素；三节标题顺序正确且含 ` ```csharp `；结构校验（完整 → 空、缺「注意事项」、乱序「代码」、null/空 → 三节全缺）。
- `LLMClientTests` 新增 3 个：带 System Prompt 时 system 消息在 user 之前；空白 System Prompt 被忽略（请求体与旧版一致）；`stream:true` 与 System Prompt 同时生效。
