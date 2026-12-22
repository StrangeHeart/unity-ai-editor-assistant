# W2-05 · 第一次用 AI 做 Code Review

- 审查对象：`Assets/Editor/Core/LLMClient.cs`（提交 `1cb7a00` 版本）＋ 关联的 `LLMConfig.cs`、`LLMResult.cs`
- 审查者：小信（AI）｜日期：2026-12-22
- 提示词：提示词模板 T2（代码审查）+ 项目约束（AGENTS.md：不阻塞主线程、Key 不写日志/不入库、失败要给可读中文提示）
- 输出要求：按 **Bug / 安全 / 性能 / 可读性** 四类逐条列出，带行号与严重度；**只报有把握的问题**
- 行号说明：以下行号均指 `1cb7a00` 版本的 `LLMClient.cs`（改动后行号会变）

## 审查结论（一句话）

整体结构已经比较稳（无阻塞、错误分类、重试退避、Key 不进日志都做到了）；这次主要风险集中在**取消请求的线程安全**与**异常/输入边界的兜底**，共 13 条，**采纳 5 条**（Bug 3、安全 1、可读性 1），**不采纳 8 条**（性能 3、安全 1、可读性 3、Bug 1）。

## 采纳清单与实施

| 编号 | 类别 | 级别 | 原行号 | 问题 | 建议与实施 |
|---|---|---|---|---|---|
| A1 | Bug | 高 | 139-144、186-207 | 取消回调可能在后台线程执行：`SynchronizationContext.Current == null` 时，`AbortRequest` 会在后台线程直接调 `request.Abort()`（UnityWebRequest 不是线程安全的）；`isFinished` 是普通 `bool`，主线程写、其他线程读存在数据竞争 | 删掉 `SynchronizationContext` + 闭包 + `AbortRequest`；改为在 `while (!operation.isDone)` 逐帧循环里检查 `cancellationToken.IsCancellationRequested` 并在主线程 `Abort()`。取消延迟最多 1 帧（≈16ms），语义不变，少 ~45 行 |
| A2 | Bug | 中 | 67、105、143、147 | 方法注释承诺「不抛异常，统一返回 LLMResult」，但 `BuildRequest` / `SendWebRequest` / `Abort` 若抛异常会直接冒给调用方 | 重试循环里对 `SendOnceAsync` 包 `try/catch`：已取消 → `Cancelled`，其它异常 → 记录警告并返回 `NetworkError`（文案「请求发送失败（未预期异常）：…」），`using` 保证 request 被释放 |
| A3 | Bug | 中 | `LLMConfig.cs` 257、292 | `baseUrl` 只校验「绝对地址」，`ftp://`、`file://` 等协议也能通过 `IsValid`，进 `new UnityWebRequest` 才失败（可能触发 A2） | 新增 `LLMConfig.ValidateBaseUrl`：要求 `http` / `https` 协议；读取校验与保存校验共用，报错文案「baseUrl 只支持 http/https 地址」 |
| B1 | 安全 | 中 | 371-379 | `UnityWebRequest` 默认自动跟随最多 32 次重定向，自定义请求头（含 `Authorization: Bearer <Key>`）会被带到重定向目标，相当于把 Key 发给第三方 | `request.redirectLimit = 0`；`BuildHttpErrorMessage` 增加 3xx 提示、`BuildNetworkErrorMessage` 增加 `redirect` 分支；实测 `POST https://api.deepseek.com/chat/completions`（无 Key）直接返回 401，无重定向，不影响现有调用 |
| D1 | 可读性 | 低 | 311、329 | 超时关键字判断写了两遍，将来只改一处会出现「分类是 Timeout、文案不是超时」的不一致 | 抽 `ContainsTimeoutKeyword(string lower)` 供 `ClassifyNetworkError` 与 `BuildNetworkErrorMessage` 共用 |

## 不采纳清单与理由

