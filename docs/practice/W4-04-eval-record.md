# W4-04 埋雷脚本评测记录（`BadExample.cs` · 5 次审查）

> 日期：2026-12-29 ｜ 对应素材提交：`1494d74`（已去掉答案注释） ｜ 任务：第 4 周 · W4-04「用埋雷测试脚本做评测」
> 模型：`deepseek-chat`（`https://api.deepseek.com`，配置文件 `%APPDATA%\UnityAiAssistant\ai-assistant.json`）｜ 审查 Prompt：`ReviewPrompt.System`（1,145 字符）｜ 解析：`ReviewResultParser.Parse(reply, 26)`

## 一、评测目标

用一个人为埋雷的脚本，验证「审查选中脚本」功能的**检出能力**与 **误报控制**，给出一份可复现的基线数据（以后改 Prompt / 换模型时用它做回归对比）。验收口径（来自周计划）：

- 问题列表含 `line / severity / issue / suggestion`；
- 测试脚本 4 个问题**至少检出 2 个**；
- 记录表：5 次结果、平均检出率、误报数，写入 `docs/`。

## 二、测试素材与答案（评测前预处理）

评测前先去掉 `BadExample.cs` 中会泄露答案的注释（类头 `/// 故意埋了 4 个问题…` 与 4 处 `// 雷 N：…`），源码只保留被测代码本身：

- 文件：`Assets/Scripts/Test/BadExample.cs`（26 行、673 字符；带行号后 797 字符，约 399 tokens）
- 已提交为 `1494d74`（**不要再把「雷 N」注释加回去**；对照答案以本表为准）

| 雷 | 行号 | 类别（Prompt 六类审查项） | 埋雷内容（答案） | 期望问题语义 |
|---|---|---|---|---|
| 雷 3 | 14 | 空引用 | `_target` 是 `[SerializeField] private Transform`，Inspector 可能未赋值，`_target.position` 直接解引用 | 未判空 → `NullReferenceException`；建议判空 / `Awake` 缓存校验 |
| 雷 1 | 16 | GC / 内存 | `Update` 中每帧 `new List<Vector3>()` 并 `Add` | 每帧堆分配 → GC 压力；建议删除临时 List / 复用字段 |
| 雷 2 | 19 | 性能 | `Update` 中每帧 `GetComponent<Rigidbody>()` | 每帧查找组件开销；建议 `Awake` 缓存 `Rigidbody` |
| 雷 4 | 8 | 命名与可读性 | `public float moveSpeed = 5f;`（public 字段 + camelCase） | 暴露状态 / 命名不规范；建议 `[SerializeField] private float _moveSpeed` |

其他背景：第 22 行 `body.MovePosition(...)` 在 `Update` 中调用、且用 `waypoints[0]` 只是重复 `targetPosition`——这是素材自带的**额外可优化点**，不属于 4 个埋雷，见评分口径。

## 三、评分口径（预先约定）

- **命中**：某条问题的 `issue` 语义指向某个雷（关键词或修复建议一致），且 `line` 等于该雷行号或 **±1 行内**（行号偏移 1 行视为定位到同一处语句，单独标注；本次未出现偏移）。同一个雷在一轮里被多条报告只计 **1 次命中**，其余记「重复」。
- **单次检出率** = 本轮命中的雷数 / 4；**平均检出率** = 5 轮命中格数合计 / 20。
- **误报**：指向不存在的缺陷、或判断错误的条目（需逐条对照源码核对）。与 4 雷无关但**成立**的建议（如第 22 行 `MovePosition` 的物理帧时机 / 可简化）记为「**额外合理建议**」，不计命中、也不计误报。
- **解析降级**：`ReviewResultParser` 返回 `IsFallback` 的轮次单独记录（仍计入 5 轮，检出为 0），不重复跑。
- **行号准确率**：命中条目中 `line` 精确等于埋雷行号的比例。

## 四、请求与执行方式

