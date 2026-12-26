# W3-05 输出区代码块与一键复制：实现记录与验收

> 日期：2026-12-26 ｜ 相关代码：`Assets/Editor/Core/CodeBlockParser.cs`、`Assets/Editor/UI/AIAssistantWindow.cs`
> 目标：回复里的 ` ``` ` 代码块单独用等宽字体显示、视觉上明显区分，并可一键复制到剪贴板。

## 1. 实测验收（Unity 2026-12-26）

验证问题（选中脚本 + 勾选「使用 System Prompt」）：
`写一个 Editor 菜单项，把选中文件夹下所有 .cs 文件按行数倒序列出来`

| 验收项 | 结果 |
|---|---|
| 编译 / Console | 0 error、0 warning（修复后不再刷 `horizontalscrollbardownbutton`） |
| Test Runner → Run All | **116 passed**（W3-05 新增 `CodeBlockParserTests` 18 个 + `AIAssistantWindowTests` 2 个） |
| 代码块显示 | 代码块带 helpBox 背景与标题栏（如 `C# 代码块 #1 · N 行 · N 字符`），正文为系统等宽字体（Consolas / Menlo 等） |
| 长行处理 | 长行在代码块内自动折行显示（`wordWrap = true`，高度由 `CalcHeight` 按可用宽度预先算出），**没有横向滚动条**，不再刷警告 |
| 复制按钮 | 标题栏右侧「复制代码」→ 写入 `EditorGUIUtility.systemCopyBuffer`，按钮 1.5 秒内显示「已复制 ✓」后恢复 |
| 复制内容 | 只有代码正文（不含 ` ``` ` 围栏行与语言标记）；Tab 在显示时按 4 个空格对齐，复制仍为原始字符 |
| Console 日志 | `[AI 助手] 已复制代码块 #1（C#，N 字符）到剪贴板。` 与 `[AI 助手] 输出区代码块：共 1 个代码块（均已闭合），共 N 字符。` |

> 说明：当前版本不做语法高亮、不做横向滚动（原因见 §2「滚动视图踩坑」）；空代码块显示占位提示并禁用复制按钮。

## 2. 实现要点

| 环节 | 做法 | 原因 |
|---|---|---|
| 分段解析 | 新增 `CodeBlockParser.Parse(output)`：逐行扫描，行 `Trim` 后以 ` ``` ` 开头视为起始围栏（其后为语言标记），代码块内整行 `Trim` 后**恰好等于** ` ``` ` 才算闭合；产出 `OutputSegment`（`IsCode` / `Content` / `Language` / `IsClosed` / `LineCount`） | 纯字符串逻辑、不依赖 Unity API，便于单测；结束围栏后若还带文字不算闭合，避免误切 |
| 流式未闭合块 | 起始围栏后直到文本结束都没有结束围栏 → 返回 `IsClosed = false` 的代码段，同样等宽渲染并可复制已收到部分 | 流式逐字输出时代码块立即可读、可复制；被停止 / 截断时已收到内容仍保持代码块形态 |
| 行内反引号 | 只有行首（允许缩进）的 ` ``` ` 触发；行内如「放在 ` ```csharp ` 代码块中」不触发 | 避免说明文字里提到围栏就误分段 |
| 换行归一 | 每行去掉末尾 `\r`，代码正文用 `\n` 连接且无末尾换行 | 复制出来可直接粘贴；CRLF 输出不乱码、不多空行 |
| 展示与复制分离 | 显示用 `displayCode = code.Replace("\t", "    ")`，复制用原始 `block.Content` | 界面里 Tab 对齐好看；剪贴板里保留原始缩进字符 |
| 等宽字体 | `Font.CreateDynamicFontFromOSFont` 按候选列表取系统等宽字体（Consolas / Cascadia Mono / Menlo / Monaco / DejaVu Sans Mono / Courier New），失败记 Warning 并回退编辑器默认字体 | 不引入字体资源文件；进程级静态缓存，避免重开窗口重复创建；失败不影响复制 |
| 代码配色 | `GetCodeStyle()` 基于 `EditorStyles.label` 复制，字号 12、`wordWrap = true`、`richText = false`，按 `EditorGUIUtility.isProSkin` 设置浅 / 深文字色 | 深浅主题都可读；`richText = false` 防止代码里的 `<...>` 被当作富文本标签吞掉 |
| 高度计算 | `availableWidth = Max(120, currentViewWidth - 96)`；`codeHeight = codeStyle.CalcHeight(displayCode, availableWidth) + 10`；`LabelField(displayCode, codeStyle, GUILayout.Height(codeHeight))` | 在高度上留 10px 余量，避免末行被裁掉；按略窄宽度估算偏保守 |
| 复制反馈 | 记录 `_copiedCodeIndex` 与 `_copiedFlashUntil = timeSinceStartup + 1.5`；`EditorApplication.update` 订阅仅在提示过期时清除状态并 `Repaint()` 一次；`OnDisable` 取消订阅 | 不需要每帧重绘整窗；按钮文案「复制代码」↔「已复制 ✓」 |
| 输出区渲染 | `AppendOutput` 每次追加后重新 `CodeBlockParser.Parse(_outputText)` 存入 `_outputSegments`；`DrawOutputArea` 按片段顺序绘制，代码片段调 `DrawCodeBlock`，普通文本 `Trim('\n')` 后仍用 `EditorStyles.wordWrappedLabel` | 文本量小、每帧重解析成本可忽略；普通文本仍原样保留 |
| 缓存清理 | `OnEnable` 重新解析一次（窗口关闭再打开时恢复分段）；`Clear()` 清空分段与复制提示 | 避免重开窗口后 `_outputSegments` 为空却不重建 |
| 验收日志 | 成功后 `Debug.Log($"[AI 助手] 输出区代码块：{CodeBlockParser.DescribeCodeBlocks(result.Content)}。")`；复制时 `FormatCopyLog(index, block)` | 一眼核对识别到几个代码块、是否闭合、字符数，与输出区视觉对照；测试锁定日志文案 |

