# W4-01 审查输入准备（读取选中脚本 + 带行号文本）记录

> 日期：2026-12-29 ｜ 对应代码：`920e97f` ｜ 任务：第 4 周 · W4-01「读取选中脚本并准备审查输入」

## 一、这一步要解决什么

代码审查要让模型指出「第 N 行有什么问题」，前提是发给模型的上下文**带行号且可核对**：

1. 从 Project 窗口选中项取路径、读**全文**（不截断）；
2. 转成带行号的文本，每行 `N | 原文`；
3. 界面显示文件名 / 总行数 / 字符数（含带行号后的长度与 token 粗估），未选中时给友好提示；
4. 点按钮或菜单时 Console 打印路径与行数，作为验收依据。

本步**只准备审查输入、不发网络请求**；审查 Prompt 与输出 Schema 在 W4-02 做。

## 二、实现要点

### 1. 新增 `Assets/Editor/Core/ScriptReviewInput.cs`

| 方法 / 成员 | 作用 |
|---|---|
| `NormalizeNewLines(text)` | `\r\n` 与单独的 `\r` 统一为 `\n`，null 按空串 |
| `CountLines(text)` | 行数口径：空文本 0 行；末尾换行不额外算一行（`"a\nb\n"` → 2 行）；中间空行照常算；`"\n"` → 1 行 |
| `BuildNumberedContent(text)` | 每行 `N | 原文`；行号按总行数位数右对齐（1~9 行宽 1，10~99 行宽 2）；空行只写 `N |`（不留尾随空格）；保留 Tab / 缩进，不改写代码 |
| `Prepare(assetPath, sourceText)` | 纯函数：归一化换行 + 拆文件名 + 生成带行号文本，返回 `ReviewInput` |
| `ReviewInput` | 只读视图：`AssetPath` / `FileName` / `Content`（归一化后的原文）/ `NumberedContent` / `LineCount` / `CharCount` / `NumberedCharCount` / `EstimatedTokens`（复用 `ContextPacker` 的 2 字符 ≈ 1 token 口径）/ `ExceedsBudget`（带行号后 > 8,000 字符） |
| `FormatSummary(input)` | 窗口摘要：路径 + 文件名 / 总行数 / 字符数 / 带行号后字符数与 token；超预算追加黄色提示 |
| `FormatLog(input)` | Console 验收日志：`[AI 助手] 审查输入：…；文件名 …；总行数 … 行；字符数 … 字符；带行号后 … 字符（约 … tokens）。` |
| `BuildPreview(input, maxLines = 10)` | 窗口折叠预览：前 10 行 + `…（其余 X 行未显示，共 Y 行）`；空文件返回 `（空文件，0 行）` |
| `TryReadSelectedScript(out input, out error)` | Unity API 入口：复用 `ContextPacker.TryReadSelectedScriptText` 读盘，失败原因与 W3-04 完全一致（未选中 / 场景对象 / 文件夹 / 非 .cs / 读取失败） |

### 2. `ContextPacker.cs` 抽共用读取

把原先 `TryReadSelectedScript` 里「校验选中项 → 读盘全文」抽成 `internal static bool TryReadSelectedScriptText(out assetPath, out source, out error)`：

- `ContextPacker.TryReadSelectedScript` 先拿全文再 `Pack`（行为与错误文案不变）；
- `ScriptReviewInput.TryReadSelectedScript` 先拿全文再 `Prepare`（不截断，审查要全文）。

两处共用一套校验顺序与中文错误提示，避免以后改文案两边不一致。

### 3. 窗口入口（`AIAssistantWindow.cs`）

- **审查输入区**（`DrawReviewInputArea`，位于输入区与操作栏之间）：随 `Selection.selectionChanged` 自动刷新；
  - 选中 `.cs`：Info（超预算则 Warning）HelpBox 显示 `FormatSummary`；下方折叠「预览带行号文本（前 10 行）」，展开显示 `BuildPreview`；
  - 选不中：黄色 HelpBox `审查输入：{原因}`。
- **按钮**：「审查选中脚本」（请求中禁用）→ `PrepareReviewInput()`：重新读盘刷新缓存 → 成功 `Debug.Log(FormatLog)`，失败 `Debug.LogWarning("[AI 助手] 无法准备审查输入：…")` → `Repaint()`。
- **菜单**：`Tools/AI 助手/审查选中脚本` → `OpenWindow().PrepareReviewInput()`，不打开窗口也能一步完成。
- `Open()` 内部复用 `OpenWindow()`（返回窗口实例）；`minSize` 调整为 440 × 460，给新增区块留高度。

