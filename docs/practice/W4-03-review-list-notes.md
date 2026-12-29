# W4-03 审查结果列表 UI 与定位（可点击卡片 + AssetDatabase.OpenAsset + 复制）记录

> 日期：2026-12-29 ｜ 对应代码：`e839aba` ｜ 任务：第 4 周 · W4-03「审查结果列表 UI 与定位」

## 一、这一步要解决什么

W4-02 已经能把模型回复解析成 `CodeReviewResult`（结构化问题列表，带行号 / 严重度 / 问题 / 建议）并缓存在 `_lastReviewResult`，但用户看到的还只是输出区里的一堆文本。W4-03 要让审查结果**可操作**：

1. 把问题按严重度排序（高 → 中 → 低、同行号升序）显示成窗口里的**问题列表**（每条含行号 / 问题 / 建议）；
2. 点击条目（或右侧「定位」）**打开对应脚本并跳转到那一行**；
3. 每条问题可**一键复制**（路径:行号 + 严重度 + 问题 + 建议）到剪贴板；
4. 行号越界、脚本被删 / 改名、外部编辑器打不开、解析降级、0 条问题等边界都有明确提示，不抛异常、不卡 UI。

## 二、实现要点

### 1. 新增 `Assets/Editor/Core/ReviewIssueLocator.cs`（294 行）

纯逻辑与唯一 Unity API 调用点分离：

| 成员 | 作用 |
|---|---|
| `FirstLine = 1` | 行号从 1 起（与 `ScriptReviewInput` 的带行号文本 `N \| 原文` 一致） |
| `LineTarget`（readonly struct） | 一次定位解析结果：`RequestedLine`、`TargetLine`、`ScriptLineCount`、`Clamped`、`OutOfRange`、`CanLocate`（`TargetLine >= 1`） |
| `ResolveTarget(requestedLine, lineCount)` | 行号在 `[1, lineCount]` 内原样返回；大于总行数钳制到**最后一行**并标记 `Clamped/OutOfRange`；小于 1 钳制到第 1 行（防御性）；脚本 0 行返回 `TargetLine = 0`、`CanLocate = false`，不抛异常 |
| `FormatLocation(path, line)` | `Assets/Scripts/Test/BadExample.cs:9`；行号无效时只返回路径 |
| `FormatSeverityTag(severity)` | `【高】` / `【中】` / `【低】`；无法识别保留原文 `【…】`，空白为 `【未分级】` |
| `FormatIssueCardText(issue, scriptLineCount)` | 卡片三行文本：`【高】第 9 行`（越界追加 `（超出脚本范围，共 33 行）`）+ `问题：…` + `建议：…`；**纯文本不用富文本**（模型输出的 `List<Vector3>` 尖括号不会被当标签解析） |
| `FormatIssueClipboardText(path, issue)` | 剪贴板文本：`路径:行号 【严重度】\n问题：…\n建议：…` |
| `FormatCopyIssueLog(path, issue)` | `[AI 助手] 已复制问题到剪贴板：Assets/…/BadExample.cs:9 【高】（N 字符）。` |
| `FormatLocateStatus(path, target)` | 列表下方的定位状态：正常 `已定位：BadExample.cs 第 9 行（已调用 AssetDatabase.OpenAsset 在外部脚本编辑器打开）。`；钳制时注明 `请求第 44 行超出脚本总行数 33，已改为最后一行`；空脚本 `无法定位：脚本总行数为 0。` |
| `FormatLocateLog(path, target)` | Console 验收日志：`[AI 助手] 已定位问题：Assets/…/BadExample.cs:9（第 9 行），已调用 AssetDatabase.OpenAsset 在外部脚本编辑器打开。`；钳制时带上原行号与目标行号；空脚本 `定位问题失败：…` |
| `FormatLocateFailedLog(path, line, error)` | `[AI 助手] 定位问题失败：{原因}（Assets/…/BadExample.cs:12）；已把位置复制到剪贴板，可手动跳转。` |
| `TryOpenAtLine(path, requestedLine, lineCount, out target, out error)` | 唯一 Unity API 依赖点：`ResolveTarget` 钳制 → `AssetDatabase.LoadAssetAtPath<MonoScript>` → **`AssetDatabase.OpenAsset(script, target.TargetLine)`**（公开 API，1 起，按 External Tools 设置的脚本编辑器打开并跳行）；失败返回 false + 中文原因（路径为空 / 找不到脚本资源 / 编辑器未能打开 / 异常），不向外抛 |

> 为什么用 `AssetDatabase.OpenAsset(Object, int)` 而不是 `UnityEditorInternal` 的内部接口：公开 API 在 Unity 2022.3 存在且有 XML 文档签名（`AssetDatabase.OpenAsset(UnityEngine.Object, int lineNumber)`），升级不易失效；`OpenAsset` 返回值是 `bool`，可用来区分「打不开」并走剪贴板兜底。

### 2. `AIAssistantWindow.cs`（1105 → 1369 行）

