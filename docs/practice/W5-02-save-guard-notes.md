# W5-02 生成脚本写入文件与安全护栏记录

> 日期：2026-12-30 ｜ 对应代码：`e03757f` ｜ 任务：第 5 周 · W5-02「写入文件与安全护栏」

## 一、这一步要解决什么

W5-01 已经能把自然语言需求变成「生成 → 校验 → 显示 → 复制」的完整 Editor 脚本，但**不落盘**。W5-02 把「用户点保存」这一步做实，并守住三条安全底线（对齐 `AGENTS.md` 红线 3 与周计划 W5-02 验收）：

1. **写文件前必弹确认**：`EditorUtility.DisplayDialog` 模态确认，取消不碰磁盘；同名文件明确提示「覆盖不可撤销」，主按钮变「覆盖保存」；
2. **只允许固定目录**：只能写 `Assets/Editor/Generated/{合法类名}.cs`，绝对路径 / 盘符 / `..` / 子目录 / 非法文件名 / 前缀混淆全部拒绝，两道护栏（字符串层 + `Path.GetFullPath` 解析层）；
3. **不自动执行**：保存成功后只调 `AssetDatabase.Refresh()` 让 Unity 导入编译，**不执行**生成的脚本，也不调用它的 `MenuItem`，需要用户手动从菜单运行；
4. 顺带修掉两个界面问题：保存按钮被顶部说明挤出可见范围；底部「输出」区被上方内容挤压看不到全部代码（并加「已到最底部」提示）。

## 二、实现要点

### 1. 新增 `Assets/Editor/Core/GeneratedScriptWriter.cs`（327 行）

整个生成功能里**唯一写文件的地方**；只依赖 `System.*`（不碰 Unity API），所以 EditMode 测试可传临时项目根目录直接验证落盘与越界拒绝。

| 成员 | 作用 |
|---|---|
| `AllowedFolder` | `const string`，`= ScriptGenerationPrompt.GeneratedFolder`（`Assets/Editor/Generated`） |
| `ConfirmTitle` / `ConfirmCancelButton` | 确认框标题「保存生成的脚本」、取消按钮「取消」 |
| `InspectTarget(projectRoot, savePath, out fullPath, out exists, out error)` | 只读校验（不建目录不写文件）。**字符串层**：空白拒绝；反斜杠归一为 `/`；拒绝以 `/` 开头或含 `:`（绝对路径 / 盘符）；必须以 `Assets/Editor/Generated/` 开头；逐段拒绝空段 / `.` / `..`；必须正好是该目录下一层且文件名匹配 `^[A-Za-z_][A-Za-z0-9_]*\.cs$`。**路径层**：`Path.GetFullPath` 解析根目录、允许目录与候选路径，候选必须以「允许目录 + 分隔符」为前缀（防 `GeneratedX` 前缀混淆；Windows 忽略大小写）。成功输出完整路径与 `File.Exists` 结果 |
| `TrySave(projectRoot, result, overwriteExisting, out fullPath, out error)` | 按 `GeneratedScriptResult` 保存：null / 解析失败 / 空代码直接拒绝，其余委托字符串重载 |
| `TrySave(projectRoot, savePath, code, overwriteExisting, out fullPath, out error)` | 先 `InspectTarget`；目标已存在且 `overwriteExisting == false` 时拒绝（不静默覆盖）；`Directory.CreateDirectory` 自动建允许目录；`File.WriteAllText` 写 UTF-8 无 BOM；失败返回中文原因不抛异常；**不刷新、不执行** |
| `BuildFileContent(code)` | 统一 `\n` 换行、去掉末尾多余空行后补一个 `\n`，保证落盘文件以换行结尾 |
| `FormatConfirmMessage(result, exists)` | 确认框正文：新文件「将把生成的脚本保存到：…」/ 同名「目标文件已存在：… 继续保存将覆盖原有文件（覆盖不可撤销，原有内容会丢失）。」+ 类名 / 行数 / 字符数 + 检查未通过项提醒（若有）+「保存后会触发 Unity 刷新并编译；不会自动执行脚本，需要你在菜单里手动运行。」+「确认保存吗？/ 确认覆盖吗？」 |
| `FormatConfirmOkButton(exists)` | 主按钮「覆盖保存」/「保存」 |
| `FormatSavedStatus` / `FormatSavedLog` | 状态行「已保存到 …（N 行，Unity 已刷新并编译；未自动执行）。」；Console `[AI 助手] 已保存生成的脚本：…（类名 …，N 行 / M 字符）；已触发 AssetDatabase.Refresh，未自动执行脚本。` |
| `FormatCancelledStatus` / `FormatCancelledLog` | 状态行「已取消保存，未写入 …。」；Console `[AI 助手] 已取消保存生成的脚本：…（未写入文件）。` |
| `FormatRefusedLog` / `FormatSaveFailedLog` | 护栏拒绝 / 写盘失败的 Warning 日志 |