| 编号 | 类别 | 级别 | 原行号 | 问题 / 建议 | 不采纳理由 |
|---|---|---|---|---|---|
| B2 | 安全/隐私 | 低 | 93 | `Debug.Log` 打印完整请求体会把用户输入写进 Console 与 `Editor.log`，建议加开关或只打摘要 | W2-02 验收要求「请求体打印到 Console 与 Postman 一致」，学习期这是可观测性手段；第 3 周做流式/多轮时统一加开关并截断，已列为后续项 |
| C1 | 性能 | 低 | 155-164 | 等待时每帧 `await Task.Yield()` + 读 `Stopwatch`（30s ≈ 1800 次续体），建议改用 `completed` 回调 | 编辑器内开销微秒级、可忽略；`Task.Yield` 是 Unity 里不阻塞主线程的最简可靠写法，换回调会引入时序复杂度 |
| C2 | 性能 | 低 | 105、374 | 重试时重新 `Encoding.UTF8.GetBytes(requestJson)` | 最多 2 次重试、每次几百字节，微优化无实际收益 |
| C3 | 性能/健壮性 | 低 | `LLMResult.cs` 94-109 | `WithAttempts` 手动复制 10 个字段，新增属性易漏；建议改为内部 setter | 结果对象对外只读是刻意设计（防调用方改坏）；每次请求最多复制 3 次，有测试 `Result_WithAttempts_UpdatesAttemptsWithoutLosingData` 兜底 |
| D2 | 可读性 | 低 | 274-285 | `BuildHttpErrorMessage` 里的 401/402/429/400/422 魔法数字与 `ClassifyHttpStatus` 重复 | 状态码是行业通用字面量，switch 分支已配中文说明；抽常量多一层跳转，收益低 |
| D3 | 可读性 | 低 | 440-493 | 文件 494 行，DTO 约 60 行，建议拆到单独文件 | DTO 均为 `private` 且只在本类用，同文件便于对照请求/响应结构 |
| D4 | 可读性 | 低 | 133 | `return lastResult ?? ...` 在 `totalAttempts >= 1` 时不可达 | 防御性返回，防止将来改循环条件返回 null；无运行时成本 |
| A4 | Bug（低） | 低 | 74-77 | 空 prompt 抛 `ArgumentException`，与「统一返回 LLMResult」不一致 | 参数校验抛异常符合 .NET 惯例，窗口层调用前已判空；若改成返回结果，会把调用方 bug 藏进 UI 提示里 |

## 改动与验证

- 改动文件：`Assets/Editor/Core/LLMClient.cs`、`Assets/Editor/Core/LLMConfig.cs`、`Assets/Tests/Editor/LLMErrorHandlingTests.cs`、`Assets/Tests/Editor/LLMConfigSecurityTests.cs`
- 新增 4 个测试（共 40 个）：
  - `BuildHttpErrorMessage_Redirect_PointsToBaseUrl`（3xx 提示 + 不重试）
  - `BuildNetworkErrorMessage_Redirect_PointsToBaseUrl`
  - `LoadFrom_NonHttpBaseUrl_IsRejected`
  - `SaveToFile_NonHttpBaseUrl_Throws`
- 离线 `dotnet build` 预检：0 error 0 warning
- Unity 验证（2026-12-22 16:08 ~ 16:11，九思）：
  - 编译 0 error 0 warning
  - Test Runner Run All：**40 个全绿**（首轮 `BuildHttpErrorMessage_401_PointsToApiKey` 爆红 → 根因：W2-03 断言 401 文案含旧路径 `ai-assistant.local.json`，W2-04 改文案指向设置页时漏改该断言 → 已同步为「AI 助手设置」并加注释）
  - `Window/AI 助手` 正常发送能收到回复（验证 `try/catch` 兜底、`redirectLimit = 0`、超时关键字重构未影响正常路径）
  - 请求中点「取消」→ 立即显示 `[已取消] 请求已取消。`，按钮恢复可发送（验证 A1 主线程逐帧检查取消的改写行为等价）

## 心得

- 审查报告里的行号必须自己核对：本次引用的 13 条行号都对照 `git show 1cb7a00` 抽查过，避免把「听起来对」的问题当成真的。
- 「采纳 5 条」里最有价值的是 A1（取消回调线程安全）：它在编辑器主线程场景下**测不出来**——昨天手工点取消也是正常的——只有读代码才能发现无同步上下文时的后台线程 `Abort` 风险。这说明 Code Review 与功能测试互补：测试证明「现在能用」，审查降低「换个调用场景就崩」的概率。
- 改完必须跑**全量**测试：本次全量 Run All 揪出了 W2-04 遗留的红测试（旧文案断言），如果只测新加的 4 条就会继续带着红测试提交。
- 不采纳不是「没做」，理由写清楚才有价值（例：请求体日志留到第 3 周加开关）；记录在案，下次审查能复用。