## 三、实测数据（BadExample.cs）

对 `Assets/Scripts/Test/BadExample.cs` 离线 / Unity 实测一致：

```
[AI 助手] 审查输入：Assets/Scripts/Test/BadExample.cs；文件名 BadExample.cs；总行数 33 行；字符数 1,072 字符；带行号后 1,231 字符（约 616 tokens）。
```

带行号预览前 6 行：

```
 1 | using System.Collections.Generic;
 2 | using UnityEngine;
 3 |
 4 | namespace UnityAiAssistant.Test
 5 | {
 6 |     /// <summary>
…（其余 27 行未显示，共 33 行）
```

（33 行 → 行号宽度 2，所以第 1 行前缀是 ` 1 | `，`2 |` 这种空行不带尾随空格。）

## 四、验收步骤与结果（2026-12-29，九思在 Unity 中验证通过）

1. Ctrl+R 刷新：Console **0 error / 0 warning**；
2. Test Runner → EditMode → Run All：**146 passed**（原 116 + 新增 `ScriptReviewInputTests` 30 个）；
3. 选中 `Assets/Scripts/Test/BadExample.cs`，打开 `Window/AI 助手`：审查输入区显示 `文件名：BadExample.cs ｜ 总行数：33 行 ｜ 字符数：1,072 字符 ｜ 带行号后：1,231 字符（约 616 tokens）`；展开折叠能看到带行号文本；
4. 点「审查选中脚本」或菜单 `Tools/AI 助手/审查选中脚本`：Console 输出上面的 `[AI 助手] 审查输入：…` 日志；
5. 取消选中（或选文件夹 / 非 `.cs`）：窗口黄色提示原因；点按钮 Console 打 Warning `[AI 助手] 无法准备审查输入：…`。

> 注意：`BadExample.cs` 是 W4-01/W4-04 的评测素材（4 个雷：每帧 `new List`、每帧 `GetComponent`、`_target` 未判空、`public float moveSpeed`），每处带「雷 N」注释——**发给模型审查前要先去注释**（W4-04 做）。

## 五、设计取舍与边界

| 事项 | 取舍 | 原因 |
|---|---|---|
| 截断 | 审查输入**不截断**，超 8,000 字符只提示 | 审查要全文才能给可信行号；截断策略（按方法选段 / 分段 / 提示用户）留到 W4-02 设计审查 Prompt 时再定 |
| 预算口径 | `ExceedsBudget` 按**带行号后文本**长度判断（不是原文字符数） | 带行号文本才是真正发给模型的内容，更接近 token 成本 |
| 行号分隔符 | `N | 原文`（右对齐，空行 `N |`） | 模型与人都能一眼对上编辑器行号；空行不留尾随空格，方便 diff / 复制 |
| 与 W3-04 的关系 | 不修改 `ContextPacker` 的打包口径，只抽共用读盘 | W3-04「对话附脚本」有 8,000 预算截断的既有验收与 24 个测试，不能因审查改坏 |
| 入口 | 窗口按钮 + `Tools/AI 助手/审查选中脚本` 菜单 | 验收要求「点菜单或按钮看 Console 打印路径和行数」，两种都直接可用 |
| 未选中体验 | 黄色 HelpBox 提示原因，不弹模态框、不抛异常 | 与 W3-04 风格一致：失败给可读原因，不阻塞操作 |

## 六、下一步

- W4-02：设计审查 Prompt 与输出 Schema（固定审查项：GC/内存、空引用、性能、命名与可读性、Unity 生命周期、热更边界；要求返回 JSON 数组，字段 `line / severity / issue / suggestion`；失败时降级纯文本）。审查 Prompt 的代码块直接使用 `ReviewInput.NumberedContent`，模型输出的 `line` 即对应这里的行号。

> 后续变化（W4-02）：按钮 / 菜单入口由 `PrepareReviewInput()`（只准备输入、不发请求）改为 `ReviewSelectedScript()`（发起审查请求并解析），`RefreshReviewInput()` 保留；详见 `docs/practice/W4-02-review-prompt-notes.md` 与 `docs/ARCHITECTURE.md` §6.12。