### 滚动视图踩坑（W3-05 验证期）

初版在 `DrawCodeBlock` 里嵌套了一层 `EditorGUILayout.BeginScrollView` 试图做横向滚动，参数写成：
`BeginScrollView(scroll, alwaysShowHorizontal: false, alwaysShowVertical: true, horizontalScrollbar: GUIStyle.none, verticalScrollbar: GUI.skin.horizontalScrollbar, background: GUIStyle.none)`。

- 横向滚动条样式被传进了纵向槽位，且 `alwaysShowHorizontal = false`、横向样式却是 `GUIStyle.none`；长行需要横向滚动时 Unity 在 DarkSkin 下查找派生样式 `horizontalscrollbardownbutton` 失败，Layout / Repaint 每帧输出 `Unable to find style 'horizontalscrollbardownbutton' in skin 'DarkSkin' repaint`。
- 修复：删除嵌套 ScrollView 与 `_codeScrollPositions` 缓存，改为等宽字体自动折行（`wordWrap = true` + `CalcHeight`）。**外层已有纵向 ScrollView，不要再在代码块里嵌套自定义样式的 ScrollView。**
- 连带删除了不再使用的 `CodeBlockParser.FindLongestLine` 及其测试（测试数 117 → 116）。

## 3. 验证步骤（复现）

1. Unity 中 `Ctrl+R` 刷新，Console 应为 0 error、0 warning。
2. `Window → General → Test Runner` → `EditMode` → `Run All`，应为 **116 passed**。
3. 先关闭 Clash Verge 系统代理；打开 `Window/AI 助手`，勾选「使用 System Prompt」；在 Project 选中一个 `.cs` 脚本（可选）。
4. 发送：`写一个 Editor 菜单项，把选中文件夹下所有 .cs 文件按行数倒序列出来`。
5. 检查输出：
   - 代码块有 helpBox 背景和标题栏（语言 / `#N` / 行数 / 字符数；流式中未闭合时追加 ` · 未闭合`）；
   - 正文为等宽字体，长行自动折行，不出现横向滚动条，Console 不刷警告；
   - 点击「复制代码」→ 按钮短暂显示「已复制 ✓」；粘贴到脚本 / 编辑器是纯代码（没有 ` ``` ` 围栏与 `csharp`）；
   - Console 出现 `[AI 助手] 已复制代码块 #1（C#，N 字符）到剪贴板。` 与 `[AI 助手] 输出区代码块：共 1 个代码块（均已闭合），共 N 字符。`。
6. 流式输出到一半时观察：代码块实时以等宽显示，未闭合也可复制已收到部分；点「停止」后已收到代码仍保留且可复制。
7. 点「清空」→ 输出区回到「（尚无输出）」，复制提示状态清空。

## 4. 已知边界与后续

- **不做语法高亮**：只做等宽 + 分区 + 复制，符合 W3-05「不必一步做到 Markdown 完美」；后续可接入简单关键字着色（`richText = true` 时注意转义 `<`、`>`）。
- **只识别三反引号围栏**：`~~~` 围栏、嵌套围栏、围栏后带语言参数（如 ` ```csharp title=x`）不支持；语言标记只认常见别名（`cs` / `c#` / `csharp` → C# 等），未知语言原样显示。
- **无横向滚动**：长行折行显示，不保留原始行内列对齐；这是为避免嵌套 ScrollView 样式警告而做的取舍，复制不受影响。
- **空代码块**：刚输出起始围栏（流式下一帧还没到正文）或空闭合块显示占位，复制按钮禁用。
- **重复代码块编号**：编号按输出区当前顺序从 1 开始，清空 / 新回复后重新计数；一次回复里多个代码块按出现顺序 `#1、#2…`。
- **字体回退**：极少数没有上述系统等宽字体的环境会用编辑器默认字体，视觉区分仍由 helpBox 与标题栏保证。