### 2. `Assets/Editor/UI/AIAssistantWindow.cs`（1932 → 2073 行）

**保存入口 `SaveGeneratedScript()`**（顺序固定为「护栏 → 确认 → 落盘 → 刷新」）：

```
点「保存到 Assets/Editor/Generated」（按钮 196×22，带 tooltip）
  └─ SaveGeneratedScript()
       ├─ _lastGeneratedScript == null 或解析失败 → 直接返回
       ├─ GeneratedScriptWriter.InspectTarget(GetProjectRoot(), script.SavePath, …)
       │     失败 → 状态行「保存被拒绝：{error}」+ Debug.LogWarning(FormatRefusedLog)，不弹框不碰磁盘
       ├─ EditorUtility.DisplayDialog(ConfirmTitle, FormatConfirmMessage(script, exists), FormatConfirmOkButton(exists), ConfirmCancelButton)
       │     取消 → 状态行「已取消保存，未写入 …」+ Debug.Log(FormatCancelledLog)，不碰磁盘
       ├─ GeneratedScriptWriter.TrySave(GetProjectRoot(), script, exists, …)   // 只有确认后才允许覆盖
       │     失败 → 状态行「保存失败：{error}」+ Debug.LogWarning(FormatSaveFailedLog)
       └─ AssetDatabase.Refresh() → 状态行 FormatSavedStatus + Debug.Log(FormatSavedLog) + Repaint()
```

- 「脚本生成」区标题改为「脚本生成（W5-01 生成 / W5-02 保存）」，成功时按钮行为「保存到 Assets/Editor/Generated」+「复制脚本」，下方一行提示「保存前会弹确认框；只允许写入 Assets/Editor/Generated，保存后刷新编译，不会自动执行生成的脚本。」
- 新增字段：`_windowScroll`（窗口整体纵向滚动）、`_showHeaderHelp`（顶部使用说明折叠状态，默认收起）。

**界面修正（九思反馈后追加）**：

| 问题 | 原因 | 修正 |
|---|---|---|
| 看不到保存 / 确认按钮 | 顶部使用说明 HelpBox 约 1,200 字符，在 440 宽窗口折成几十行占 500px+，把下方「脚本生成」区挤出可见范围；且窗口无外层滚动 | `DrawHeader` 顶部只留一行流程提示，长说明改为默认折叠的 `Foldout`（`_showHeaderHelp`）；`OnGUI` 整体套 `EditorGUILayout.BeginScrollView(_windowScroll)`；保存按钮加悬停 tooltip |
| 底部「输出」区总看不到全部代码 | 各区块直接堆叠无外层滚动，输出区靠 `ExpandHeight(true)` 分剩余高度，上方预览 / 审查结果较高时被压到接近 0 | 外层滚动后输出区改用固定自适应高度 `Mathf.Clamp(position.height * 0.45f, 240f, 520f)`，内部仍可滚动；内容末尾追加 `FormatOutputBottomMarker` 提示 `—— 已到最底部（输出共 N 行 / M 字符）——`（空输出 / 仅空行不显示，行数按去掉末尾换行后的 `\n` 计数，字符数取原始输出长度） |

### 3. `Assets/Editor/Core/GeneratedScriptParser.cs` 文案更新

去掉 W5-01 时期「W5-02 起才写入」的旧口径，改为当前事实：

- `FormatSummary`：`保存路径：Assets/Editor/Generated/{类名}.cs`
- `FormatExistingFileNote`：`注意：项目中已存在同名脚本 …，保存时会弹覆盖确认。`
- `FormatParseLog`：`…保存路径 …（仅生成，尚未保存）；…`
- `FormatOutputNotice`：`[生成结果] 解析成功：类名 …；保存路径 …（尚未保存）；…`

