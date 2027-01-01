# 第 6 周复盘 · 作品化 — 打磨、文档、开源发布（2027-01-20 ~ 2027-01-26）

> 复盘时间：2027-01-01（提前完成：12-31 提前开工，两天做完 6 项，比计划窗口 01-20 提前 20 天）｜ 状态：✅ 已补全
> 工时口径（2026-12-22 起）：**不统计、不计算任何工时**（不填周工时 / 实际工时，也不做计划 vs 实际对比）；每日完成用时只记在本地 `笔记/每日记录.md`，不在周复盘汇总。
> 模板：`docs/weekly/_template.md` ｜ Excel 同步：已把「进度复盘」第 9 行（第 6 周）的最大收获 / 主要卡点 / 下周调整写入原文件；「任务清单」W6-05 / W6-06 待九思改为「已完成」（不填工时）

## 0. 本周三行（W6-06 验收）

1. **做了什么**：W6-01 ~ W6-06 六项全部完成——设置页请求参数与窗口状态条（`LLMRequestSettings`：EditorPrefs 存温度 / 最大 token / 超时 + 钳制 + `CreateClient`，改完无需重启即生效；`LLMClient` 可选 `temperature` / `defaultMaxTokens`，请求日志首行 `FormatRequestParamsLog` 直接列出生效参数；窗口顶部状态条「就绪 / 请求中…（操作）/ 出错：原因」与参数摘要）；请求用量、费用估算与请求日志（`RequestUsageRecord` / `RequestCostEstimator` / `RequestUsageLog` / `RequestUsageWriter`：服务端 `usage` 优先、缺失按 2 字符 / token 粗估并标注、按 DeepSeek 公开价目估算费用、追加 `Logs/ai-assistant-requests.jsonl` 且结构上拿不到 Key；窗口底部固定显示最近一次请求的耗时 / token / 费用）；项目叙事 README 与 4 张 Unity 实机截图（30 秒看懂 / 四道闸门 / 4 个可复现数字 / 14 项功能 / Mermaid 架构图 / 三步安装 / 4 个示例 / 10 条已知限制 / Roadmap）；掘金技术文章《模型只提议，程序做动作：我在 Unity 编辑器里给 AI 装了四道闸门》（约 1,926 汉字）；MIT `LICENSE` + `docs/release/v1.0.md` + tag `v1.0` + 仓库转公开 + GitHub Release v1.0（演示视频按九思决定暂不录）；**556 个 EditMode 测试全绿**（489 → 519 → 556）；`docs/weekly/week6.md`（本篇）与发布数据快照；`AGENTS.md` 从 v1.0 升到 v1.6。
2. **最大收获**：**第 6 周是把「能跑」变成「可交付」——参数可配置、用量可观测、陌生人 30 秒能看懂、发版是工程动作**。① 可配置 + 可观测：参数存 `EditorPrefs`、请求前 `CreateClient` 重新读快照；用量拆成 4 个纯逻辑文件（usage 优先 / 字符粗估 / 单价表 / 唯一写日志入口不含 Key），窗口底部固定可见；验收时「Console 看不到请求体参数」并非丢参数而是藏在长请求体末尾，补日志首行摘要才让「有没有生效」一眼可查。② 作品化：README 先讲清「是什么 / 给谁用 / 解决什么问题」与四道闸门，再给 4 个可复现数字、实机截图、已知限制；图注只写画面里看得到的内容；技术文章把设计取舍写出来，写清楚才算真懂。③ 发版：转公开前扫密钥 / 本机路径 / 大文件；Release 正文用 GitHub 绝对地址并钉在 tag 上；`b675f0e` 打 tag、`6cfe5c0` 回填不改 tag；不可逆操作先确认后执行。
3. **下周想改的**：第 7 周按九思 2027-01-01 确认**走原计划的 AI NPC 对话 Demo**（加分项）——先把「护栏写进结构」迁移到运行时（断网 / 超时降级为预设台词、连续发送不乱序、最近 N 轮记忆可验证），再用数据决定要不要继续；发布后 24h / 72h 各记一次掘金阅读与 GitHub star / issue，出现真实反馈再排优先级，不因刚发布 0 数据改计划。

## 1. 一句话结论

6 项任务 6/6 完成：第 6 周把「能用的编辑器工具」做成了「公开可访问的 v1.0 作品」——请求参数在设置页可改且无需重启生效、窗口顶部状态可见；每次请求的耗时 / token / 费用估算固定在底部显示并追加 JSONL 日志（不含 Key）；README 重写为面向陌生人的项目叙事（30 秒看懂 / 4 张实机截图 / 14 项功能 / Mermaid 架构图 / 三步安装 / 10 条已知限制）；技术文章在掘金发布；补 MIT `LICENSE`、打 tag `v1.0`、仓库由 private 转 public 并发布 GitHub Release v1.0（演示视频按九思决定暂不录）；测试 489 → 556（+67，W6-03 起纯文档无代码改动）；第 1 ~ 6 周累计 **36/36**；仍是一天半集中做完（12-31 提前开工、01-01 收尾，实际 2 天），没达标的仍是开工天数（目标 ≥ 5 天）；发布约 30 分钟外部反馈为 0（样本不足，24h / 72h 再看）；第 7 周经九思确认按原计划做 AI NPC 对话 Demo，备选方案保留触发条件。

