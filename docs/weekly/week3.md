# 第 3 周复盘 · 交互升级 — 流式输出 + 上下文打包（2026-12-30 ~ 2027-01-05）

> 复盘时间：2026-12-26（提前完成：12-25 提前开工，两天做完 6 项）｜ 状态：✅ 已补全
> 工时口径（2026-12-22 起）：**不统计、不计算任何工时**（不填周工时 / 实际工时，也不做计划 vs 实际对比）；每日完成用时只记在本地 `笔记/每日记录.md`，不在周复盘汇总。
> 模板：`docs/weekly/_template.md` ｜ Excel 同步：待九思把「任务清单」W3-01 ~ W3-06 改为「已完成」（不填工时），并填「进度复盘」第 6 行

## 0. 本周三行（W3-06 验收）

1. **做了什么**：W3-01 ~ W3-06 六项全部完成——`Window/AI 助手` 改为 SSE 流式逐字输出（`SseParser` / `SseDownloadHandler` / `SendChatStreamAsync`）；主按钮三态（发送 / 停止 / 正在停止…），点击停止真正 `Abort` 并保留已输出内容；新增 `SystemPrompt` 固定三节输出（`## 结论` → `## 代码` → `## 注意事项`）与窗口开关、结构检查；新增 `ContextPacker` 读取选中 `.cs`、8,000 字符预算截断 + 换行回退、token 粗估并拼进 user message；新增 `CodeBlockParser` 把回复切成文本 / 代码块，等宽字体 + helpBox + 标题栏 +「复制代码」一键写剪贴板；116 个 EditMode 测试全绿；`AGENTS.md` 升 v0.3。
2. **最大收获**：流式的难不在「收字节」而在边界——**按字节缓冲、遇换行整行 UTF-8 解码**（汉字跨块不乱码）、**空闲超时**（30s 无新字节，不是总时长）、**只在还没吐出内容前重试**、取消 `Abort()` 只能在主线程；上下文是显式预算：选中脚本只发前 7,955 / 21,297 字符并同时告诉人和模型「已截断」，`prompt_tokens` 从 25 涨到 2,409 说明「塞多少代码 = 花多少 token」；固定输出结构让 W3-05 的代码块解析不靠猜。
3. **下周想改的**：第 4 周先写 `BadExample.cs`（每帧 new / 每帧 GetComponent / 空引用风险 / 命名不规范），用同一脚本跑 5 次审查记录检出率与误报数，作为以后换模型 / 改 Prompt 的回归基线；任何文案 / 常量改动仍全量 Run All；用 AI 助手前先关 Clash Verge 系统代理。

## 1. 一句话结论

6 项任务 6/6 完成：编辑器 AI 助手从「整段等完才显示、模型自由发挥」升级为「逐字流式 + 可随时停止 + 固定输出结构 + 能看到当前脚本 + 代码块可读可一键复制」（测试 40 → 116）；节奏仍是两天集中做完（开工 2 天 / 7，计划窗口 12-30 ~ 01-05 提前 4 天收尾），唯一没达标的还是开工天数（目标 ≥ 5 天）。

## 2. 任务与产出

> 口径（2026-12-22 起）：**不统计、不计算任何工时**（不填周工时 / 实际工时，也不做计划 vs 实际对比）。每日完成用时只记在本地 `笔记/每日记录.md`，不在周复盘汇总。

