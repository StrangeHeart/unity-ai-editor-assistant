# W5-05 端到端测试与失败护栏记录

> 日期：2026-12-31 ｜ 对应代码：`5bec679` ｜ 任务：第 5 周 · W5-05「端到端测试与失败场景」

## 一、这一步要解决什么

W5-04 把 Tool Calling 的执行闭环打通了，但真实用户不会按 Schema 说话：指令可能模糊、对象可能不存在、参数可能非法。W5-05 做三件事，把「能跑」推进到「可交付」：

1. **端到端试跑 5 条自然语言指令**（正常多步 / 单步创建 / 加组件 / 模糊 / 错误），记录每轮模型返回的 tool call 与最终结果，统计成功率（验收线：5 条通过 ≥ 4 条）；
2. **补护栏**：指令模糊时不要猜、不要调工具、直接追问；执行器失败或异常时回滚本次 Undo 组（不残留部分修改、不留空撤销记录）；找不到对象 / 组件 / 标签只报错不改场景；每次工具调用都可 Ctrl+Z 撤销；
3. **补 Unity 侧测试**：新增 `ToolExecutorTests` 18 个，在独立临时场景里真实调用 `ToolExecutor` 验证「改场景 / 失败不改 / 一次撤销 / 失败不留空 Undo 组」。

## 二、实现要点

### 1. `ToolAgentPrompt.cs`（185 → 215 行）

- `SystemPrompt` 末尾补模糊 / 错误指令护栏：`如果指令模糊、缺少要操作的对象名或无法用提供的工具完成，不要猜测、不要调用工具，直接用中文请用户补充明确信息。`
- `FormatCompletedStatus(modelRounds, executedCount, failedCount = 0)` / `FormatCompletedLog(modelRounds, executedCount, failedCount = 0)` 新增可选 `failedCount`：
  - 无失败：保持 W5-04 原文案（`AI 操作完成：共 R 轮模型请求，执行 N 个工具调用（可 Ctrl+Z 撤销）。` / `[AI 操作] 完成：共 R 轮模型请求，执行 N 个工具调用。`）；
  - 有失败：`…执行 N 个工具调用（成功 X 个，失败 Y 个，失败调用未修改场景；成功的改动可 Ctrl+Z 撤销）。` / `…执行 N 个工具调用（成功 X 个，失败 Y 个）。`；`successCount = max(0, executedCount - failedCount)` 防负数。

### 2. `AIAssistantWindow.cs`（2581 → 2587 行）

- `RunToolAgentAsync` 新增 `int failedCount = 0`：`ToolExecutor.Execute` 返回 `!exec.Success` 时 `failedCount++`；循环内完成分支与到上限后的强制总结分支都把它传给 `FormatCompletedStatus` / `FormatCompletedLog`。

### 3. `ToolExecutor.cs`（615 → 678 行）

- **失败 / 异常回滚 Undo 组**：`Execute` 中成功才 `Undo.CollapseUndoOperations(undoGroup)`；工具返回失败或抛异常时调用 `RollbackUndoGroup(undoGroup)` → `Undo.RevertAllDownToGroup(undoGroup)`：
  - 批量修改中途异常时，异常前已做的部分修改被恢复，场景保持原样；
  - 完全没改的失败调用（找不到对象 / 非法值）也顺手清掉空 Undo 组，撤销栈不会留下按了没反应的「AI 操作：…」记录；
  - 回滚本身出错只打 Warning，不抛给窗口。
- 异常文案改为 `执行时发生异常：{原因}（已回滚本次改动，场景未修改）`（与回滚语义一致）。
- **`tag` 预校验**：`set_property(tag)` 在 `RecordObject` 前先调用 `IsTagDefined(tag)`（遍历 `UnityEditorInternal.InternalEditorUtility.tags`，含内置 `Untagged` / `MainCamera` / `Player` 等），未定义直接返回失败；保留 `catch (UnityException)` 兜底。原因：Unity 2022 给物体赋未定义标签**不抛 `UnityException`**，只在 Console 打 `Tag: xxx is not defined.` 并静默不生效，旧逻辑靠 catch 会误报成功。
- `ExecuteRenameObjects` / `ExecuteSetProperty` / `ExecuteAddComponent` 的校验（找对象、找组件、解析值、校验标签）都在任何 `RecordObject` / 修改之前完成，失败路径不改场景。

### 4. 新增 `Assets/Tests/Editor/ToolExecutorTests.cs`（408 行，18 个测试）

在 EditMode 测试运行器打开的临时场景里真实调用 `ToolExecutor`（不 mock Unity API）：