## 2. 任务与产出

> 口径（2026-12-22 起）：**不统计、不计算任何工时**（不填周工时 / 实际工时，也不做计划 vs 实际对比）。每日完成用时只记在本地 `笔记/每日记录.md`，不在周复盘汇总。

| 任务 | 状态 / 日期 | 产出 / 链接（commit、笔记、实测） |
|---|---|---|
| W6-01 设置页与状态提示 | ✅ 12-31 | 新增 `LLMRequestSettings.cs`（147 行：EditorPrefs 存温度 0~2 / 最大 token 64~8192 / 超时 1~300 秒，默认 1.0 / 1024 / 30；钳制、`CreateClient(config)`、`FormatSummary`）；`LLMClient` 构造新增可选 `temperature`（`double?`）与 `defaultMaxTokens`（属性 `Temperature` / `DefaultRequestMaxTokens`），`temperature` 不进 DTO、在请求体末尾字符串拼接（null 时旧请求体逐字节不变），`SendChatStreamAsync` / `SendChatWithMessagesAsync` 的 `maxTokens` 默认 0 = 用客户端默认，`FormatRequestParamsLog` 让三条请求日志**第一行**输出 `temperature=…，max_tokens=…，超时=…s`；设置页新增「请求参数」区（温度滑块 / 最大 token / 超时 / 「应用请求参数」/「恢复默认请求参数」）；窗口顶部状态条 `HeaderStatusKind`（就绪 / 请求中…（操作）/ 出错：原因）+ 参数摘要（`OnEnable` / `OnFocus` 刷新），5 条请求链路改 `LLMRequestSettings.CreateClient(config)` 并接入状态，生成脚本 `max_tokens = max(设置值, 4096)`；测试 489 → **519**（`LLMRequestSettingsTests` 11 + `LLMClientTests` +14 + `AIAssistantWindowTests` +5，新增 30 个）；无头 Unity 519/519 passed，九思实机 6 步验收通过；记录 `docs/practice/W6-01-request-settings-notes.md`；提交 `e7b9730`（9 文件 +890 / −32）+ 文档 `be14e0f`（4 文件 +271 / −56） |
| W6-02 日志、token 统计与成本估算 | ✅ 01-01 | 新增 4 个 Core 文件——`RequestUsageRecord.cs`（178 行：`UsageScenario` 5 种场景；`Create` 优先服务端 `usage`，成功但 usage 为 0 时按 `ContextPacker.EstimateTokens` 2 字符 / token 粗估并置 `TokensEstimated`，失败 / 取消 token 与费用记 0 只留耗时与错误类别）、`RequestCostEstimator.cs`（84 行：单价 chat 输入 2 / 输出 8、reasoner 4 / 16 元每百万 token，未知模型默认 2 / 8 并标「默认单价」）、`RequestUsageLog.cs`（224 行：`FormatDuration` / `FormatCost`（¥ 4 位小数，不变文化）/ `FormatMetrics` / `FormatSummary` / `FormatConsoleLog` / `BuildJsonLine` 纯函数）、`RequestUsageWriter.cs`（93 行：唯一写文件处，追加 `{项目根}/Logs/ai-assistant-requests.jsonl`，UTF-8 无 BOM，失败返回中文原因不抛异常，只写统计字段，**不含 API Key / 请求头**）；`LLMResult.DurationMilliseconds` + `WithDuration`（`WithAttempts` 保留耗时）；`LLMClient` 三个 `Send*` 用 `Stopwatch` 计总耗时（含重试与退避，流式重试循环抽成 `SendChatStreamWithRetryAsync`）；窗口五条链路 6 处 `RecordRequestUsage`（对话 / 审查 / 生成脚本 / 工具选择 / AI 操作每轮 + 强制总结轮）+ 外层滚动之外固定 `DrawUsageFooter`；测试 519 → **556**（`RequestUsageLogTests` 26 + `RequestUsageWriterTests` 9 + `LLMClientTests` +2，新增 37 个）；离线编译 0 / 0，无头 Unity 556/556 passed，九思实机验收 6 步通过；记录 `docs/practice/W6-02-usage-cost-notes.md`；提交 `b4a3b0f`（16 文件 +1,339 / −6）+ 文档 `939a890`（4 文件 +328 / −49） |
| W6-03 写 README（项目叙事） | ✅ 01-01 | 重写仓库 `README.md` 为项目叙事：一句话定位 +「30 秒看懂」（是什么 / 给谁用 / 解决什么问题、四道闸门：只读先审 / 生成但不乱写 / 改场景先确认 / 用量透明、4 个可复现数字）→ 4 张实机截图 → 功能清单 14 项（能做 / 入口 / 状态）→ Mermaid 架构图（窗口层 / 核心层 / 本地存储 / 外部节点）+「一次执行 AI 操作怎么走」+ 分层约束 → 三步安装与配置 → 4 个使用示例（审查 4 雷全中 / 生成脚本 / 确认后改场景 + 失败护栏 / 用量与 JSONL 日志）→ 测试与质量 → 10 条已知限制 → Roadmap → 文档导航 / 目录结构 / 开发约定 → 6 行学习进度；新增 `docs/images/` 4 张实机截图：`01-main-window.png`（1920×1030，262 KB，审查 `BadExample.cs` 4 条卡片 + 底部用量）、`02-tool-confirm.png`（454×209，9 KB，`rename_objects` 确认框）、`03-tool-summary.png`（1920×1029，381 KB，两次 `set_property` ✓ +「AI 操作完成：共 3 轮模型请求，执行 3 个工具调用（可 Ctrl+Z 撤销）」+ Hierarchy / Inspector 已改）、`04-generate-script.png`（1920×1030，228 KB，`BatchAddPrefixTool` 五项 ✓ + 代码预览 + 保存按钮）；新增 `docs/images/README.md`（截图清单 / 截法 / 脱敏要求 / 同名覆盖约定）与 `docs/practice/W6-03-readme-notes.md`；`AGENTS.md` v1.3（+3 条已知坑）；README 38 个本地链接 0 缺失、4 张图人工复核无 Key / 无配置文件 / 无无关窗口；纯文档无代码改动，测试仍 556；提交 `5498522`（9 文件 +423 / −58） |
| W6-04 发布一篇技术文章 | ✅ 01-01 | 新增 `docs/articles/w6-04-technical-article.md`（《模型只提议，程序做动作：我在 Unity 编辑器里给 AI 装了四道闸门》；5 节：为什么做 / 架构三个唯一入口 / SSE 字节级难点 / Tool Calling 安全闭环 / 评测·用量与收获；约 1,926 汉字，含英文 / 数字词约 2,162 字；3 张图引用）与 `docs/articles/w6-04-publish-guide.md`（主 / 备选标题、88 字摘要、标签、配图上传表、掘金 / 知乎 / 公众号步骤、发布前检查清单）；九思 2027-01-01 约 21:00 在掘金发布（作者 九思152；页面 5 节与正文一致；实际配图 2 张：01 主窗口 / 03 执行结果，草稿中的 02 确认框图未上传，按「配 2 张图」达标）；回填**规范链接** <https://juejin.cn/post/7725440102507905051> 到 `README.md`（「技术文章」入口 / Roadmap W6-04 ✅ / 4/6）、`docs/ARCHITECTURE.md`、`AGENTS.md` v1.4；记录 `docs/practice/W6-04-article-notes.md`；纯文档无代码改动，测试仍 556；提交 `220df76`（6 文件 +266 / −19） |
| W6-05 录演示视频 + GitHub Release | ✅ 01-01 | 演示视频按九思决定**暂不录**（不阻塞 v1.0）；新增 MIT `LICENSE`（Copyright (c) 2027 StrangeHeart）与 `docs/release/v1.0.md`（GitHub Release 正文源稿 4,226 字符：能做什么 / 四道闸门 / 4 个可复现数字 / 三步上手 / 第 6 周里程碑 / 已知限制 / 文档；链接全用 GitHub 绝对地址 + `raw.githubusercontent.com/.../v1.0/...` 图片）；`README.md` 版本行 `v1.0（2027-01-01）` · `MIT`、新增「发布版本」节、Roadmap W6-05 ✅、文档导航与目录结构补 `docs/release/` 与 `LICENSE`、新增「许可证」节、学习进度 5/6；`AGENTS.md` v1.5（发版验收项 + 已知坑「发版与 Release」）；`docs/demo/README.md` 注明 W6-05 复核仍不录；发布前扫描 `sk-` 密钥 / 本机路径 / 邮箱 0 命中（入库二进制仅 4 张截图），清理 3 处转义反引号残留；提交 `b675f0e`（7 文件 +132 / −21）推送 `220df76..b675f0e`；打 annotated tag `v1.0`（对象 `8aa78ce` → `b675f0e`）并推送；九思确认「转公开并发布 Release」「MIT」后 PATCH 仓库 `private:false` → **public**，POST 创建 GitHub Release（id `506495973`，`2027-01-01T13:20:59Z` 即北京 21:20:59，name `v1.0 — Unity 编辑器 AI 助手`，正文与源稿 4,226 / 4,226 逐字符一致）；未登录访问仓库首页 / `/releases` / Release 页 / LICENSE / raw README / raw 图片 / raw 发布说明均 200；回填提交 `6cfe5c0`（4 文件 +80 / −9）推送 `b675f0e..6cfe5c0`；记录 `docs/practice/W6-05-release-notes.md`；纯文档无代码改动，测试仍 556 |
| W6-06 第 6 周复盘 | ✅ 01-01 | 本篇 `docs/weekly/week6.md`（发布数据快照、24h / 72h 观察口径、第 7 周决定与备选触发条件、验收对照）；发布数据取自 GitHub API（star / fork / watch / open issues / license / traffic / Release）与掘金页面（阅读数前台不显示，待创作中心补录）；九思 2027-01-01 21:30 确认第 7 周**按原计划做 AI NPC 对话 Demo**；同步 `README.md`（学习进度 6/6、Roadmap、`docs/weekly/` 导航）、`AGENTS.md` v1.6（周复盘与发布数据口径）、`docs/ARCHITECTURE.md`（头部 / §2 / §3 / §4 / §4.1 / §4.9 / §10.1）；Excel「进度复盘」第 9 行（第 6 周）写入最大收获 / 主要卡点 / 下周调整；本次 W6-06 文档提交 |

