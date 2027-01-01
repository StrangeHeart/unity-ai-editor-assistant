# AGENTS.md — 项目约定 v1.6

> 任何 AI（Cursor / Copilot / 其他助手）在本仓库写代码前**先读本文件**。人也要照它 review。
> 上次更新：2027-01-01（v1.6：第 6 周 W6-06 完成——第 6 周复盘 `docs/weekly/week6.md`（发布数据快照、24h / 72h 观察口径、第 7 周决定：九思 2027-01-01 确认按原计划做 AI NPC 对话 Demo，备选方案保留触发条件）；`README.md` 学习进度 6/6、Roadmap 与 `docs/weekly/` 导航；`docs/ARCHITECTURE.md` 同步；Excel「进度复盘」第 9 行写入；验收新增「写周复盘时」，已知坑新增「周复盘与发布数据口径」；测试仍为 556，无代码改动）。

## 1. 项目是什么

**Unity 编辑器 AI 助手**：在 Unity Editor 里接入大模型（LLM），用自然语言完成
① 代码审查（GC / 性能 / 空引用）② 生成 Editor 工具脚本 ③ Tool Calling 驱动编辑器操作。
最终作为求职作品集开源。仓库：`unity-ai-editor-assistant`。

## 2. 环境与边界（已确认）

| 项目 | 约定 |
|---|---|
| Unity | **2022.3.17f1c1**（LTS），2D 模板，**Built-in 渲染管线**（未引 URP） |
| C# | C# 9 / .NET Standard 2.1（Unity 2022.3 默认），4 空格缩进，Allman 大括号 |
| 程序集 | 仅 Editor 侧（`Assets/Editor/` → `Assembly-CSharp-Editor`）；**不涉及热更**（无 HybridCLR / YooAsset），不引入第三方 DLL，除非先讨论并说明理由 |
| 命名空间 | 根 `UnityAiAssistant`，按层：`UnityAiAssistant.Editor.Core` / `.Tools` / `.UI` |
| AI 编码工具 | Cursor；LLM 走 **OpenAI 兼容接口**（默认 DeepSeek，`baseUrl` / `model` 可配置） |
| 测试 | Unity Test Framework 1.1.33：EditMode 测试放 `Assets/Tests/Editor/`（编入 `Assembly-CSharp-Editor`，无需 asmdef；当前 **556 个**）；**改完代码 / 提示文案 / 接口 / 常量 / 错误信息后全量 Run All** |

## 3. 目录结构

```
Assets/
  Editor/                # 编辑器代码（不进入 Player 构建）
    Core/                # LLMClient、配置、SSE 解析、审查 / 生成 / Tool Calling 纯逻辑与唯一改场景入口 ToolExecutor
    UI/                  # EditorWindow 面板
  Scripts/               # 运行时代码（目前为空，非必要不放）
  Tests/Editor/          # EditMode 测试
  Scenes/                # 演示场景
docs/
  ARCHITECTURE.md        # 项目说明与架构（时间线 / 调用流程 / 脚本说明 / 扩展约定）
  weekly/                # 周复盘 week1.md ~ week6.md（+ _template.md）
  practice/              # 练习与实现记录（W1 ~ W6）
  demo/                  # W5-06 demo v1 脚本 / 分镜 / 录制清单（视频 demo-v1.mp4 12-31 决定暂时跳过，需要时按清单录制）
  images/                # W6-03 README 实机截图：01-main-window.png ~ 04-generate-script.png + README.md（截图清单与脱敏要求）
  articles/              # W6-04 技术文章：w6-04-technical-article.md（正文源稿）+ w6-04-publish-guide.md（发布指南）
  release/               # W6-05 发布说明：v1.0.md（GitHub Release 正文源稿）
LICENSE                  # MIT 许可证
AGENTS.md                # 本文件
README.md                # 项目叙事入口（W6-03 重写：30 秒看懂 / 截图 / 架构图 / 三步安装 / 示例 / 限制 / Roadmap）
```

新文件必须带 `.meta` 一起提交；不要在仓库根乱放临时文件。**新增或修改脚本、调用链、配置项、错误类型后，按 `docs/ARCHITECTURE.md` §9 同步更新该文档。**

## 4. 命名规范

- 类型 / 方法 / 属性 / 常量 / 枚举值：`PascalCase`；私有/受保护字段：`_camelCase`；局部变量、参数：`camelCase`。
- 接口 `ILLMClient`；异步方法后缀 `Async`；事件 `OnXxx`；EditorWindow 类以 `Window` 结尾；配置类以 `Settings` 结尾。
- 序列化私有字段写 `[SerializeField] private int _maxTokens;`，不写 public 字段。
- 文件名 = 主类名；一个文件一个 public 类型。
- 提交信息：`feat|fix|docs|chore|test(scope): 中文简述`，一次提交 = 一个完整任务。

## 5. 禁止事项（红线）