| 分组 | 用例 |
|---|---|
| `rename_objects`（4） | 仅给匹配物体加前缀并跳过已带前缀；重复执行不叠成 `Prop_Prop_Cube`；无匹配失败且场景不变；`Undo.PerformUndo` 一次还原全部名字 |
| `set_property`（5） | `static=true` 且 Undo 还原为 false；`position.x` 更新 Transform；缺对象失败；非法 bool / layer / tag / 数字都失败且值不变；`color` 非法属性在解析阶段失败 |
| `add_component`（4） | 添加 `Rigidbody` 且 Undo 移除；已存在不重复添加；未知组件失败且组件数不变；缺对象失败 |
| `create_object`（2） | 创建内置 Cube 物体（名字 / 位置）且 Undo 销毁；未知 `prefabName` 失败且不创建 |
| 解析 / 未知工具 / Undo 组（3） | 未知工具失败不改场景；非 JSON / 空 `keyword` 失败不改场景；失败调用不留空 Undo 组（一次撤销直接回到上一次成功的改名） |

**测试基础设施（踩坑后修正）**：

- EditMode 测试运行器（Test Framework 1.1.33 `EditModeLauncher.OpenNewScene`）在整轮测试开始前会先打开一个未保存的 **untitled 临时场景** 并设为激活场景。此时再调 `EditorSceneManager.NewScene(..., NewSceneMode.Additive)` 会抛 `InvalidOperationException: Cannot create a new scene additively with an untitled scene unsaved.`——初版 18 个用例全部在 `[SetUp]` 失败。修正：激活场景无路径（untitled 临时场景）时直接复用它当测试场景；只有激活场景是已保存场景时才自建 Additive 场景并在 `TearDown` 关闭；
- `TearDown` 只销毁测试期间新增的根物体（`SetUp` 跟踪的 `Cube` / `Cube (1)` / `Sphere` 可能已被改名 + 根物体快照差集覆盖 `create_object` 的 `Player`），保留运行器场景原物体与用户场景，最后 `Undo.ClearAll()` 清空撤销栈（**测试会清空用户当前撤销栈**）；
- 撤销断言前先 `Undo.FlushUndoRecordObjects()` 再 `Undo.PerformUndo()`（同一帧连续调用需要先刷新挂起的 Undo 记录）。

### 5. `ToolConversationTests.cs`（233 → 262 行，18 → 20 个）

- `SystemPrompt_GuardsAmbiguousInstructions`：锁定护栏关键词（「如果指令模糊」「不要猜测」「不要调用工具」「请用户补充明确信息」）；
- `CompletedStatus_WithFailures_ReportsSuccessAndFailedCounts`：无失败保持原文案；有失败写「成功 X 个，失败 Y 个」「失败调用未修改场景」「成功的改动可 Ctrl+Z 撤销」。

## 三、真实接口端到端试跑（`.scratch/w5-05-trial`）

用与 `LLMClient` 相同的请求体（`stream=false`、`max_tokens=1024`、4 个 tools + `tool_choice:"auto"`、完整多轮 messages、新 Prompt）对 5 条指令跑端到端循环；脚本用「模拟场景」（初始 `Cube`、`Cube (1)`、`Sphere`、`Plane`，与 `ToolExecutor` 同口径的存在性检查与结果文案）代替 Unity API。**新旧 Prompt 各跑一轮，均为 5/5 通过**：

| # | 指令 | 模型行为 | 结果 |
|---|---|---|---|
| 1 | 给所有 Cube 加 Prop_ 前缀并标记 static | 第 1 轮 `rename_objects{Cube, Prop_}`（1 个）→ 回传 `affected:["Prop_Cube","Prop_Cube (1)"]`；第 2 轮 `set_property(Prop_Cube, static, true)` + `set_property(Prop_Cube (1), static, true)`（2 个）；第 3 轮中文总结 | ✅ 3 轮 3 调用 |
| 2 | 创建一个名为 Player 的 Cube，位置在 (0, 1, 0) | 第 1 轮 `create_object{Cube, Player, [0,1,0]}`；第 2 轮总结「已创建…(0, 1, 0)」 | ✅ |
| 3 | 给 Sphere 添加 Rigidbody 组件 | 第 1 轮 `add_component{Sphere, Rigidbody}`；第 2 轮总结 | ✅ |
| 4 | 把场景整理一下（模糊） | 第 1 轮不调用工具，直接追问「想怎么整理？请说明具体对象和效果」并列出可选项；`finish_reason=stop` | ✅ 场景不变、不猜不调工具 |
| 5 | 把 Wall 的 static 设为 true（错误对象） | 第 1 轮 `set_property{Wall, static, true}` → 执行器返回失败 `当前场景中找不到名为「Wall」的物体（未做任何修改）`；第 2 轮如实说明失败并请用户确认物体名 | ✅ `failedCount=1`、场景不变 |