- **开工天数：2 / 7**（12-31 提前开工、01-01 收尾；本周计划窗口 2027-01-20 ~ 01-26，属提前开工并提前收尾）。目标 ≥ 5 天未达，原因同前几周：任务拆分细、前 5 周已有测试与文档基础，AI 协作直接产出完整文件，两天内分段把 6 项做完，没有主动分散到每天。
- **本周提交**：12-31 ~ 01-01 共 **9 次**（截至 `6cfe5c0`，均已推送 `origin/main`）——`e7b9730`（W6-01）→ `be14e0f`（W6-01 文档）→ `849ee06`（W5-06 收尾：demo 视频暂时跳过的文档同步）→ `b4a3b0f`（W6-02）→ `939a890`（W6-02 文档）→ `5498522`（W6-03）→ `220df76`（W6-04）→ `b675f0e`（W6-05 发布材料，tag `v1.0` 指向它）→ `6cfe5c0`（W6-05 回填）；W6-06 为本次文档提交（第 10 次，不计入上方口径）。全仓库到 `6cfe5c0` 共 68 次提交（`git rev-list --count`），含本次为 69 次。
- **本周交付物**：`Assets/Editor/Core/` 新增 `LLMRequestSettings.cs`、`RequestUsageRecord.cs`、`RequestCostEstimator.cs`、`RequestUsageLog.cs`、`RequestUsageWriter.cs`；`Assets/Editor/Core/LLMClient.cs` / `LLMResult.cs`、`Assets/Editor/UI/AIAssistantSettingsWindow.cs` / `AIAssistantWindow.cs`（2,796 行）更新；`Assets/Tests/Editor/` 新增 `LLMRequestSettingsTests.cs`、`RequestUsageLogTests.cs`、`RequestUsageWriterTests.cs` 及 `LLMClientTests.cs` / `AIAssistantWindowTests.cs` 更新（共 **556** 个测试）；仓库根 `LICENSE`（MIT）、`README.md`（304 行）、`AGENTS.md`（v1.1 → v1.6）、`docs/ARCHITECTURE.md`；`docs/images/`（4 张实机截图 + `README.md`）、`docs/articles/`（正文源稿 + 发布指南）、`docs/release/v1.0.md`、`docs/weekly/week6.md`、`docs/demo/README.md`、`docs/practice/W6-01 ~ W6-05` 五份记录。