1. **密钥不入库**：API Key 只从环境变量 `DEEPSEEK_API_KEY`、设置页「临时使用」的会话内 Key（仅内存）、仓库外本地配置 `%APPDATA%\UnityAiAssistant\ai-assistant.json`（路径存 EditorPrefs，可改）或旧版 `UserSettings/ai-assistant.local.json`（已 gitignore，回退用）读取，优先级按此顺序；代码、注释、日志、测试、文档里都不得出现真实 Key，禁止打印 `Authorization` 头；提交前看 diff 并 `git grep -nE "sk-[A-Za-z0-9]{10,}"` 自查。
2. **AI 改动前先 commit**：工作区不干净时不接受 AI 批量改写。
3. **生成的脚本 / 文件操作不自动执行**：写文件、改场景物体、批量重命名前必须弹窗确认，并调用 `Undo.RegisterCompleteObjectUndo` 支持撤销。
4. **不写占位代码**：不留 `TODO` / `NotImplementedException` / 假数据冒充结果；交付必须能编译。
5. **不臆造 API**：只用 Unity 2022.3 真实存在的 API；旧 API 用新写法（`FindObjectOfType` → `FindFirstObjectByType`）。不确定就先说明假设。
6. **不阻塞编辑器主线程**：网络请求一律异步（`HttpClient` / `UnityWebRequest` 均可，流式用 SSE 增量解析），支持 `CancellationToken`；不得在 `OnGUI` / `Update` 里发请求或每帧产生大块 GC 分配。补充（W2-05 审查后）：`baseUrl` 仅允许 `http/https`；禁止自动跟随重定向（`redirectLimit = 0`，避免 `Authorization` 头被带到其他主机）；网络 / HTTP / 解析 / 发送阶段失败统一转成 `LLMResult`，不向调用方抛异常（参数校验除外）；`UnityWebRequest.Abort()` 只能在主线程调用。补充（W3-01/02 流式）：SSE 解析必须**按字节缓冲、遇换行整行按 UTF-8 解码**（不得按网络分块直接解码，否则汉字会乱码）；流式超时用**空闲超时**（如 30s 无新字节），不用总时长；**只在尚未输出任何内容前失败才重试**（避免半截回答重复）；取消 / 失败保留已输出内容；`DownloadHandlerScript.ReceiveData` 在非主线程回调，共享状态必须加锁。
7. **不改 `Packages/manifest.json`、`ProjectSettings/`**，除非任务明确要求且说明影响。

## 6. 什么算完成（验收标准）

- [ ] Unity Console **0 error**（新代码不引入新 warning），能编译。
- [ ] 功能有可见验证：菜单 / 窗口能打开并跑通一次；核心逻辑至少有 1 个 EditMode 测试。
- [ ] 满足上面 7 条红线（尤其 Key 安全、无占位、支持取消）。
- [ ] 有改动说明（改了什么、为什么、风险/后续项），并已 `git diff` 自检。
- [ ] 涉及脚本、调用链、配置或错误类型变更时，已同步 `docs/ARCHITECTURE.md`（时间线 / 脚本说明 / 调用流程）。
- [ ] 改动 `README.md` / `docs/images/` 时，相对链接与 4 张截图文件存在、截图无 Key 入镜（W6-03）。
- [ ] 发布 / 更新技术文章时：记录平台、规范链接（掘金用 `/post/<id>`，不要用 `/spost/` 分享短链）、发布时间；文中数字与 `README.md` / `docs/practice/` 一致；同步 README「技术文章」入口与桌面记录（W6-04）。
- [ ] 发版 / 改发布材料时：tag 打在包含 `LICENSE` 与 `docs/release/<版本>.md` 的提交上，先推 `main` 再推 tag；Release 正文与 `docs/release/<版本>.md` 同步，正文里的链接用 GitHub 绝对地址；仓库转公开 / 改可见性 / 建 Release 等对外且不可逆的操作，必须先得到九思确认（W6-05）。
- [ ] 写周复盘时：按 `docs/weekly/_template.md` 与 `week5.md` 的格式（§0 ~ §7），数据一律带来源与截至时间；发布数据快照写进 `weekN.md` 后不回改历史值，后续观察补到状态卡 / 下一周复盘；同步 `README.md` 学习进度、`docs/ARCHITECTURE.md`、Excel「进度复盘」对应行（W6-06）。
- [ ] 按任务粒度提交并推送到 `origin/main`。

## 7. 和 AI 协作时

- 给 AI 的上下文 = 相关文件 + 本文件 + 明确的验收标准；需求不清先问，不要猜着写。
- 输出偏好：**完整文件（可直接替换）+ 关键注释 + 风险与注意事项**，不要零碎补丁。
- 报错时给最小复现 + 完整报错原文；AI 修改后必须自己读 diff 再接受。

## 8. 已知坑（持续更新，W2-06 起）