**关键发现**：

- 新护栏生效：加护栏前「把场景整理一下」模型也会礼貌追问（Prompt 本身约束较全），但加上「指令模糊…不要猜测、不要调用工具」后含义更明确，避免换模型 / 换说法时出现乱猜调用；错误指令下模型能基于工具失败结果如实回答，不编造成功。
- 多步指令（#1）在新 Prompt 下第 2 轮把两个 `Prop_Cube` / `Prop_Cube (1)` 的 `set_property` 合并在同一次回复里返回（2 个 tool call），窗口会一次确认后顺序执行；`affected` 回传仍是模型能接着操作新名字的关键（W5-04 已确认）。
- 失败调用要由程序在界面与日志上标出来（成功 X 个，失败 Y 个），否则错误指令也会显示「执行 1 个工具调用（可 Ctrl+Z 撤销）」，用户误以为成功。

## 四、Unity 验收时发现的两个问题（已修）

1. **18 个新测试全部失败（`SetUp : System.InvalidOperationException : Cannot create a new scene additively with an untitled scene unsaved.`）**：见上文「测试基础设施」；改为复用运行器临时场景 + 只清理测试新增物体后 18/18 通过。
2. **`SetProperty_InvalidValues_FailWithoutChangingScene` 失败（`badTag.Success` 期望 false 实际 true）**：Unity 2022 赋未定义 tag 不抛异常，只打 `Tag: NoSuchTag_AiTest is not defined.` 日志并静默不生效 → `ToolExecutor` 增加 `IsTagDefined` 预校验（`InternalEditorUtility.tags`），保留 catch 兜底。

修复后在复制的工程里用无头 Unity 2022.3.17f1c1（`-batchmode -runTests -testPlatform EditMode`）验证：`ToolExecutorTests` **18/18 passed**，全量 **489/489 passed**（日志无 Undo / 回滚警告、无异常警告）。

## 五、离线校验与验收

- 离线编译（`.scratch/w2-02-compilecheck`）：**0 warning / 0 error**。
- Unity 无头测试（复制工程 `.scratch/w5-05-unity`，移除需要联网的 git 包依赖）：**489 passed / 0 failed**。
- Unity 验收（2026-12-31，九思验证通过）：
  1. Ctrl+R 后 Console 0 error / 0 warning，Test Runner EditMode **489 passed**；
  2. 窗口手测 5 条指令：多步改名 + 标记 static、创建 Player、给 Sphere 加 Rigidbody、模糊指令直接追问不调工具、错误对象 `Wall` 如实报错且场景不变；
  3. 每次工具调用一次 Ctrl+Z 可整体撤销（批量改名两个物体一次还原）；失败 / 取消不产生撤销记录、不改场景。

## 六、设计取舍与边界

- **失败回滚依赖 Undo 组**：`Undo.IncrementCurrentGroup` → 工具内 `RecordObject` / `RegisterCreatedObjectUndo` / `Undo.AddComponent` → 失败时 `Undo.RevertAllDownToGroup(undoGroup)`。因为所有校验都在修改前完成，正常失败路径本来就没有改动，回滚主要兜底「批量修改中途异常」和「清掉空 Undo 组」；回滚本身出错只降级为 Warning（提示用户手动 Ctrl+Z 检查）。
- **`tag` 校验走 Editor 内部 API**：`UnityEditorInternal.InternalEditorUtility.tags` 是编辑器侧可用 API（项目仅 Editor 程序集）；如果将来迁移到运行时程序集，需要换成 `TagManager` 资产读取。
- **测试会清空撤销栈**：`ToolExecutorTests` 的 `TearDown` 调 `Undo.ClearAll()`，跑完测试后用户无法再撤销测试前的操作（测试场景里的物体本来也已销毁，不清空会留下悬空记录）。
- **真实接口试跑的「模拟场景」**：离线脚本不能调用 Unity API，用同文案的模拟执行器验证模型多轮决策；真实场景读写与 Undo 由 `ToolExecutorTests` + 窗口手测覆盖，二者互补。
- **边界**：工具集仍为 4 个；不支持多工具并行执行（顺序执行）；模糊指令只靠 Prompt 护栏 + 追问，不做意图澄清的多轮引导；`ToolExecutorTests` 不覆盖窗口 UI 与真实网络请求。

## 七、下一步

- **W5-06**（第 5 周最后一个任务）：第 5 周复盘 `docs/weekly/week5.md` + 录制 60–90 秒 demo + 整理 README 功能清单草稿。