### 本周关键数字

| 指标 | 结果 |
|---|---|
| 测试总数 | 489 → 519（W6-01 +30）→ **556**（W6-02 +37）；W6-03 ~ W6-06 无代码改动 |
| 新增 Core 脚本 | 5 个：`LLMRequestSettings`（147 行）、`RequestUsageRecord`（178）、`RequestCostEstimator`（84）、`RequestUsageLog`（224）、`RequestUsageWriter`（93） |
| 新增测试文件 | 3 个：`LLMRequestSettingsTests`（11）、`RequestUsageLogTests`（26）、`RequestUsageWriterTests`（9）；`LLMClientTests` +16、`AIAssistantWindowTests` +5 |
| 代码提交量 | W6-01 `e7b9730` 9 文件 +890 / −32；W6-02 `b4a3b0f` 16 文件 +1,339 / −6 |
| 窗口 / 设置页 | `AIAssistantWindow.cs` 2,796 行；`AIAssistantSettingsWindow.cs` 460 行 |
| 功能清单 | README **14 项**（W6-01 第 13 项、W6-02 第 14 项） |
| README | 304 行，38 个本地链接 0 缺失；4 张实机截图（1920×1030 ×3 + 454×209 ×1，单张 ≤ 500 KB，脱敏复核通过） |
| 技术文章 | 约 1,926 汉字（含英文 / 数字词约 2,162）；5 节；2 张配图；掘金 <https://juejin.cn/post/7725440102507905051> |
| 发布材料 | MIT `LICENSE`；`docs/release/v1.0.md` 4,226 字符，与 GitHub Release 正文逐字符一致（4,226 / 4,226） |
| 发布 | tag `v1.0`（annotated，对象 `8aa78ce` → `b675f0e`）；Release id `506495973`，`2027-01-01T13:20:59Z`（北京 21:20:59）；仓库 private → public；release 自动源码 zip / tar.gz（`assets` 0 个） |
| 仓库规模 | 210 个入库文件（`6cfe5c0`），1,830 KB；68 次提交（含本次 69） |
| 公开数据（21:30） | star 0 / fork 0 / watch 0 / open issue 0；traffic 浏览 1 次 / 独立 1 人（含自检）、clone 0、来源 github.com 1；掘金阅读 / 点赞 / 收藏 / 评论前台不可见，待后台补录 |
| 文档版本 | `AGENTS.md` v1.0 → v1.1 → v1.2 → v1.3 → v1.4 → v1.5 → **v1.6**；`docs/weekly/` 补到 `week6.md`（week1 ~ week6 齐） |