| 任务 | 状态 / 日期 | 产出 / 链接（commit、笔记、实测） |
|---|---|---|
| W3-01 接入流式输出（SSE） | ✅ 12-25 | 先 `curl -N` 抓真实流样例 `docs/practice/W3-01-sse-sample.txt`（201 行 / 100 条 `data:`，分析见 `W3-01-sse-notes.md`）；新增 `SseParser.cs`（字节缓冲、遇 `\n` 整行 UTF-8 解码、`[DONE]` 后忽略、`Complete()` 补末行）、`SseDownloadHandler.cs`（`DownloadHandlerScript` 收字节 → 解析 → 事件入队加锁，留 4KB 原文用于错误提取）；`LLMClient.SendChatStreamAsync`（`stream:true`、空闲超时 30s、仅未输出内容前重试）；窗口逐字显示、取消 / 失败保留已输出内容；新增 13 个测试（40 → **53**）；提交 `36a5f20` + 文档 `4b714ef` |
| W3-02 停止按钮与请求取消 | ✅ 12-25 | 主按钮三态 `GetPrimaryButtonState`（发送 / 停止 / 正在停止…）；`RequestStop()` 置位取消令牌 + 计时，下一帧 `LLMClient` 主线程 `Abort()`；取消后输出 `[已停止] 请求已中止，已保留已输出内容（N 字符）。`，`finally` 恢复「发送」并打「点击停止到结束耗时 X ms」；`LLMClient` 流式取消日志 `FormatStreamCancelLog`；新增 `AIAssistantWindowTests` 7 个（53 → **60**）；提交 `f20b3b7` + 文档 `cb1e30f` |
| W3-03 System Prompt 与输出格式约定 | ✅ 12-25 | 新增 `SystemPrompt.cs`（`Default` 643 字符：角色「资深 Unity 工具工程师」+ 回答范围 + 硬约束 + 固定三节 `## 结论` → `## 代码`（` ```csharp `）→ `## 注意事项`；标题常量 + `FindMissingSections` 结构校验）；`LLMClient.BuildRequestBody` 支持可选 `systemPrompt`（system 在 user 前，空白时与旧请求体逐字节一致），请求日志标注是否启用；窗口「使用 System Prompt」开关（默认开、`EditorPrefs` 持久化、请求中禁用）+ 成功后结构检查日志；实测同一问题未勾选报 `缺少或顺序不对：结论、代码、注意事项`、勾选报 `完整（结论 → 代码 → 注意事项）`；对比记录 `docs/practice/W3-03-system-prompt-compare.md`；新增 9 个测试（60 → **69**）；提交 `62fc334` + 文档 `7c85bde` |
| W3-04 上下文打包：把选中脚本喂给模型 | ✅ 12-25 | 新增 `ContextPacker.cs`（`TryReadSelectedScript` 读选中 `.cs`；`Pack` 按 `MaxScriptChars = 8000` 截断 + 优先回退换行；`EstimateTokens` 2 字符/token 粗估；`BuildUserMessage` 拼「说明 + `【选中脚本】` + `csharp` 代码块 + `【问题】`」；`FormatUsage`）；窗口「附上选中的 .cs 脚本」开关（默认开、`EditorPrefs` 键 `UnityAiAssistant.AttachSelectedScript`）+ 监听 `Selection.selectionChanged` 实时刷新状态提示（蓝：用量 / 黄：截断警告或选不中原因），发送时重新读盘、输出区 `[上下文]` 行、`[AI 助手] 上下文打包：… usage.prompt_tokens=…`；实测选中 `AIAssistantWindow.cs`：原文 21,297 → 发送 7,955 字符（换行处截断，13,342 未发送），估算 4,007 / 实际 `prompt_tokens=2,409`，未带脚本 25；记录 `docs/practice/W3-04-context-pack-notes.md`；新增 `ContextPackerTests` 24 个 + 窗口日志测试 3 个（69 → **96**）；提交 `546c55f` + 文档 `dce89ac` |
| W3-05 输出区可读性：代码块与一键复制 | ✅ 12-26 | 新增 `CodeBlockParser.cs`（按 ` ``` ` 围栏切分文本 / 代码块；起始围栏允许缩进、结束围栏必须整行恰好 ` ``` `、行内反引号不触发、CRLF 去 `\r`、流式中未闭合块 `IsClosed=false` 照样显示与复制；语言显示名、标题 `C# 代码块 #1 · N 行 · M 字符[ · 未闭合]`、统计文案）；`AIAssistantWindow` 输出区按片段绘制，代码块 helpBox + 标题栏 + 系统等宽字体自动折行（`wordWrap=true` + `CalcHeight`）+「复制代码」按钮（写 `systemCopyBuffer` 仅正文、1.5 秒「已复制 ✓」、Console `已复制代码块 #…` 日志）；**踩坑**：初版嵌套横向 `ScrollView` 滚动条样式参数传反槽位，在 DarkSkin 下每帧刷 `horizontalscrollbardownbutton` 警告 → 删除嵌套 `ScrollView` 与 `_codeScrollPositions`，改自动折行（**没有横向滚动条**），连带删 `FindLongestLine` 及 1 个测试（117 → **116**）；记录 `docs/practice/W3-05-code-block-notes.md`；测试 96 → **116**；提交 `a7e95e5` + 文档 `4b82b44` |
| W3-06 第 3 周复盘与 AGENTS.md 更新 | ✅ 12-26 | 本篇 `docs/weekly/week3.md`（本周任务 / 卡点 / 3 条收获 / 下周调整 / 验收对照）；`AGENTS.md` 升 **v0.3**（流式红线补充 + 「已知坑」新增 SSE 断行、空闲超时与重试时机、token 粗估、上下文截断、嵌套 ScrollView 样式警告、改文案同步测试等）；`docs/ARCHITECTURE.md` 同步第 3 周完成状态；本次 W3-06 文档提交 |