- 请求体与 `LLMClient.BuildRequestBody` 一致：`model=deepseek-chat`、`messages=[system: ReviewPrompt.System, user: ReviewPrompt.BuildUserMessage(input)]`、`stream=false`、`max_tokens=1024`（diff 仅 `stream=false` 便于离线整包取回复；Prompt、user message 与解析器均直接调用仓库里的 Core 类）。
- 实测请求规模：系统提示 1,145 字符、user message 894 字符（带行号脚本 797 字符），估算约 1,020 tokens；服务端实际 `prompt_tokens=852`（2 字符 ≈ 1 token 的粗估偏保守约 1.2 倍）。
- 共跑 5 个有效样本；执行期间遇到 2 次服务端瞬时 `HTTP 500 internal_error`，按退避重跑后 5 次均一次成功（`finish=stop`，`attempts=1`）。原始回复保存在评测临时目录，摘录见 §6。

## 五、5 次评测结果

| 轮次 | `finish_reason` | completion tokens | 原始回复字符 | 解析条数 | 雷 3 空引用 (L14) | 雷 1 每帧 new (L16) | 雷 2 每帧 GetComponent (L19) | 雷 4 命名 (L8) | 额外合理建议 | 误报 | 单次检出率 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | stop | 251 | 658 | 4 | ✅ 高 | ✅ 高 | ✅ 中 | ✅ 低 | 0 | 0 | 4/4（100%） |
| 2 | stop | 208 | 602 | 4 | ✅ 高 | ✅ 中 | ✅ 中 | ✅ 低 | 0 | 0 | 4/4（100%） |
| 3 | stop | 265 | 662 | 4 | ✅ 高 | ✅ 中 | ✅ 中 | ✅ 低 | 0 | 0 | 4/4（100%） |
| 4 | stop | 291 | 812 | 5 | ✅ 高 | ✅ 中 | ✅ 中 | ✅ 低 | 1（L22） | 0 | 4/4（100%） |
| 5 | stop | 231 | 627 | 4 | ✅ 高 | ✅ 中 | ✅ 中 | ✅ 低 | 0 | 0 | 4/4（100%） |

**汇总指标**

| 指标 | 结果 |
|---|---|
| 平均检出率 | **100%**（20 / 20 格：5 轮 × 4 雷全部检出；每轮 4/4） |
| 单个雷检出率 | 雷 3 = 5/5、雷 1 = 5/5、雷 2 = 5/5、雷 4 = 5/5（均为 100%） |
| 误报数 | **0**（5 轮共 21 条问题中 0 条误报，误报率 0 / 21 = 0%） |
| 额外合理建议 | 1 条（第 4 轮第 22 行：`MovePosition` 在 `Update` 中调用 / `body.position` 物理帧外读取 / `waypoints[0]` 可简化） |
| 重复报告 | 0 |
| 行号准确率 | 20 / 20 = **100%**（全部精确命中埋雷行号，无 ±1 偏移、无越界） |
| 解析结果 | 5 / 5 成功结构化（无降级、无字段不全丢弃、无行号越界） |
| 严重度一致性 | 雷 3 始终「高」（5/5）；雷 1「中」4 次 +「高」1 次；雷 2 始终「中」（5/5）；雷 4 始终「低」（5/5） |

> 结论：验收线「至少检出 2 个」达成（实际 4/4）；4 个雷在 5 次中全部被指出，行号精确，无误报；严重度除雷 1 在「中 / 高」间有一次波动外完全稳定。

## 六、逐轮问题明细（解析后按 `GetSortedIssues()` 排序前原样摘录）