- **新增字段**：
  - `_sortedReviewIssues`（`List<ReviewIssue>`）：排序结果缓存（审查成功时 `review.GetSortedIssues()` 算一次，`OnGUI` 直接遍历，不每帧重新排序分配）；
  - `_reviewIssueScroll`：问题列表滚动位置；新审查 / 清空回顶；
  - `_lastLocateStatus`：最近一次定位的结果提示（显示在问题列表下方）；
  - `_isReviewing`：审查请求进行中（用于列表区显示「正在审查…」而不是「尚无审查结果」）；
  - `_copiedIssueIndex` / `_copiedIssueFlashUntil`：问题「复制」按钮 1.5 秒「已复制 ✓」提示状态（与 W3-05 代码块复制区分开）；
  - `_issueCardStyle`：问题卡片按钮样式（`new GUIStyle(GUI.skin.button)` + `wordWrap = true` + `richText = false` + `UpperLeft` + 字号 12 + `CalcHeight` 预计算高度）。
- **新增「审查结果（W4-03）」区**（`OnGUI` 中位于 `DrawActionBar()` 与 `DrawOutputArea()` 之间）：
  - 无结果：灰色小字提示「尚无审查结果：选中 .cs 后点击「审查选中脚本」…」；请求中显示「（正在审查，完成后在此显示问题列表…）」；
  - 解析降级：黄色 HelpBox「结构化解析失败（原因），已按纯文本显示在下方输出区；无法生成可点击问题列表…」；
  - 0 条：蓝色 HelpBox「审查完成：BadExample.cs 未发现问题（模型返回空数组 []）。」；
  - 有 N 条：标题行 `BadExample.cs：共 N 条问题，按严重度（高 → 中 → 低、同行号升序）排序。点击条目或「定位」打开脚本并跳到对应行；「复制」写入剪贴板。` + `VerticalScope(helpBox)` 内默认样式 `BeginScrollView`（高度 `Clamp(count * 84 + 8, 100, 260)`，最多 8 条内滚，不挤压输出区）。
  - 每条问题 `DrawReviewIssueItem`：左侧整块 `GUILayout.Button(cardText, cardStyle, Height(cardHeight))`（**点击卡片即定位**），右侧 68px 窄列「定位」「复制」（复制后短暂「已复制 ✓」）。
- **`LocateIssue(issue)`**：使用 `_lastReviewedInput` 快照（脚本路径 + 行数），不随 Project 当前选中变化；成功 → 写 `_lastLocateStatus`（`FormatLocateStatus`）+ `Debug.Log(FormatLocateLog)`；失败 → 把可定位行号写 `EditorGUIUtility.systemCopyBuffer`（兜底）+ 状态提示「定位失败：…；已把位置 … 复制到剪贴板。」+ `Debug.LogWarning(FormatLocateFailedLog)`。
- **`CopyIssue(index, issue)`**：`FormatIssueClipboardText` 写 `EditorGUIUtility.systemCopyBuffer`，置 `_copiedIssueIndex` / 1.5 秒计时，`Debug.Log(FormatCopyIssueLog)`。
- **状态清理**：新增 `ResetReviewResultState()`（清 `_lastReviewResult` / `_lastReviewedInput` / `_sortedReviewIssues` / 滚动 / 定位提示 / 复制提示），新一次审查开始时（含配置校验失败分支之前）与 `Clear()` 都调用，避免旧脚本问题残留；`ReviewSelectedScriptAsync` 成功解析后写 `_sortedReviewIssues = review.GetSortedIssues()`（降级时为空列表）；`finally` 复位 `_isReviewing`。
- **`OnEditorUpdate`**：同时处理代码块复制与问题复制两套「已复制 ✓」过期重绘。
- **文案调整**：`FormatReviewOutputNotice` 多条时的结尾从 `结果已缓存，W4-03 将展示为可点击列表。` 改为 `结果已显示在「审查结果」列表（按严重度排序），点击条目可定位到脚本行。`；头部说明与类注释补 W4-03；`OpenWindow` 最小尺寸 440×460 → 440×540。

### 3. 测试（211 → 247）

| 文件 | 用例数 | 覆盖 |
|---|---|---|
| `ReviewIssueLocatorTests.cs`（新） | 36（27 `[Test]` + 9 `[TestCase]`） | `ResolveTarget`（范围内 / 越界钳制末行 / 0 与负数钳制首行 / 空脚本不可定位 / 首末行边界）；`FormatLocation`；`FormatSeverityTag`（高 / 中 / 低各 3 个别名 + 未知保留 + 空白未分级）；`FormatIssueCardText`（正常 / 越界追加范围 / 0 行不加 / null）；`FormatIssueClipboardText`；`FormatCopyIssueLog`；`FormatLocateStatus`（正常 / 越界 / 小于 1 / 空脚本）；`FormatLocateLog`（正常 / 越界 / 空脚本）；`FormatLocateFailedLog`（含 null 原因） |
| `AIAssistantWindowTests.cs`（改 1） | 21 | 原 `FormatReviewOutputNotice_SuccessWithIssues_ReportsCountsAndW403Hint` 断言更新为新提示文案（`结果已显示在「审查结果」列表（按严重度排序）` / `点击条目可定位到脚本行`） |