- **开工天数：2 / 7**（12-25、12-26 两天集中完成；本周计划窗口 12-30 ~ 2027-01-05，属提前开工并提前收尾）。目标 ≥ 5 天未达，原因同第 2 周：每项拆分小、已有第 1/2 周规范与测试基础，AI 协作直接产出完整文件，连续两天各约 1h 把 6 项做完，没有主动分散到每天。
- **本周提交**：12-25 ~ 12-26 共 **11 次**，均已推送 `origin/main`——12-25 八次（`36a5f20` → `dce89ac`：W3-01 ~ W3-04 各 2 次），12-26 三次（`a7e95e5` W3-05 代码、`4b82b44` W3-05 文档、W3-06 文档提交）。
- **本周交付物**：`Assets/Editor/Core/`（`SseParser.cs`、`SseDownloadHandler.cs`、`SystemPrompt.cs`、`ContextPacker.cs`、`CodeBlockParser.cs` 及对 `LLMClient.cs` 的流式 / system 扩展）、`Assets/Editor/UI/AIAssistantWindow.cs`（流式、停止、System Prompt 开关、上下文状态区、代码块渲染与复制）、`Assets/Tests/Editor/` 新增 `SseParserTests.cs`、`SystemPromptTests.cs`、`ContextPackerTests.cs`、`CodeBlockParserTests.cs`、`AIAssistantWindowTests.cs`（共 116 个测试）、`docs/practice/W3-01-sse-sample.txt` / `W3-01-sse-notes.md` / `W3-03-system-prompt-compare.md` / `W3-04-context-pack-notes.md` / `W3-05-code-block-notes.md`、`docs/weekly/week3.md`、`AGENTS.md` v0.3。

## 3. 最大收获（能讲给别人听）