| 轮次 | 行号 | 严重度 | 问题（issue） | 建议（suggestion） |
|---|---|---|---|---|
| 1 | 14 | 高 | `_target` 为序列化字段未判空，Inspector 未赋值时此处抛 NullReferenceException | 改为 `_target != null` 时再访问，并在 Awake 中缓存 Transform，空则报错或禁用组件 |
| 1 | 16 | 高 | Update 每帧 new List 并加入元素，产生持续 GC 分配，且 waypoints[0] 仅为 targetPosition 无意义 | 删除 List，直接在 22 行使用 targetPosition 变量，避免每帧分配 |
| 1 | 19 | 中 | Update 每帧 GetComponent\<Rigidbody>()，属重复反射查找，性能开销大 | 在 Awake 中缓存 `_body = GetComponent<Rigidbody>()` 字段，Update 内使用缓存 |
| 1 | 8 | 低 | public 字段 moveSpeed 暴露状态，外部代码可随意修改，且无下划线命名 | 改为 `[SerializeField] private float _moveSpeed = 5f;` 需要时用只读属性暴露 |
| 2 | 14 | 高 | `_target` 未判空，未赋值时 Update 每帧 NullReferenceException | 在 Awake 中 TryGetComponent/检查 `_target`，为空则禁用脚本或直接 return |
| 2 | 16 | 中 | 每帧 new List\<Vector3> 并装箱式分配，产生持续 GC 压力 | 删除该 List，直接使用 targetPosition 调用 MoveTowards |
| 2 | 19 | 中 | Update 中每帧 GetComponent\<Rigidbody>，开销大 | 在 Awake 中用 `[SerializeField] private Rigidbody _body` 或 GetComponent 缓存到字段 |
| 2 | 8 | 低 | public 字段 moveSpeed 暴露内部状态，外部可随意修改 | 改为 `[SerializeField] private float _moveSpeed = 5f;` 并提供只读属性 |
| 3 | 14 | 高 | `_target` 是未判空的序列化字段，未在 Inspector 赋值时此处会抛 NullReferenceException | 使用前判空：`if (_target == null) return;` 或改在 Start/Awake 中检查并禁用组件 |
| 3 | 16 | 中 | Update 中每帧 new List\<Vector3> 造成 GC 分配，且该 List 只用于存放一个元素 | 直接使用 targetPosition 变量，删除 List 分配 |
| 3 | 19 | 中 | Update 每帧调用 GetComponent\<Rigidbody>()，开销高且结果不变 | 在 Awake 中缓存：`_body = GetComponent<Rigidbody>();` Update 中复用 |
| 3 | 8 | 低 | moveSpeed 为 public 字段，外部代码可随意修改，且无命名规范 | 改为 `[SerializeField] private float _moveSpeed = 5f;` 需外部访问时提供只读属性 |
| 4 | 14 | 高 | `_target` 未判空，Inspector 未赋值时 `_target.position` 会抛 NullReferenceException | 在 Update 开头加 `if (_target == null) return;`，或在 Awake 中判空并报错 |
| 4 | 16 | 中 | 每帧 new List\<Vector3> 并只加一个元素，产生持续 GC 分配 | 删除 List，直接用 targetPosition 作为 MoveTowards 参数 |
| 4 | 19 | 中 | Update 中每帧调用 GetComponent\<Rigidbody>()，有查找开销 | 在 Awake 中缓存为私有字段 `_body = GetComponent<Rigidbody>()`，Update 中复用 |
| 4 | 22 | 中 | body.MovePosition 使用 body.position 会在物理帧外被读，且与 waypoints[0] 相同可简化（**额外合理建议**） | 用 targetPosition 替换 waypoints[0]，并考虑在 FixedUpdate 中调用 MovePosition |
| 4 | 8 | 低 | moveSpeed 为 public 字段，外部代码可随意修改，破坏封装 | 改为 `[SerializeField] private float _moveSpeed = 5f;` 需要时用只读属性暴露 |
| 5 | 14 | 高 | `_target` 为序列化字段未判空，未赋值时访问 position 会抛 NullReferenceException | 使用前判空：`if (_target == null) return;`，或改为 public 属性并在 Awake 中缓存并校验 |
| 5 | 19 | 中 | Update 每帧调用 GetComponent\<Rigidbody>()，产生不必要的查找开销 | 在 Awake 中缓存：`_body = GetComponent<Rigidbody>();`，Update 中直接使用 `_body` |
| 5 | 16 | 中 | 每帧 new List\<Vector3>() 造成持续 GC 分配 | 删除该临时列表，直接使用 targetPosition，或改为字段缓存复用并 Clear() |
| 5 | 8 | 低 | moveSpeed 为 public 字段，外部代码可随意修改状态 | 改为 `[SerializeField] private float _moveSpeed = 5f;` 如需外部访问用只读属性暴露 |

> 注：第 5 轮模型输出顺序为 14 → 19 → 16 → 8（同为「中」时 19 在 16 前），与 Prompt 的「按严重度排序」不冲突；窗口展示时会由 `CodeReviewResult.GetSortedIssues()` 按「严重度 → 行号」重排为 14 → 16 → 19 → 8。第 3 轮原始回复带换行缩进，`ReviewResultParser` 正常解析。

**原始回复摘录**（第 1 轮，其余轮次结论见上表）：