## 3. 最大收获（能讲给别人听）

1. **可配置 + 可观测，工具才能长期放心用**：参数不再写死——温度 / 最大 token / 超时存 `EditorPrefs`，设置页可改，每次请求前 `LLMRequestSettings.CreateClient(config)` 重新读快照，改完无需重启 / 重编译即生效；顶部状态条统一承接五条请求链路的「就绪 / 请求中…（操作）/ 出错：原因」并显示当前参数摘要。用量侧把「估算口径」拆成 4 个纯逻辑文件：`RequestUsageRecord`（服务端 `usage` 优先，缺失按 2 字符 / token 粗估并标 `TokensEstimated`，失败 / 取消记 0 + 错误类别）、`RequestCostEstimator`（chat 2 / 8、reasoner 4 / 16 元每百万 token，未知模型默认价并标注）、`RequestUsageLog`（摘要 / Console / JSON 行，不变文化、¥ 4 位小数）、`RequestUsageWriter`（唯一写盘点，只拿得到统计字段，**结构上拿不到 Key**）。验收时踩到「Console 看不到请求体里的 `"max_tokens":2048` / `"temperature":0.5`」——参数其实没丢，只是拼在长请求体末尾（System Prompt 在前），于是补 `FormatRequestParamsLog` 把生效参数放到日志**第一行**，并加设置 → 客户端 → 请求体的链路测试锁定；可观测不是「多打日志」，而是「关键状态一眼能看到」。
2. **作品化 = 把「能用」变成「陌生人 30 秒能看懂、看得见、能复现」**：README 先回答「是什么 / 给谁用 / 解决什么问题」与四道闸门（只读先审、生成但不乱写、改场景先确认、用量透明），再给 4 个可复现数字、4 张 Unity 实机截图（人工复核无 Key / 无配置文件 / 无无关窗口）、14 项功能、Mermaid 架构图、三步安装、4 个示例、10 条已知限制与 Roadmap；图注只写画面里看得到的内容（03 截图实际可见两次 `set_property` 的 ✓ 与「AI 操作完成：共 3 轮模型请求，执行 3 个工具调用」，不写看不到的 `[AI 总结]`）。技术文章把设计取舍写出来：为什么是四道闸门、三个唯一入口（`ToolExecutor` / `GeneratedScriptWriter` / `RequestUsageWriter`）、SSE 字节级约束、Tool Calling 的确认与回滚闭环、评测与用量——写清楚的过程，就是重新检查自己是不是真懂。
3. **发布是工程动作，不是点一下按钮**：转公开前先扫描 `sk-` 密钥 / 本机路径 / 邮箱（0 命中）、确认入库二进制只有 4 张截图、`Logs/` 与生成脚本未入库；`docs/release/v1.0.md` 作为 Release 正文源稿，链接全部用 GitHub 绝对地址与 `raw.githubusercontent.com/.../v1.0/...`（相对链接在 Release 页会 404）；发布材料提交 `b675f0e` 上打 annotated tag `v1.0`，先推 `main` 再推 tag，回填 Release 链接与记录放第二个提交 `6cfe5c0`，**tag 不移动**；转公开与建 Release 属不可逆对外操作，先用选项得到九思确认（「转公开并发布 Release」「MIT」）再调用 GitHub API 执行；发布后逐项验证未登录访问仓库首页 / Release / LICENSE / raw 文件全部 200、Release `body` 与源稿逐字符一致（4,226 / 4,226）。

## 4. 卡点与解决