测试总数：**211 → 247**。

## 三、离线校验

- 离线编译预检（`Check.csproj`：netstandard2.1 / C# 9，引用全部 `Assets/Editor` 与 `Assets/Tests/Editor` 脚本 + Unity 2022.3 DLL）：**0 warning / 0 error**。
- `.scratch/w4-03-verify` 控制台程序直接调用同一套 `ReviewIssueLocator` / `ReviewResultParser` 纯函数，覆盖 28 项断言（行号钳制边界、卡片 / 剪贴板 / 状态 / 日志文案、`GetSortedIssues` 与越界条目排序顺序）：**28 passed / 0 failed**。

## 四、验收步骤与结果（2026-12-29，九思在 Unity 中验证通过）

1. Unity 重新导入后 Console **0 error / 0 warning**；Test Runner → EditMode → Run All：**247 passed**。
2. 关掉 Clash 系统代理，Project 选中 `Assets/Scripts/Test/BadExample.cs`，打开 `Window/AI 助手`，点「审查选中脚本」。
3. 审查结束：「审查结果（W4-03）」区出现问题卡片，按严重度从高到低排列，每条含 `【高/中/低】第 N 行`、`问题：…`、`建议：…`；Console 输出 `[AI 助手] 审查结果：解析成功，共 N 条问题…`。
4. 点击卡片或右侧「定位」：外部脚本编辑器打开 `BadExample.cs` 并跳到对应行；列表下方显示 `已定位：BadExample.cs 第 N 行（已调用 AssetDatabase.OpenAsset 在外部脚本编辑器打开）。`；Console 输出 `[AI 助手] 已定位问题：Assets/Scripts/Test/BadExample.cs:N（第 N 行），已调用 AssetDatabase.OpenAsset 在外部脚本编辑器打开。`
5. 点「复制」：按钮短暂显示「已复制 ✓」，剪贴板内容为 `路径:行号 【严重度】\n问题：…\n建议：…`；Console 输出 `[AI 助手] 已复制问题到剪贴板：…`。
6. 点「清空」：问题列表、定位提示一起消失；重新审查时先显示「（正在审查，完成后在此显示问题列表…）」。

## 五、设计取舍与边界

| 事项 | 取舍 | 原因 |
|---|---|---|
| 打开脚本 API | 用公开 `AssetDatabase.OpenAsset(script, line)`，不用内部接口 | 2022.3 公开重载存在（`OpenAsset(Object, int lineNumber)`），返回 bool 可判断成功；跳行依赖 `Preferences > External Tools` 配置的脚本编辑器，不支持行号参数时只打开不跳行 |
| 行号越界 | 钳制到最后一行并提示，不取消定位 | 模型偶尔数错行；保留问题让用户看到上下文比直接报错更有用，同时明确告知原行号越界 |
| 打开失败 | 把 `路径:行号` 写入剪贴板兜底 + Warning 日志 | 脚本被删 / 改名 / 外部编辑器未配时仍可手动跳转，不弹阻塞对话框 |
| 定位依据 | `_lastReviewedInput` 快照，不读 Project 当前选中 | 审查后用户可能切换选中项，列表应始终指向被审查的那份脚本 |
| 卡片显示 | 纯文本三行 + `【高】` 标记，不用富文本 | 模型输出含 `List<Vector3>` 等尖括号文本，richText 样式可能误解析标签；排序 + 行首标记已足够区分严重度 |
| 点击区域 | 整张卡片是按钮，「定位 / 复制」另给明确按钮 | 满足「点击条目能打开脚本」，同时复制不需要先点开编辑器 |
| 排序缓存 | 审查成功时缓存 `GetSortedIssues()` | `OnGUI` 每帧调用，不能每帧重新排序分配；清空 / 新审查重置 |
| 滚动高度 | `Clamp(count * 84 + 8, 100, 260)` + 默认样式 ScrollView | 最多 8 条问题内滚，不挤压下方输出区；沿用 W3-05 教训不传自定义滚动条样式，避免 DarkSkin 样式警告 |

**边界**：`AssetDatabase.OpenAsset` 的实际跳行由外部脚本编辑器实现决定（VS / Rider / VS Code 支持行号参数；若只打开不跳行属编辑器配置问题，位置仍可从复制内容拿到）；问题列表不提供排序切换 / 筛选（固定按严重度 → 行号）；`ReviewIssueLocator.TryOpenAtLine` 的 Unity 调用本身不在 EditMode 测试里（测试只覆盖纯函数），需在 Unity 窗口手工验收。

## 六、下一步

- W4-04：用埋雷脚本做评测——**先去 `BadExample.cs` 去掉「雷 N」注释与类注释（避免答案泄漏）**，重新确认 4 个雷的新行号，跑 5 次审查并记录检出率 / 误报数到 `docs/`。