- **Clash Verge 系统代理**：`verge-mihomo` 监听 7897、global 模式时，Unity 请求 `api.deepseek.com` 报 `HTTPS 证书校验失败（Unable to complete SSL connection）`；`curl` 走 7897 报 `curl: (35) schannel: failed to receive handshake`，直连正常。用 AI 助手前先关系统代理，或给 `DOMAIN-SUFFIX,deepseek.com,DIRECT` 规则。
- **GitHub 推送**：直连不稳定（`Empty reply` / 超时 / `Connection was reset`）。优先走代理 `git -c "http.https://github.com.proxy=http://127.0.0.1:7897" push origin main`；失败再清掉 `HTTP_PROXY/HTTPS_PROXY` 环境变量后加 `-c "http.https://github.com.proxy="` 直连重试。
- **Unity 日志噪音**：偶见 `Curl error 35: Cert verify failed` 与 `EditorUpdateCheck: 410`，属后台网络噪音，不影响工程与运行。
- **改文案要全量跑测试**：测试会断言错误提示文本（W2-04 把 401 提示从旧路径改指设置页时漏改 `BuildHttpErrorMessage_401_PointsToApiKey`，W2-05 全量 Run All 才发现）。
- **JsonUtility 限制**：只支持对象，数组 / 空 body 会抛 `ArgumentException`（要 try/catch 归为 `ParseError`）；DTO 字段名必须与接口 JSON 键一致，不遵守 `_camelCase`。
- **SSE 跨块与 UTF-8（W3-01）**：SSE 响应可能把一行 `data: {...}` 切在两个网络分块里，甚至切在 UTF-8 汉字三字节中间。解析必须按字节缓冲、遇到 `\n` 才把整行按 UTF-8 解码（UTF-8 多字节不会出现 `0x0A`）；`data: [DONE]` 后忽略剩余字节；流关闭时 `Complete()` 要补解析没有换行结尾的最后一行。响应里的 `model` 字段可能是服务端路由值（请求 `deepseek-chat` 实测返回 `deepseek-flash`），**不要依赖响应 `model` 做判断**，以请求配置为准。
- **流式超时、重试与取消（W3-01/02）**：流式必须用**空闲超时**（每次收到新字节重置计时，如 30s 无新字节才判超时），不能用总时长（长回答会被切断）；**仅在尚未输出任何内容前失败才重试**，否则用户会看到两段半截回答；取消 / 失败要保留已输出内容，`UnityWebRequest.Abort()` 只能在主线程（逐帧检查取消令牌后调用）；`SseDownloadHandler.ReceiveData` 在后台线程回调，事件队列和错误缓冲必须加锁。
- **token 估算与上下文截断（W3-04）**：`ContextPacker.EstimateTokens` 按 `ceil(字符 / 2)` 粗估——对代码 / 英文实测偏保守约 1.66 倍（估算 4,007 vs 服务端 `usage.prompt_tokens=2,409`），中文则可能略低估，**只用于窗口提示，不参与截断决策**；截断按 `MaxScriptChars = 8,000` 字符预算，超限时回退到最近换行（回退不越过预算一半）；截断只保留文件开头，后半方法模型看不到属预期，必须把「只发送前 N 字符、剩余 M 字符未发送」同时写进 Prompt（给模型）与窗口黄色警告（给人）。
- **嵌套 ScrollView 样式警告（W3-05）**：`EditorGUILayout.BeginScrollView(scroll, alwaysShowHorizontal, alwaysShowVertical, horizontalScrollbar, verticalScrollbar, background)` 参数顺序固定。W3-05 初版在代码块里嵌套横向 `ScrollView`，把横向样式传进纵向槽位且横向用 `GUIStyle.none`，长行出现时 DarkSkin 查找派生样式失败，Layout / Repaint 每帧刷 `Unable to find style 'horizontalscrollbardownbutton' in skin 'DarkSkin' repaint`。**外层已有纵向 ScrollView 时，不要在内部再嵌套自定义样式的 ScrollView**；当前代码块用等宽字体 + `wordWrap = true` + `CalcHeight` 自动折行（不做横向滚动条），复制仍用未折行的原始 `block.Content`。
- **改文案同步测试断言（W3-03 教训）**：测试会锁定 Prompt 关键字、错误提示、日志文案（如 `SystemPromptTests`、`AIAssistantWindowTests`、`CodeBlockParserTests`）；改 Prompt / 提示 / 日志 / 常量后同步改断言并**全量** Run All，不只跑新加的测试。
- **Unity 导入期改文件**：导入进行中反复改写脚本会偶发 `Import Error Code:(4) ... SourceAssetDB has modification time of ... while content on disk ...`，`Ctrl+R` 刷新或重启即消失，不是代码问题。
- **审查素材不放答案注释（W4-04）**：`BadExample.cs` 的「雷 N」与类头 `///` 说明已删除（33 → 26 行，4 雷：L8 `public float moveSpeed`、L14 `_target.position` 未判空、L16 每帧 `new List`、L19 每帧 `GetComponent`），**不要再加回答案注释**；改素材后同步 `docs/practice/W4-04-eval-record.md` §2 答案表并复跑评测。
- **模型输出只是候选，程序负责收卷（W4-02/03/04）**：模型输出顺序不保证（第 5 轮 14 → 19 → 16 → 8），severity 在边界会波动（雷 1 中 4 / 高 1），行号可能越界或类型不统一 → `ReviewResultParser` 逐条校验、`ReviewSeverity.Normalize` 归一、`CodeReviewResult.GetSortedIssues()` 排序、`ReviewIssueLocator.ResolveTarget` 钳制；UI 不直接信任模型顺序或原始 severity 字符串。`JsonUtility` 不能解析顶层数组，模型 JSON 走自写游标解析器，降级必须保留 `raw` 原文。
- **展示模型原文的样式关掉 `richText`（W4-03）**：模型输出可能含 `List<Vector3>` 尖括号，`GUIStyle` 开 `richText` 会被当富文本标签吞掉；问题卡片 / 代码类文本用 `richText = false` + `wordWrap = true`。
- **外部编辑器跳行依赖配置（W4-03）**：`AssetDatabase.OpenAsset(script, line)` 的跳行取决于 `Preferences > External Tools` 所配脚本编辑器（VS / Rider / VS Code 支持行号）；脚本被删 / 改名 / 0 行脚本会失败，`ReviewIssueLocator` 返回中文原因并把 `路径:行号` 写剪贴板兜底；`TryOpenAtLine` 不在 EditMode 单测里调用。
- **审查报告落盘与表格转义（W4-05）**：报告写到**项目根目录**（`Application.dataPath` 上一级）的 `review-report-yyyyMMdd-HHmmss.md` 与 `review-report.md`，不进 `Assets/`、由 `.gitignore` 的 `/review-report*.md` 忽略；UTF-8 无 BOM；「修复前」只取 `ReviewInput.Content` 原文（越界 / 空行 / 缺原文写明原因，不编造代码），「修复后」只是模型建议方向（Schema 无改后代码）；Markdown 表格单元格必须折成单行并转义竖线，否则多行建议会破版；导出 / 复制失败只写状态行 + Warning，不抛异常、不弹阻塞对话框。
- **评测期间服务端瞬时 500（W4-04）**：DeepSeek 偶发 `HTTP 500 internal_error`，评测脚本按退避重试（最多 3 次、间隔 3 秒）并记录 `attempts`；失败轮次不计为「检出 0」，重试后的有效样本才计入 5 轮。
- **生成脚本会被 `max_tokens` 截断（W5-01）**：默认 `max_tokens=1024` 对完整 Editor 工具脚本偏小，模型会在代码中间停住且 `finish_reason="length"`，旧逻辑仍按成功解析 → 用户看到「显示不全、复制出来明显错误」的半截脚本。**生成脚本请求必须传 `ScriptGenerationPrompt.MaxTokens = 4096`**；`LLMResult` 暴露 `FinishReason`（流式 / 非流式都回填，`WithAttempts` 保留），窗口把 `finish_reason == "length"` 作为截断传入 `GeneratedScriptParser.Parse(reply, truncated)` 直接判失败（不展示 / 不复制）；另用 `HasBalancedBraces`（忽略注释、普通 / 逐字 / 插值字符串与字符字面量）兜底大括号不配平的输出中断。
- **预览整段文字 + 固定高度会裁掉末尾（W5-01）**：IMGUI 里把整段代码塞进一个 `Label` 并预先估算高度，在窄窗口 / 中文折行 / 长行时会低估高度，末尾几行被裁且滚不到。代码预览与输出区代码块改为**逐行绘制**（每行一个等宽 `Label` / `LabelField`，高度由 IMGUI 按当前宽度计算），滚动区高度自适应（`Clamp(估算高度, 140, max(300, 窗高 × 0.55))`），Tab 只按 4 空格显示、复制仍用原文 `Code`。
- **生成目录与导出产物不入库（W5-01/02）**：`Assets/Editor/Generated/`（W5-02 起生成脚本的写入目录）与 `Assets/Editor/Generated.meta` 已加入 `.gitignore`；生成脚本属于本机产出，不要用 `git add -f` 把它们提交（`.meta` 正常随资源提交的规则仅适用于受控资源）。
- **生成脚本落盘必须过护栏与确认（W5-02）**：写盘只经 `GeneratedScriptWriter`——`InspectTarget` 两道护栏（字符串层拒绝绝对路径 / 盘符 / `:` / 空段 / `.` / `..` / 子目录 / 非法文件名，`Path.GetFullPath` 层确认仍在 `Assets/Editor/Generated/` 下且带分隔符比较防 `GeneratedX` 前缀混淆）；窗口按「护栏 → `EditorUtility.DisplayDialog` 确认（同名提示覆盖不可撤销、按钮「覆盖保存」）→ `TrySave` → 成功后 `AssetDatabase.Refresh()`」顺序执行；`TrySave` 的 `overwriteExisting` 只有用户确认后才传 true；保存后**不执行**生成脚本（确认框与状态行写明需从菜单手动运行）；取消 / 拒绝 / 失败都不改磁盘。
- **窗口布局：外层滚动 + 说明折叠 + 输出区固定高度（W5-02）**：窗口各区块直接堆叠且无外层滚动时，顶部约 1,200 字符的使用说明在 440 宽窗口占 500px+，会把下方「脚本生成」区（含保存按钮）挤出可见范围；底部「输出」区靠 `ExpandHeight(true)` 分剩余高度，上方内容高时被压到接近 0。修正：`OnGUI` 整体套 `BeginScrollView(_windowScroll)`；顶部只留一行流程提示，长说明放默认收起的 `Foldout`（`_showHeaderHelp`）；输出区改用固定自适应高度 `Clamp(窗高 × 0.45, 240, 520)`（内部仍可滚动）并在末尾追加 `FormatOutputBottomMarker`「—— 已到最底部（输出共 N 行 / M 字符）——」。**不要再改回 `ExpandHeight` 或把长说明默认展开。**
- **`tools` 字段用字符串拼接、请求 DTO 与响应 DTO 分开（W5-03）**：`JsonUtility` 不能嵌入原始 JSON 对象，也不能表达多态；`BuildRequestBody(..., toolsJson)` 在 `JsonUtility.ToJson(body)` 的闭合 `}` 前拼 `,"tools":<toolsJson>,"tool_choice":"auto"}`，**`toolsJson` 为 null / 空白时必须返回旧 JSON（测试逐字节锁定）**；请求仍用 `ChatMessage { role, content }`，响应单独用 `ResponseMessage { role, content, tool_calls }` + `ToolCallDto` / `ToolCallFunctionDto`——合并会导致请求体多出 `tool_calls: null`。Tool Calling 响应 `content` 为空、`finish_reason = "tool_calls"` 也是成功，成功判定不能依赖 `content` 非空。`arguments` 是 **JSON 字符串**（值里可能带空格），W5-04 解析参数时必须二次解析并做容错。
- **`tools.json` 与代码必须同步（W5-03）**：仓库根 `tools.json` 由 `EditorToolDefinitions.BuildToolsJsonFileContent()` 导出，`EditorToolDefinitionsTests.ToolsJsonFile_MatchesDefinitions` 逐字符比对；**改 `EditorToolDefinitions` 的工具名 / 说明 / 参数 / 顺序后必须重新导出 `tools.json`（UTF-8 无 BOM）**，否则全量测试失败。`set_property` 的 `property` 用 13 项枚举、`position` 用固定 3 个 number 约束，参数名固定（W5-04 执行器按同一套名字解析）。
- **W5-03 只选择不执行（W5-03）**：`EditorToolDefinition` / `EditorToolDefinitions` / `ToolCall` 与窗口「工具调用」区**不做任何场景 / 文件写操作**，`SelectToolAsync` 只非流式请求并展示工具名与参数 JSON；流式 `SendChatStreamAsync` 暂不支持 `tool_calls` 增量（`delta.tool_calls` 是分片参数，需拼接）；执行器、确认与 `Undo` 全部留给 W5-04。
- **`ToolExecutor` 是唯一改场景入口 + 每次调用一个 Undo 组（W5-04）**：只有 `ToolExecutor.Execute` 调 Unity Editor API 改场景（`GameObject` / `Transform` / `PrefabUtility.InstantiatePrefab` / `Undo.*` / `EditorSceneManager.MarkSceneDirty`）；窗口只做「弹确认框 → 调 `Execute` → 回传消息 → 展示」。每次调用 `Undo.IncrementCurrentGroup()` + `finally Undo.CollapseUndoOperations(group)` 合成一个组（创建用 `RegisterCreatedObjectUndo`、改名 / 属性用 `RecordObject`、组件用 `Undo.AddComponent`），所以批量改名一次 Ctrl+Z 整体回退。**所有校验（找对象、找组件、找预制体、解析值、检查标签）必须在 `RecordObject` / 修改之前完成**，失败路径不能留下部分修改；找不到就报错「（未做任何修改）」，不硬改、不猜名字。只操作当前激活场景（含未激活物体），不保存场景、不执行脚本、不写 Project 资源。
- **多轮工具循环、确认框与 `affected`（W5-04）**：每轮模型返回 `tool_calls` 都必须先弹 `EditorUtility.DisplayDialog`（`ToolAgentPrompt.ConfirmTitle` / `FormatConfirmMessage`），取消即终止整个流程（场景不变）；确认后把 `assistant(tool_calls)` 与每条 `tool(call_id, {"ok","tool","message","affected"})` 追加进 `ToolConversation` 再请求下一轮。**工具结果必须回传 `affected`（如改名后的新名字）**——试跑发现初版 Prompt 只让模型「一次返回多个调用」，模型第 1 轮只发 1 个 `rename_objects`，第 2 轮就因不知道新名字而直接总结停住；修正为 System Prompt「未全部完成继续调用工具」+ `MaxToolRounds = 3` 循环 + 到上限不带 `tools` 用 `SummaryPrompt + SummaryInstruction` 强制总结。`assistant.tool_calls[i].id` 与 `tool.tool_call_id` 必须一致（模型 id 缺失用 `ToolConversation.EffectiveCallId` 生成 `call_N` 兜底，两边同一个）；`arguments` 与 `tool.content` 都是 JSON 字符串（各需再转义一层）；消息拼接用字符串 + `EscapeJsonString`，不要用 `JsonUtility` 拼数组。`rename_objects` 跳过已带前缀物体（防 `Prop_Prop_Cube`）；`set_property` / `add_component` 按完整名称精确查找。
- **失败 / 异常回滚 Undo 组 + 失败不留空组（W5-05）**：`ToolExecutor.Execute` 只在成功时 `Undo.CollapseUndoOperations(undoGroup)`；工具返回失败或抛异常时 `RollbackUndoGroup(undoGroup)` → `Undo.RevertAllDownToGroup(undoGroup)`，异常前已做的部分修改被恢复，完全没改的失败调用也清掉空 Undo 组（撤销栈不留按了没反应的「AI 操作：…」记录）；回滚本身出错只打 Warning，不抛异常。异常文案为「已回滚本次改动，场景未修改」。**校验（找对象 / 组件 / 预制体、解析值、检查标签）必须在任何 `RecordObject` / 修改之前完成**。
- **未定义 tag 不抛异常，必须预校验（W5-05）**：Unity 2022 给物体赋未定义 tag（`target.tag = "NoSuchTag"`）**不抛 `UnityException`**，只在 Console 打 `Tag: xxx is not defined.` 并静默不生效——只靠 `catch (UnityException)` 会把失败误报为成功。`set_property(tag)` 改为先用 `IsTagDefined`（遍历 `UnityEditorInternal.InternalEditorUtility.tags`，含内置 `Untagged` / `MainCamera` / `Player`）校验，未定义直接失败，保留 `catch` 兜底。
- **EditMode 测试的场景与 Undo 清理（W5-05）**：Unity Test Framework 1.1.33 在整轮 EditMode 测试开始前会先打开一个未保存的 **untitled 临时场景** 并设为激活场景（`EditModeLauncher.OpenNewScene`）；此时 `SetUp` 再调 `EditorSceneManager.NewScene(..., NewSceneMode.Additive)` 会抛 `InvalidOperationException: Cannot create a new scene additively with an untitled scene unsaved.`（W5-05 初版 18 个用例全部 SetUp 失败）。做法：激活场景 `path` 为空时直接复用它当测试场景（整轮结束后框架恢复用户原场景），只有激活场景已保存时才自建 Additive 场景并在 `TearDown` 关闭；`TearDown` 只销毁测试新增根物体（跟踪 + 根快照差集），再 `Undo.ClearAll()`（**会清空用户当前撤销栈**）。撤销断言先 `Undo.FlushUndoRecordObjects()` 再 `Undo.PerformUndo()`（同一帧连续调用需要）。
- **模糊指令护栏与失败计数文案（W5-05）**：`ToolAgentPrompt.SystemPrompt` 末尾的「指令模糊、缺少对象名或无法用提供的工具完成时不要猜测、不要调用工具、直接请用户补充明确信息」是试跑后加固的，不要删；`FormatCompletedStatus(modelRounds, executedCount, failedCount = 0)` / `FormatCompletedLog` 只在 `failedCount > 0` 时追加「成功 X 个，失败 Y 个，失败调用未修改场景；成功的改动可 Ctrl+Z 撤销」，无失败保持 W5-04 原文案（测试锁定）；窗口 `RunToolAgentAsync` 在 `ToolExecutor.Execute` 返回 `!Success` 时累加 `failedCount`，完成与强制总结两个分支都要传。
- **请求参数存 EditorPrefs、每次请求前 `CreateClient`（W6-01）**：温度（0~2，默认 1.0）/ 最大 token（64~8192，默认 1024）/ 超时（1~300 秒，默认 30）由 `LLMRequestSettings` 读写 `EditorPrefs`（键 `UnityAiAssistant.Request.*`），与窗口开关同一套，**不要写进本地配置 JSON 或仓库文件**；getter 与 setter 都钳制；窗口所有请求一律经 `LLMRequestSettings.CreateClient(config)` 创建客户端，**不要在窗口里 `new LLMClient(config)`**（否则设置页参数不生效）；参数在创建客户端时快照，改设置只影响下一次请求。
- **`LLMClient` 的 `temperature` 与 `max_tokens`（W6-01）**：构造尾参 `double? temperature = null, int defaultMaxTokens = DefaultMaxTokens`，只读属性为 `Temperature` 与 **`DefaultRequestMaxTokens`**（**不要叫 `DefaultMaxTokens`**，会与常量重名导致编译错误）；`SendChatStreamAsync` / `SendChatWithMessagesAsync` 的 `maxTokens` 默认 0 表示「用客户端默认值」，< 0 抛异常；`temperature` 通过 `BuildRequestBody` / `BuildMessagesRequestBody` 的可选参数字符串拼接（**不进 `ChatRequestBody` DTO**，否则会多出 `"temperature":0`），位置在 `max_tokens` 之后、`tools` 之前，**null 时旧请求体必须逐字节不变**（测试锁定），数字用 `FormatTemperature`（不变文化，`0.7` / `1`），不要直接插值 `double`。
- **请求日志首行必须有生效参数（W6-01）**：`FormatRequestParamsLog` 输出 `temperature=0.5，max_tokens=2048，超时=60s`（未设置温度 → `temperature=未设置`），放在三条 `[LLMClient] POST` 日志**第一行**；请求体 JSON 很长（System Prompt 在前），`max_tokens` / `temperature` 在末尾，Console 列表不展开看不到——验收「有没有带参数」看第一行。另：生成脚本的 `max_tokens = max(设置值, ScriptGenerationPrompt.MaxTokens 4096)`，日志显示 4096 与设置值不同属预期。
- **窗口状态条与参数摘要（W6-01）**：`HeaderStatusKind { Ready, Busy, Error }`，文案 `就绪` / `请求中…（操作）` / `出错：原因`；每条请求链路三件套 = 开始 `SetHeaderStatus(Busy, 操作名)` → 结果 `ApplyResultHeaderStatus`（成功 / Cancelled → Ready，失败 → Error）→ `finally ResetBusyHeaderStatus()`；`_headerConfigSummary` 只在 `OnEnable` / `OnFocus` 刷新（**不要在 `OnGUI` 每帧读配置 / 文件**），从设置页切回窗口时 `OnFocus` 触发更新；改状态条文案 / 类型映射同步 `AIAssistantWindowTests.FormatHeaderStatus_*`。
- **请求用量与费用估算（W6-02）**：每次请求（五条链路：对话 / 审查 / 生成脚本 / 工具选择 / AI 操作每轮 + 强制总结轮）拿到 `result` 后、更新状态条前调用窗口 `RecordRequestUsage(场景, config.Model, result, 请求文本, result.Content)`——`RequestUsageRecord.Create` 生成记录（成功优先服务端 `usage`；成功但 prompt / completion 都为 0 时按 `ContextPacker.EstimateTokens` 2 字符 / token 粗估并置 `TokensEstimated`；失败 / 取消 token 与费用记 0，留 `ErrorKind` 与耗时），**不要**把 Key / 请求头传进记录或日志。
- **耗时只在公开 `Send*` 统计（W6-02）**：`LLMResult.DurationMilliseconds` 由 `LLMClient.SendChatAsync` / `SendChatWithMessagesAsync` / `SendChatStreamAsync` 外层用 `Stopwatch` 测整次调用（含重试与退避），经 `WithDuration` 写入；流式重试循环已抽成 `SendChatStreamWithRetryAsync`，不要在重试循环里测耗时；`WithAttempts` 必须保留 `DurationMilliseconds`（测试锁定）。
- **费用估算不是账单（W6-02）**：`RequestCostEstimator` 单价写死常量（`deepseek-chat` 输入 2 / 输出 8 元每百万 token、`deepseek-reasoner` 4 / 16，未知模型默认 2 / 8）；模型名用包含匹配（兼容代理加前后缀），未命中标「默认单价」；数字一律不变文化格式（金额 `¥` 4 位小数，耗时 `1.23s` / `1 分 5.00 秒`）；改价同步 `RequestUsageLogTests` 与 `docs/practice/W6-02-usage-cost-notes.md`。
- **请求日志在 `Logs/` 且不含密钥（W6-02）**：`RequestUsageWriter.TryAppend` 追加写 `{项目根}/Logs/ai-assistant-requests.jsonl`（UTF-8 无 BOM、目录不存在自动建；`Logs/` 已被 `.gitignore` 忽略，不入库），字段固定 `time / scenario / model / promptTokens / completionTokens / totalTokens / tokensEstimated / durationMs / attempts / success / errorKind / costCny`，**不得加入 Key / Authorization / 请求头字段**（`RequestUsageLogTests` / `RequestUsageWriterTests` 有断言锁定）；写失败只返回中文原因 + 窗口 Warning，不能抛异常影响请求；`Logs/` 下产物不要在 `git status` 里误提交。
- **窗口底部摘要固定可见（W6-02）**：`DrawUsageFooter()` 放在 `OnGUI` 外层 `ScrollView` 的 `EndScrollView()` 之后（不要塞进滚动区，否则被上方内容挤走）；只显示最近一次请求，历史看 jsonl；改摘要 / Console / JSON 文案同步 `RequestUsageLogTests`。
- **README 图片文件名固定、按名引用（W6-03）**：`docs/images/01-main-window.png` / `02-tool-confirm.png` / `03-tool-summary.png` / `04-generate-script.png` 与仓库 `README.md` 的引用一一对应，换图**同名覆盖**，不要只改 README 不改文件名；新增 / 替换截图后同步 `docs/images/README.md` 的「当前入库截图」表（画面与尺寸）。截图必须是 Unity 2022.3.17f1c1 实机并人工复核脱敏：不出现 API Key、`%APPDATA%` 配置文件、无关窗口，设置页 Key 输入框必须为空；整屏 1920×1030（当前 01/03/04）与对话框特写（02 为 454×209）都可直接用，单张 ≤ 500 KB。
- **README 数字与实现口径必须一致（W6-03）**：首页写死的数字（测试 **556**、功能 **14 项**、评测 **4 雷 5 轮全中 / 行号 20/20 / 误报 0**、生成脚本 3 个需求编译 0/0、工具选择 5/5、端到端 5 条指令 5/5、费用单价 chat 2/8 与 reasoner 4/16）改动时必须同步 `README.md`、`docs/ARCHITECTURE.md` §2 / §7.7、`AGENTS.md` 与 `docs/practice/` 对应记录；README 面向陌生人，详细过程留在 `docs/weekly/` 与 `docs/practice/`，不要把学习日志堆回首页；改完后自查相对链接与 `docs/images/` 文件存在性。
- **README 架构图是 Mermaid，不另存图片（W6-03）**：`README.md` 的 `flowchart LR` 靠 GitHub 原生渲染，节点标签带引号；更细的调用流程以 `docs/ARCHITECTURE.md` 为准，改分层 / 模块职责时同步图里的子图（窗口层 / 核心层 / 本地存储 / 外部节点）与图下「一次执行 AI 操作怎么走」。
- **技术文章链接与数字口径（W6-04）**：掘金文章规范链接是 `https://juejin.cn/post/7725440102507905051`（`/spost/<id>` 是分享短链，桌面浏览器打开 404），README / 记录 / 分享一律用 `/post/`；正文源稿在 `docs/articles/w6-04-technical-article.md`、发布步骤在 `docs/articles/w6-04-publish-guide.md`；文中数字（556 测试、4 雷 5 轮 4/4、行号 20/20、误报 0、3 个生成脚本 89 / 88 / 113 行、单价 chat 2/8 与 reasoner 4/16）必须与 README / `docs/practice/` 保持一致，改数字时文章与仓库同步；实际发布版配 2 张图（01 / 03），草稿中的 02 确认框图未上传（验收「配 2 张图」已达标，如需补齐在第四节「真正的坑在安全闭环：」后插入）；仓库已于 W6-05 转公开，文末 GitHub 链接对读者生效。
- **发版与 Release（W6-05）**：v1.0 tag 为 `v1.0`（annotated），打在发布材料提交上；`docs/release/v1.0.md` 是 GitHub Release 正文的源稿，两边保持一致；Release 页面里的链接一律用 `https://github.com/StrangeHeart/unity-ai-editor-assistant/blob/v1.0/...` 绝对地址与 `raw.githubusercontent.com/.../v1.0/...` 图片地址（相对链接在 Release 页会失效）。转公开前用 `git grep` 扫 `sk-` / `C:/Users` / 邮箱 / 大文件，确认 `Logs/`、`review-report*.md`、`Assets/Editor/Generated/` 未入库。**演示视频 W6-05 复核仍暂不录**（不阻塞验收，按 `docs/demo/README.md` 需要时补录；补录后把链接补到 README 与 Release Notes，不移动已发布 tag）。
- **周复盘与发布数据口径（W6-06）**：周复盘放 `docs/weekly/weekN.md`（week1 ~ week6），结构沿用 `_template.md` + `week5.md`（§0 本周三行 → §1 一句话结论 → §2 任务与产出 / 关键数字 → §3 最大收获 → §4 卡点与解决 → §5 下周调整 → §6 需要 AI / 计划调整 → §7 验收对照；第 6 周另加 §8 发布数据、反馈与下周决定）；**不统计工时**，只记每日用时在本地 `笔记/每日记录.md`。发布数据必须带**截至时间 + 来源**（GitHub API：star / fork / watch / open issues / license / traffic / Release；`git ls-files` / `git rev-list --count`；掘金页面）：GitHub traffic 为最近 14 天且含自检访问、有延迟；掘金前台**不显示**阅读 / 点赞 / 收藏 / 评论，只能在创作中心看（留给九思 24h 后补录，**不编数字**）。刚发布（几十分钟）的 0 数据是样本不足，不能推出结论——先定 24h / 72h 观察节点与阈值。`week6.md` 里的发布数据是 **2027-01-01 21:30 的静态快照**，后续观察值补到状态卡 / `week7.md`，不回改历史快照；第 7 周决定（按原计划做 AI NPC 对话 Demo）与备选触发条件写在 `week6.md` §8，若后续切换路线在 `week7.md` 说明原因。