| 卡点 | 怎么解决的 / 还没解决 | 以后怎么避免 |
|---|---|---|
| 验收时 Console 看不到请求体含 `"max_tokens":2048` / `"temperature":0.5`（W6-01） | 审查确认参数已发送，只是拼在长请求体末尾；新增 `FormatRequestParamsLog` 让请求日志第一行写 `temperature=…，max_tokens=…，超时=…s`，并加设置 → 客户端 → 请求体链路测试 | 验收口径写清「看哪一行」；关键参数用日志首行摘要显式暴露，不只让用户去翻请求体原文 |
| 流式代理可能不带 `usage`、费用是估算不是账单（W6-02） | 服务端 `usage` 优先，缺失按 2 字符 / token 粗估并标「按字符粗估」「默认单价」；窗口底部与文档写明「估算不是账单」 | 估算与账单分开表述；兜底路径在界面显式标注，不假装精确 |
| 九思截的整屏图 1920×1030 超出原建议宽度 1200–1600（W6-03） | `docs/images/README.md` 改为允许整屏 1920×1030 与对话框特写（02 为 454×209），单张 ≤ 500 KB；GitHub 自适应缩放 | 截图规范按真实产物调整；截图必须人工复核脱敏与画面一致 |
| 图注与实机画面不符：原写 03 可见 `[AI 总结]`（W6-03） | 按实机画面改为「两次 `set_property` ✓ + AI 操作完成：共 3 轮模型请求，执行 3 个工具调用」，同步 README / `docs/images/README.md` / 记录 / ARCHITECTURE | 图注只写画面里看得到的内容；发布前对照原图逐张核对 |
| 掘金链接 `/spost/7725440102507905051` 是分享短链，桌面浏览器 404（W6-04） | WebFetch 与 `curl -L` 确认规范链接 `https://juejin.cn/post/7725440102507905051` 正常，回填统一用 `/post/` | 平台分享短链先验证再写进文档；链接口径写进 `AGENTS.md` 已知坑 |
| 仓库 private 时文章 / README 里的 GitHub 链接对读者 404（W6-04） | 记录为遗留，W6-05 转公开后恢复，不改文章 | 对外内容里的链接先确认目标可见性；转公开节奏写进计划 |
| Release 正文里的相对链接在 Release 页失效（W6-05） | 源稿与 Release 正文全部改 GitHub 绝对地址与 raw `v1.0` 图片地址；回读 `body` 与源稿逐字符一致 | 发布页正文按「脱离仓库也能点开」写链接；图片钉到 tag |
| 转公开不可逆（W6-05） | 先扫描密钥 / 本机路径 / 大文件与入库二进制，再用选项确认「转公开并发布 Release」「MIT」后调用 GitHub API 执行 | 不可逆对外操作先确认后执行；发布前扫描当作固定步骤 |
| raw 偶尔超时（000）、`assets: []` 看起来空（W6-05） | raw 访问重试即 200；源码 zip / tar.gz 由 GitHub 自动提供，`assets` 为空属正常 | 发布后验证区分「真的缺」与「GitHub 延迟 / 自动提供」 |
| 文档残留 3 处转义反引号 `\``（W6-05） | 用 Python 精确替换清理 `docs/ARCHITECTURE.md` 2 处、`docs/practice/W4-02-review-prompt-notes.md` 1 处 | 批量脚本注意反引号转义；提交前 grep 自查 |
| 发布约 30 分钟数据为 0、掘金前台不显示阅读 / 点赞数（W6-06） | 记「样本不足」，写明 24h / 72h 观察节点与阈值；前台只确认可访问内容（标题 / 作者 / 5 节 / 2 图 / 文末链接），后台数据待九思在创作中心补录，不编数字 | 讲数据必须带时间与来源；反馈指标先定观察窗口再判断；后台数据留给作者本人看 |

## 5. 下周调整（最多 3 条，可执行）

- [ ] **第 7 周按原计划做 AI NPC 对话 Demo**（九思 2027-01-01 确认）：第一动作按 W7-01——新建空场景，Capsule 当 NPC + 简单 UGUI 对话面板（输入框、发送按钮、气泡文本、清空按钮），**先用硬编码 3 条回复跑通 UI 流程**（发送 → 等待中 → 逐字显示 → 完成）再接 LLM；复用 `LLMClient` / SSE 的经验，但注意运行时程序集与 Editor-only 的边界。
- [ ] **把第 6 周的「护栏写进结构」迁移到运行时**：W7-02 人设 System Prompt + 最近 N 轮记忆（打印 messages 长度验证截断）；W7-03 超时 / 限流提示 / 断网降级为预设台词且不卡死 / 停止生成 / 连续发送不乱序；**止损线**：W7-01 ~ W7-03 自测未过验收线（连续对话 < 5 轮偏离人设、断网卡死不降级、连续发送乱序未修）或连续两天无推进 → 转备选方案（W7-04 作品集页 + W7-05 STAR 话术 + 投递），并在 `week7.md` 写明原因。
- [ ] **发布后观察 + 沿用硬习惯**：01-02 晚（24h）与 01-04 晚（72h）各记一次掘金阅读 / 点赞 / 收藏 / 评论与 GitHub star / fork / issue，写进状态卡或 `week7.md`；出现真实反馈 / issue 记进 `进度/当前状态.md` 与 v1.x Roadmap；改文案 / 常量 / Prompt / 接口全量 `Run All`（当前 556 个）；改 `EditorToolDefinitions` 后重新导出 `tools.json`；改 `ReviewPrompt` / 解析器 / 换模型按 `AGENTS.md` §9 复跑 5 次评测；用 AI 助手前关 Clash 系统代理；push 先直连 HTTP/1.1 重试。