### 4. 测试（339 → 361）

- 新增 `Assets/Tests/Editor/GeneratedScriptWriterTests.cs`（458 行，**19 个**）：`InspectTarget` 合法路径 / 空根 / 空路径 / 绝对路径 / 盘符 / `..` / `.` / 子目录 / 非法文件名 / 前缀混淆（`GeneratedX`）/ 反斜杠归一；`TrySave` 新建落盘 + UTF-8 无 BOM + 末尾换行 + 自动建目录、已存在未允许覆盖时拒绝、允许覆盖时替换、解析失败 / 空代码拒绝、非法路径不创建目录；`BuildFileContent` CRLF / 末尾空行；确认框新文件 / 覆盖 / 检查未通过 / 空结果；按钮文案；保存 / 取消 / 拒绝 / 失败全部文案。
- `AIAssistantWindowTests.cs` 新增 **3 个**：`FormatOutputBottomMarker` 空 / 仅空行返回空、多行归一化计数、单行计数（21 → 24）。
- `GeneratedScriptParserTests.cs` 同步 4 处文案断言（47 个不变）。

## 三、离线校验

- 离线编译（`.scratch/w2-02-compilecheck`，排除本机 `Assets/Editor/Generated/` 测试产物）：**0 warning / 0 error**。
- 断言校验（`.scratch/w5-02-verify`）：**79 passed / 0 failed**（越界拒绝、落盘内容、覆盖保护、文案）。
- 生成目录已在 `.gitignore`（`/Assets/Editor/Generated/`、`/Assets/Editor/Generated.meta`），本机测试产物与 `SampleScene.unity` 均未提交。

## 四、验收步骤与结果（2026-12-30，九思在 Unity 中验证通过）

1. Ctrl+R 后 Console 0 error / 0 warning，Test Runner EditMode **361 passed**。
2. 生成脚本 → 点「保存到 Assets/Editor/Generated」→ 弹确认框；取消后目录无新文件。
3. 再点保存并确认 → 写入 `Assets/Editor/Generated/<类名>.cs`，Unity 自动刷新编译，Console 出现 `[AI 助手] 已保存生成的脚本：…`，脚本未自动执行。
4. 对同一脚本再点保存 → 确认框提示覆盖不可撤销、按钮「覆盖保存」；确认后覆盖成功。
5. 窗口顶部说明默认收起、整体可上下滚动；底部「输出」区有 240~520px 高度，滚到底看到 `—— 已到最底部（输出共 N 行 / M 字符）——`。

## 五、设计取舍与边界

- **两道护栏而不是一道**：字符串层拒绝一切绕路写法（即使 `GetFullPath` 之后可能仍落在允许目录），路径层兜底防拼接 / 前缀混淆；`InspectTarget` 只读，窗口在弹确认框前调用，越界路径连确认框都不弹。
- **覆盖必须显式允许**：`TrySave` 的 `overwriteExisting` 默认语义为 false；窗口只有用户点「覆盖保存」后才传 `exists`，若确认框期间文件被外部创建则 `TrySave` 拒绝而非静默覆盖。
- **保存与刷新分离**：`GeneratedScriptWriter` 只写文件，`AssetDatabase.Refresh()` 由窗口在成功后调用——Core 仍可脱离 Unity 单测，刷新时机也只在一处。
- **不自动执行**：保存后不调用任何菜单 / 静态方法，确认框与状态行都写明「需要你在菜单里手动运行」。
- **窗口外层滚动 + 输出区固定高度**：IMGUI 里 `ExpandHeight` 在内容超窗时会被压扁，所以输出区给明确高度并保留内部滚动；顶部长说明折叠避免窄窗口被占满。
- **边界**：`TrySave` 不检查生成脚本是否真的能编译（编译由 Unity 导入后完成）；五项检查未通过仍允许保存（确认框有提醒，决定权在用户）；保存路径只按类名生成，不提供自定义文件名 / 目录（护栏不放开）；只写 `.cs` 文本，不生成 `.meta`（由 Unity 导入时自动创建）。

## 六、下一步

- **W5-03 Tool Calling 驱动编辑器操作**：把「生成脚本 → 手动运行」再往前推一步，让模型通过工具调用直接驱动编辑器（仍需遵守红线 3：改场景 / 写文件前确认 + Undo，不自动执行危险操作）。