---

## 9. 评测基线（W4-04 起）

- **评测素材**：`Assets/Scripts/Test/BadExample.cs`（26 行 / 673 字符；4 雷：L8 `public float moveSpeed` 命名与可见性、L14 `_target.position` 未判空、L16 `Update` 每帧 `new List<Vector3>`、L19 `Update` 每帧 `GetComponent<Rigidbody>`；L22 `MovePosition` 为素材自带的额外可优化点，不属 4 雷）。答案表与评分口径见 `docs/practice/W4-04-eval-record.md`。
- **当前基线**（2026-12-29，`deepseek-chat`，`ReviewPrompt.System` 1,145 字符，`stream=false`、`max_tokens=1024`，5 次）：
  - 平均检出率 **100%**（20 / 20 格，每轮 4/4；验收线「至少检出 2 个」）；
  - 行号准确率 **100%**（20 / 20 精确，无 ±1、无越界）；
  - 误报 **0**（5 轮共 21 条问题中 0 条误报）、额外合理建议 1 条（第 4 轮 L22）、解析降级 0、重复 0；
  - severity：雷 3 高 5/5、雷 1 中 4 / 高 1、雷 2 中 5/5、雷 4 低 5/5；
  - 服务端 `prompt_tokens=852`（估算 1,020，约 1.2 倍保守）；`completion_tokens` 208 ~ 291。