## 6. 需要 AI / 计划调整的事项

- **计划不用改**：第 6 周 6/6 完成，第 1 ~ 6 周累计 **36/36**；第 7 周按原计划「AI NPC 对话 Demo」（加分项，6 项）进行（九思 2027-01-01 21:30 确认）；备选方案保留——跳过 NPC Demo，收缩为作品集页 + STAR 话术 + 投递（触发条件见 §5 / §8）。
- **第 7 周第一件事（可执行动作）**：读 `周计划/第07周-AI-NPC对话Demo/README.md` 的 W7-01 节：新建空场景 → Capsule + 简单 UGUI 对话面板 → 硬编码 3 条回复跑通 UI 流程 → 再接 LLM。
- **需要同步到状态卡的注意**：`AGENTS.md` 升 **v1.6**（周复盘与发布数据口径；`docs/weekly/` 到 `week6.md`）；`docs/weekly/week6.md` 已入库；发布数据是 **2027-01-01 21:30 的静态快照**，后续 24h / 72h 的观察值补到状态卡 / `week7.md`，不回改 `week6.md` 历史快照；演示视频仍暂不录（按 `docs/demo/README.md` 需要时补录，补录后更新 README / Release Notes、不移动 tag `v1.0`）。
- **遗留问题**：无代码遗留；待九思：① Excel「任务清单」把 **W6-05 / W6-06** 改为「已完成」（W6-01 ~ W6-04 已是「已完成」，均不填工时）；② 掘金创作中心 24h 后补阅读 / 点赞 / 收藏 / 评论到状态卡；③ 环境提醒（用 AI 助手前关 Clash 系统代理；push 偶发失败重试直连 HTTP/1.1）。

## 7. 验收对照

第 6 周交付 / 验收标准（第 6 周 README 顶部）：
- [x] GitHub 公开仓库有 README / 截图 / Release——仓库已 **public**（2027-01-01 21:20 左右，`visibility: public`，MIT），README 项目叙事 + 4 张实机截图（`docs/images/`），GitHub Release v1.0 已发布 <https://github.com/StrangeHeart/unity-ai-editor-assistant/releases/tag/v1.0>（正文与 `docs/release/v1.0.md` 逐字符一致 4,226 / 4,226），未登录访问仓库首页 / Release / LICENSE / raw 文件均 200
- [x] 文章发布——掘金《模型只提议，程序做动作：我在 Unity 编辑器里给 AI 装了四道闸门》<https://juejin.cn/post/7725440102507905051>（2027-01-01 约 21:00；约 1,926 汉字；配图 2 张 01 / 03；文末 GitHub 链接已随仓库公开对读者生效；完成 1 个平台达标）
- [ ] ~~2–3 分钟演示视频~~——**九思决定暂不录**（不阻塞 v1.0 验收；脚本 / 分镜 / 录制清单保留在 `docs/demo/README.md`，需要时按清单补录，补录后更新 README / Release Notes、**不移动 tag `v1.0`**）

W6-01 ~ W6-06 分项验收：
- [x] W6-01 修改设置后无需重启即生效；请求中界面有明确状态——设置页「请求参数」区 + `CreateClient` 每次请求前重建客户端；顶部状态条（就绪 / 请求中…（操作）/ 出错：原因）与参数摘要；九思实机 6 步验收通过；测试 489 → 519
- [x] W6-02 窗口显示最近一次请求耗时与 token；日志文件中无密钥——窗口底部固定「请求用量与费用估算」；`Logs/ai-assistant-requests.jsonl` 每行一条 JSON（字段固定，测试断言不含 `key` / `authorization` / `bearer`）；测试 519 → 556
- [x] W6-03 公开仓库首页 README 完整，含截图与 3 步安装说明——`README.md`（30 秒看懂 / 4 张截图 / 14 项功能 / Mermaid 架构图 / 三步安装 / 4 示例 / 10 条已知限制 / Roadmap；38 个本地链接 0 缺失）；仓库公开后首页可访问
- [x] W6-04 文章发布并附 GitHub 链接；至少完成 1 个平台——掘金；规范链接 `/post/7725440102507905051` 可访问，文末 GitHub 链接生效
- [x] W6-05 GitHub Release v1.0 发布——tag `v1.0`（对象 `8aa78ce` → `b675f0e`）、Release id `506495973`、`2027-01-01T13:20:59Z`（北京 21:20:59）、未登录可访问；视频行见上（暂缓）
- [x] W6-06 `docs/weekly/week6.md` 完成；决定第 7 周走 NPC Demo 或备选方案——本篇 + §8 决定：**按原计划做 AI NPC 对话 Demo**（九思 2027-01-01 21:30 确认），备选方案与触发条件保留