```json
[{"line":14,"severity":"高","issue":"_target 为序列化字段未判空，Inspector 未赋值时此处抛 NullReferenceException","suggestion":"改为 _target != null 时再访问，并在 Awake 中缓存 Transform，空则报错或禁用组件"},{"line":16,"severity":"高","issue":"Update 每帧 new List 并加入元素，产生持续 GC 分配，且 waypoints[0] 仅为 targetPosition 无意义","suggestion":"删除 List，直接在 22 行使用 targetPosition 变量，避免每帧分配"},{"line":19,"severity":"中","issue":"Update 每帧 GetComponent<Rigidbody>()，属重复反射查找，性能开销大","suggestion":"在 Awake 中缓存 _body = GetComponent<Rigidbody>() 字段，Update 内使用缓存"},{"line":8,"severity":"低","issue":"public 字段 moveSpeed 暴露状态，外部代码可随意修改，且无下划线命名","suggestion":"改为 [SerializeField] private float _moveSpeed = 5f; 需要时用只读属性暴露"}]
```

## 七、观察与结论

1. **4 个雷 100% 检出、行号 100% 精确**：当前 Prompt + 模型对「显式性能 / 空引用 / 命名」类问题非常敏感；5 次里每个雷都指向了准确行号（14 / 16 / 19 / 8），没有出现数错行（W4-02 担心的越界未发生）。
2. **无误报，但有 1 条额外合理建议**：第 4 轮多出的第 22 行 `MovePosition` 物理更新时机 / `waypoints[0]` 冗余属于素材自带的真实可优化点，判断合理；说明模型不是按关键词硬凑 4 条，而是会按六类审查项额外发现真实问题。
3. **严重度基本稳定**：雷 3 高、雷 2 中、雷 4 低 5/5 一致；雷 1 在 4 轮里是「中」、1 轮是「高」——同一缺陷的严重度在边界上有波动属于正常，UI 排序按严重度 → 行号兜底，不会因模型输出顺序不同而显示不稳定。
4. **建议措辞可复述**：5 轮建议都指向「判空 / 删除临时 List / Awake 缓存 Rigidbody / `[SerializeField] private float _moveSpeed`」这一组正确修法，可直接作为 W4-05 导出报告里的「修复建议」样例来源。
5. **解析器表现稳定**：5 轮回复均为合法 JSON 数组（含第 3 轮带缩进换行的格式、第 5 轮中 severity 内未按行号排序），`ReviewResultParser` 全部一次解析成功，无降级、无告警。

**局限**：只测了 1 个 26 行的小脚本、1 个模型、默认温度、5 次；样本量不足以推断其他脚本 / 模型 / Prompt 变体的表现；本轮结论作为当前基线，后续改 `ReviewPrompt.System` 或换模型时应复跑同一素材（`1494d74` 版本）对比检出率与误报数。

## 八、复现步骤

1. 确认 `Assets/Scripts/Test/BadExample.cs` 内容为 `1494d74` 版本（26 行、无「雷 N」与类头答案注释）。
2. 方式 A（Unity 窗口）：关掉 Clash 系统代理，选中 `BadExample.cs` → `Window/AI 助手` → 点「审查选中脚本」，等解析完成后清空 / 重新审查，重复 5 次，记录每次「审查结果」列表与 Console 的 `[AI 助手] 审查结果：解析成功，共 N 条问题…`。
3. 方式 B（离线评测脚本，与本次数据一致）：构造与 `LLMClient.BuildRequestBody` 相同的请求（system=`ReviewPrompt.System`，user=`ReviewPrompt.BuildUserMessage(ScriptReviewInput.Prepare("Assets/Scripts/Test/BadExample.cs", 源码))`，`stream:false`，`max_tokens:1024`），把 `choices[0].message.content` 交给 `ReviewResultParser.Parse(reply, 26)`，按 §3 口径人工核对每条 issue 的语义与行号。评测临时脚本与 5 轮原始回复在 `.scratch/w4-04-eval/`（不提交仓库）。
4. 对照 §2 答案表与 §3 评分口径填表；改 Prompt / 换模型后用同一流程复跑。

## 九、下一步

- W4-05：导出审查报告与修复建议（把问题清单 + 修复前后对比写为 `review-report.md`，并支持一键复制到剪贴板），可复用本记录的评测语料作为示例。