- **何时必须复跑**：改 `ReviewPrompt.System` / `ReviewResultParser` 容错规则 / `ReviewSeverity` 归一 / 换模型 / 改 `max_tokens` 后，用同一素材（`1494d74` 版）按 `W4-04-eval-record.md` §3 口径跑 5 次，对照「检出率 / 行号 / 误报 / 降级」四项，不凭感觉说「变好了」。
- **局限**：单文件 26 行、单模型、默认温度、5 次；只代表「显式性能 / 空引用 / 命名」类问题的小文件基线，不能推断大文件或其他模型；严重度在边界会波动，UI 依赖 `GetSortedIssues()` 程序排序；评测数据由离线脚本调用与窗口相同的 Prompt / 解析器 / 请求体得到（窗口手工复现步骤见记录 §8）。

---
_变更记录：v0.0 项目初始化草稿（2026-12-15）→ v0.1 补全环境、命名、目录边界、红线与验收（2026-12-17）→ v0.2 更新 Key 存储与三级优先级、网络红线（http/https、禁止重定向、失败转 LLMResult、Abort 主线程）、测试全量要求、新增「已知坑」（2026-12-22，W2-06）→ v0.2 补充 `docs/ARCHITECTURE.md` 目录与验收同步项（2026-12-22）。→ v0.3 补充 SSE 流式红线（按字节缓冲整行 UTF-8 解码、空闲超时、仅未输出前重试、取消保留内容、回调加锁）、已知坑新增 SSE 跨块、流式重试、token 粗估 / 上下文截断、嵌套 ScrollView 样式警告、改文案同步测试、导入期改文件→ v0.4 新增 §9 评测基线（W4-04）、已知坑新增答案注释、模型输出需程序归一排序、`richText = false`、报告落盘与表格转义、评测期 500 重试、外部编辑器跳行（2026-12-29，W4-06）→ v0.5 测试数 280 → 339，已知坑新增生成脚本 `max_tokens` 截断与 `finish_reason`、代码预览逐行绘制、生成目录不入库（2026-12-30，W5-01）→ v0.6 测试数 339 → 361，已知坑新增生成脚本落盘护栏与确认框、窗口外层滚动 / 说明折叠 / 输出区固定高度与底部提示（2026-12-30，W5-02）→ v0.7 测试数 361 → 411，已知坑新增 `tools` 字段拼接与响应 DTO 分离、`tools.json` 与代码同步、W5-03 只选择不执行（2026-12-30，W5-03）→ v0.8 测试数 411 → 469，已知坑新增 `ToolExecutor` 唯一改场景入口 + 每调用一个 Undo 组、多轮工具循环与确认框、`affected` 与 `tool_call_id` 配对（2026-12-30，W5-04）→ v0.9 测试数 469 → 489，已知坑新增失败 / 异常回滚 Undo 组、未定义 tag 预校验、EditMode 测试运行器临时场景与 Undo 清理、模糊指令护栏与失败计数文案（2026-12-31，W5-05）→ v1.0 第 5 周 W5-01 ~ W5-06 全部完成（测试 280 → 489，含 W5-06 周复盘 `docs/weekly/week5.md` / demo v1 脚本 `docs/demo/README.md` / README 功能清单草稿 / `AGENTS.md` v1.0；第 6 周起进入作品化阶段）（2026-12-31，W5-06）→ v1.1 测试数 489 → 519，新增已知坑：请求参数存 EditorPrefs + `CreateClient`、`DefaultRequestMaxTokens` 命名与请求体 `temperature` 拼接、请求日志首行参数摘要（`FormatRequestParamsLog`）、窗口状态条与参数摘要刷新时机（2026-12-31，W6-01）→ v1.2 测试数 519 → 556，新增已知坑：请求用量记录（usage 优先 / 字符粗估 / 失败记 0）、耗时只在公开 `Send*` 统计（`WithDuration` / `SendChatStreamWithRetryAsync`）、费用估算单价表（非账单）、请求日志 `Logs/ai-assistant-requests.jsonl` 不含 Key、窗口底部用量区固定可见（2027-01-01，W6-02）→ v1.3 第 6 周 W6-03 完成：`README.md` 重写为项目叙事（30 秒看懂 / 4 张实机截图 / 功能清单 14 项 / Mermaid 架构图 / 三步安装 / 4 个示例 / 已知限制 / Roadmap）、新增 `docs/images/` 截图与 `docs/images/README.md`、`docs/practice/W6-03-readme-notes.md`；新增已知坑：README 图片文件名固定并按名引用、README 数字与实现口径一致、架构图用 Mermaid（2027-01-01，W6-03）→ v1.4 第 6 周 W6-04 完成：技术文章掘金发布（规范链接 `/post/7725440102507905051`）、新增 `docs/articles/` 源稿与发布指南、README「技术文章」入口、新增技术文章链接与口径已知坑（2027-01-01，W6-04）→ v1.5 第 6 周 W6-05 完成：新增 MIT `LICENSE`、`docs/release/v1.0.md`、tag `v1.0`、仓库转公开并发布 GitHub Release；README 补许可证与发布入口；验收新增「发版 / 改发布材料」项，已知坑新增「发版与 Release」（tag / 绝对链接 / 转公开前扫描 / 视频暂不录）（2027-01-01，W6-05）→ v1.6 第 6 周 W6-06 完成：新增 `docs/weekly/week6.md`（第 6 周复盘：发布数据快照 + 24h / 72h 观察口径 + 第 7 周决定「按原计划做 AI NPC 对话 Demo」）；`README.md` 学习进度 6/6、Roadmap 与 `docs/weekly/` 导航；Excel「进度复盘」第 9 行写入；验收新增「写周复盘时」，已知坑新增「周复盘与发布数据口径」（2027-01-01，W6-06）。_