1. **流式的难点在边界，不在「收字节」**：SSE 一行一个 `data: {json}`、空行分隔、`data: [DONE]` 收尾；网络分块可以切在 JSON 中间、甚至切在 UTF-8 汉字（3 字节）中间——所以用**字节缓冲、遇到 `\n` 才把整行按 UTF-8 解码**，不逐块解码就不会乱码；末尾没有换行时 `Complete()` 要补解析一次。超时要用**空闲超时**（30s 没收到新字节），不能用总时长（长回答会被拦腰切断）；重试只在**尚未输出任何内容前**做（否则会出现半截回答重复）；取消时 `Abort()` 只能主线程调用、且已输出内容要保留——这些边界每条都对应一个测试。
2. **上下文是显式预算，不是「把文件塞进去」**：模型只看到你给它的内容，而 token 是成本。选中 `AIAssistantWindow.cs` 原文 21,297 字符，按 8,000 预算截断并在换行处回退到 7,955 字符，剩余 13,342 字符不发，同时把「已截断」写进给模型的提示和窗口黄色警告；实测带脚本 `usage.prompt_tokens=2,409`、不带脚本仅 25（约 96 倍）。`EstimateTokens` 按 2 字符/token 估算得 4,007，比实际保守约 1.66 倍——**估算只用于 UI 提示，截断决策按字符数**，真实用量以服务端 `usage` 为准。截断只保留文件开头，后半方法模型看不到属预期，后续可升级为按方法选段。
3. **约束与可解析相互成就；UI 警告要当根因排查**：System Prompt 把输出固定成三节 + ` ```csharp ` 后，W3-03 的开关对比一眼看出「无 Prompt 三节全缺 / 乱序，有 Prompt 三节齐全」，W3-05 的代码块切分也才有稳定依据。W3-05 验证时持续刷 `Unable to find style 'horizontalscrollbardownbutton' in skin 'DarkSkin' repaint`，根因是代码块里嵌套的横向 `ScrollView` 把滚动条样式传反了槽位——**不是网络噪音**，删掉嵌套 `ScrollView` 改等宽自动折行后彻底消失（同时删了不再用的 `FindLongestLine` 和 1 个测试）。外层已有纵向 ScrollView 时，代码块里不再嵌套自定义样式 ScrollView，是这次换来的硬约定。

## 4. 卡点与解决

| 卡点 | 怎么解决的 / 还没解决 | 以后怎么避免 |
|---|---|---|
| 代码块输出到一半后每帧刷 `Unable to find style 'horizontalscrollbardownbutton' in skin 'DarkSkin' repaint`（12-26，W3-05 验证） | 堆栈指向 `DrawCodeBlock → BeginScrollView`；初版在代码块里嵌套横向 `ScrollView`，把 `horizontalScrollbar` / `verticalScrollbar` 样式传反了槽位，长行需要滚动时 DarkSkin 查找派生样式失败 → 删除嵌套 `ScrollView` 与 `_codeScrollPositions`，改为等宽 `wordWrap=true` + `CalcHeight` 自动折行；删 `CodeBlockParser.FindLongestLine` 及 1 个测试（117 → 116） | **外层已有纵向 ScrollView 时，不要在里面再嵌套自定义样式的 ScrollView**；Unity 验证不只看「编译通过」，要盯 Console 警告并按堆栈查到根因；`BeginScrollView(scroll, alwaysShowHorizontal, alwaysShowVertical, horizontalScrollbar, verticalScrollbar, background)` 参数顺序不要凭印象传 |
| SSE 偶发汉字乱码 / 最后一行漏解析的隐患 | 按字节缓冲，遇 `\n` 才整行 UTF-8 解码（UTF-8 多字节不含 `0x0A`）；`data: [DONE]` 后忽略剩余字节；`Complete()` 补没有换行结尾的最后一行；`SseParserTests` 12 个覆盖分块 / 跨块行 / 汉字跨块 / usage / `[DONE]` / 错误块 | 流式解析先 `curl -N --noproxy "*"` 抓真实样例（`W3-01-sse-sample.txt`）看清结构再写代码，不凭印象猜 |
| 长回答被「总超时」切断 / 半截回答重复 | 改为空闲超时（`timeout=0`，逐帧判断 30 秒没收到新字节）；只在尚未输出任何内容前才重试；流中接口返回错误走 `ServerError` / `ParseError` / `NetworkError` | 流式超时的定义是「多久没收到数据」，不是「总时长」；有状态输出的请求不要在输出后重试 |
| 改了 Prompt 文案 / 日志文案，测试红（W3-03 `Default_ContainsRoleScopeConstraintsAndLanguage` 断言「可编译」但文案是「可直接编译」） | 按实际文案改断言 | **改 Prompt / 提示 / 日志文案必须同步测试关键字**，改完全量 `Run All`（116 个），不只跑新加的测试 |
| 带脚本的 token 估算 4,007 vs 实际 2,409（约 1.66 倍） | 说明 2 字符/token 对代码 / 英文偏保守；窗口已同时显示服务端 `usage.prompt_tokens` 可对照 | 估算只用于 UI 预算提示，不用于截断决策；截断按字符上限 8,000。若后续多文件预算，可对 ASCII / 非 ASCII 分开估算 |
| SSE 响应里的 `model` 是 `deepseek-flash` 而不是请求的 `deepseek-chat` | 样例里已确认是服务端路由字段；解析不用它做判断 | 以请求配置（`model` / `baseUrl`）为准，不依赖响应 `model` 字段 |
| 迁移 / 使用 AI 助手时 `HTTPS 证书校验失败（Unable to complete SSL connection）` | Clash Verge（`verge-mihomo`，7897，global 模式）系统代理导致；关系统代理后直连正常，`curl.exe -N --noproxy "*"` 可抓流 | 用 AI 助手 / 抓接口前先关 Clash Verge 系统代理；报错按「配置 → 直连 → 代理」分层验证 |
| `git push` 不稳定（`Empty reply from server` / 超时 / `Connection was reset`） | 清代理环境变量 + `-c "http.https://github.com.proxy="` + `-c "http.version=HTTP/1.1"` 直连重试（本次 12-26 首次直连 `Empty reply`，重试成功）；7897 代理多次失败 | 推送失败先重试直连 HTTP/1.1；仍失败再换 7897 代理 |
| 编译时偶发 `Import Error Code:(4) ... SourceAssetDB has modification time of ...` | 是 Unity 导入期间改写脚本导致，`Ctrl+R` 刷新或重启后消失 | 导入进行中不要反复改脚本；遇到先刷新再看是不是代码问题 |

## 5. 下周调整（最多 3 条，可执行）

- [ ] **第 4 周第一动作固定为写 `BadExample.cs`**：新建 `Assets/Scripts/Test/BadExample.cs`，故意埋 4 个雷（`Update` 里 `new`、每帧 `GetComponent`、空引用风险、命名不规范），用注释标雷，审查发给模型前不要把注释带上；作为 W4-01 ~ W4-05 的固定输入。
- [ ] **审查结果要可核对、可回归**：要求模型只报有把握的问题、必须引用行号，按 `line / severity / issue / suggestion` 输出 JSON（解析失败降级纯文本）；同一脚本跑 5 次记录检出率、误报数，写进 `docs/practice/` 评测记录；改 Prompt / Schema 后重跑同一测试集，不凭感觉说「变好了」。
- [ ] **沿用本周两条硬习惯**：改任何文案 / 常量 / 接口全量 `Run All`；用 AI 助手前关 Clash Verge 系统代理；push 先直连 HTTP/1.1，失败再换代理。

## 6. 需要 AI / 计划调整的事项

- **计划不用改**：第 3 周 6 项全部完成，第 4 周（代码审查）20h / 6 项按原计划进行；第 4 周 README 已存在，直接按「W4-01 读取选中脚本并准备审查输入」开工。
- **第 4 周第一件事（可执行动作）**：写 `Assets/Scripts/Test/BadExample.cs`（埋雷 4 处并用注释标记），再读 `周计划/第04周-代码审查/README.md` 的 W4-01 节——实现「审查选中脚本」入口（取路径、读全文、保留行号，界面显示文件名 / 行数 / 字符数，未选中时给提示）。
- **需要同步到状态卡的注意**：`AGENTS.md` 已升 **v0.3**：新增流式红线（SSE 空闲超时、仅未输出前重试、取消保留已输出内容）；「已知坑」新增 SSE 跨块 UTF-8、token 粗估、上下文截断、嵌套 ScrollView 样式警告、改文案同步测试、SSE `model` 字段不可靠等。W4-01 可直接复用 `ContextPacker.TryReadSelectedScript` 的读脚本思路，但审查需要**带行号**的全文（`ContextPacker` 的 8,000 字符截断 / 换行回退规则是否沿用，到 W4-02 设计输入预算时再定，不要透传截断结果却忘了告诉模型）。
- **遗留问题**：无（状态卡「⏳ 遗留问题」为空）；仅保留非阻塞环境提醒（Clash 系统代理、push 直连 / 代理切换、Unity 网络噪音日志）。

## 7. 验收对照

本周交付 / 验收标准（第 3 周 README 顶部）：
- [x] 回答逐字出现——W3-01 实测 SSE 逐字显示，UTF-8 汉字跨块无乱码，收到 `[DONE]` 结束
- [x] 可中途停止——W3-02 实测点击「停止」后主按钮显示「正在停止…」，1 秒内 `Abort` 结束并打印耗时，已输出内容保留、可再次发送
- [x] 选中 `.cs` 提问时会带上文件内容并有长度提示——W3-04 实测选中 `AIAssistantWindow.cs` 原文 21,297 → 发送 7,955 字符，窗口蓝色用量 / 黄色截断警告，Console 对照 `prompt_tokens` 2,409 vs 25
- [x] 代码块视觉区分明显且可一键复制——W3-05 实测 helpBox + 标题栏 + 等宽自动折行，「复制代码」写入纯代码并短暂显示「已复制 ✓」，Console 有复制与代码块统计日志
- [x] 输出区可读性 & System Prompt 结构稳定——W3-03 实测有 System Prompt 三节齐全顺序正确，无 Prompt 时报缺失 / 乱序

W3-06 验收：
- [x] `docs/weekly/week3.md` 完成——本篇
- [x] 本周踩的坑写进 `AGENTS.md`「已知坑」，`AGENTS.md` 升 v0.3（流式红线 + 已知坑 7 类新增 / 补充）
- [x] 下周计划明确 1 个第一动作——见第 6 节（先写 `BadExample.cs`，再按 W4-01 开工）
- [ ] Excel 已同步——「任务清单」W3-01 ~ W3-06 改为「已完成」（不填工时）、「进度复盘」第 6 行待九思填写（AI 不直接改 Excel 状态）