## 8. 发布数据、反馈与第 7 周决定

### 8.1 数据快照（截至 2027-01-01 21:30 北京时间）

| 指标 | 数值 | 来源 / 说明 |
|---|---|---|
| 仓库可见性 / 许可 | public / MIT | GitHub API（`private: false`、`license: MIT`、`default_branch: main`） |
| star / fork / watch | 0 / 0 / 0 | GitHub API |
| open issues | 0 | GitHub API（Issues 已开启） |
| 仓库大小 / 入库文件 | 1,830 KB / 210 个文件 | `git ls-files`（`6cfe5c0`）；W6-06 文档提交后 211 个 |
| 提交数 | 68（截至 `6cfe5c0`） | `git rev-list --count`；含本次 W6-06 为 69 |
| GitHub Release | v1.0，id `506495973`，`2027-01-01T13:20:59Z`（北京 21:20:59），draft / prerelease false，`assets` 0 个 | GitHub API；源码 zip / tar.gz 由 GitHub 自动提供 |
| 仓库流量（traffic） | 浏览 1 次 / 独立访客 1；clone 0；来源 github.com 1 | GitHub traffic API（最近 14 天，**含自检访问**，有统计延迟） |
| 掘金文章 | 已发布（约 21:00），5 节 / 约 1,926 汉字 / 2 张图；作者 九思152 | 页面可访问；标题、正文、2 张图、文末 GitHub 链接均正常 |
| 掘金阅读 / 点赞 / 收藏 / 评论 | **前台未公开显示**，待九思在掘金创作中心补录 | WebFetch 页面只有标题 / 作者 / 正文；HTML 里计数字段被混淆，接口需签名；建议 01-02 21:00 后截一次后台数据 |
| 外部反馈 | 0 条（无 star / issue / 评论） | 发布约 30 分钟、仓库公开约 10 分钟 |

**怎么看这组数据**：

- **时间太短，0 不是结论**：掘金发布约 30 分钟、GitHub 公开约 10 分钟，样本不足以推出「没人要」或「需求成立」。GitHub traffic 的 1 次浏览是自检，不代表外部访问；掘金阅读数要等后台。
- **观察节奏与阈值**：01-02 晚（24h）与 01-04 晚（72h）各记一次。
  - 24h 阅读 < 100 且 0 互动，或 72h 仍 0 star / 0 评论 → **不改主作品**，按计划完成第 7 周 NPC Demo，并把 W7-04 作品集页与 W7-05 STAR 话术按时做完（作品集页与简历才是投递转化入口）。
  - 出现真实 issue / 评论（如希望支持更多工具、安装问题、想用于自己的工程）→ 记进 `进度/当前状态.md` 遗留与 v1.x Roadmap，在下一周调整里排优先级，不临时打乱第 7 周计划。
- **反馈渠道**：掘金评论区、GitHub Issues、GitHub star / fork 通知。

### 8.2 第 7 周决定

- **决定（九思 2027-01-01 21:30 确认）：第 7 周按原计划做 AI NPC 对话 Demo**（W7-01 ~ W7-06，第二作品 / 加分项）。
- **理由**：① 简历与作品集需要「编辑器工具 + 运行时 AI」两个场景，NPC Demo 补上运行时流式对话、记忆与降级这一面；② 可复用第 2 ~ 6 周的 `LLMClient` / SSE / 错误分类 / 用量记录 / 测试写法，边际成本低；③ 作品集页（W7-04）与 STAR 话术（W7-05）都需要第二个项目作素材；④ 现在 0 数据是发布不足 1 小时的结果，不足以作为否定信号。
- **备选方案（保留，触发即切换）**：跳过 NPC Demo，第 7 周收缩为 W7-04 作品集页 + W7-05 STAR 话术 + 简历投递 / 模拟面试。**触发条件**：W7-01 ~ W7-03 做完后自测未过验收线（连续对话 < 5 轮偏离人设 / 断网卡死不降级 / 连续发送乱序未修）或连续两天没有推进 → 止损切换，并在 `docs/weekly/week7.md` 记录原因。
- **第 7 周验收线（来自第 7 周 README）**：能与 NPC 连续对话 ≥ 5 轮不崩人设；对话可清空；作品集页面可访问。
