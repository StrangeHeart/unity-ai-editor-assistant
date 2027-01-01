# W6-03 项目叙事 README（30 秒看懂 / 截图 / 架构图 / 三步安装 / 使用示例 / 限制 / Roadmap）

> 日期：2027-01-01 ｜ 任务：第 6 周 · W6-03「写 README（项目叙事）」｜ 对应文档：仓库 `README.md` 重写（本次 `docs(readme)` 提交）+ `docs/images/`

## 一、这一步要解决什么

前 5 周把功能做出来了，但仓库首页 `README.md` 还是「学习日志 + 功能清单草稿」：14 项功能表、一段很长的 8 周学习进度、几行草稿式的已知限制。面试官 / 陌生人打开仓库，30 秒内看不到「这是什么、给谁用、凭什么信、怎么跑起来」。

W6-03 把首页重写成**项目叙事**：

1. **30 秒看懂**：一句话定位 + 它是什么 / 给谁用 / 解决什么问题 + 四道闸门（只读先审、生成但不乱写、改场景先确认、用量透明）+ 四个可复现的数字；
2. **证据**：4 张 Unity 实机截图（主窗口 / 确认框 / 执行结果与总结 / 脚本生成区）+ 功能清单 14 项（保留「你能做什么 / 入口 / 状态」三列）；
3. **架构图**：Mermaid `flowchart`——窗口层 / 核心层 / 本地存储 + LLM API + 场景，一眼看清「哪些是纯逻辑、哪些是唯一写入口、数据落在哪」；
4. **三步安装与配置**：拿到工程（`git clone` + Unity 2022.3.17f1c1）→ 配模型与 Key（三级优先 + 请求参数）→ 打开窗口开始用（附无 Key 也能跑的 556 测试自检）；
5. **使用示例**：审查 4 雷全中 / 生成 Editor 脚本 / 自然语言改场景（确认后执行 + Ctrl+Z）/ 窗口底部用量与 JSONL 日志；
6. **测试与质量、已知限制、Roadmap、文档导航、目录结构、开发约定、学习背景与进度**（学习进度压成 6 行表格，细节指向 `docs/weekly/` 与 `docs/practice/`）。

## 二、README 新结构

| 章节 | 内容 | 对应验收 / 目的 |
|---|---|---|
| 标题 + 一句话定位 | 「审代码 → 写 Editor 脚本 → 改场景」的本地 AI 助手；模型只提议、动作在本地 | 一句话定位 |
| 30 秒看懂 | 它是什么 / 给谁用 / 解决什么问题；四道闸门；四个可复现数字 | 「先写 30 秒看懂」 |
| 界面截图 | 4 张实机截图 + 图注（`docs/images/01` ~ `04`，说明见 `docs/images/README.md`） | 含截图 |
| 功能列表 | 14 项功能表（能做 / 入口 / 状态），W5-06 草稿转完整版 | 功能列表 |
| 架构图 | Mermaid 流程图 + 「一次执行 AI 操作怎么走」+ 分层约束四条 | 架构图 |
| 三步安装与配置 | 第 1 步拿到工程（含拷 `Assets/Editor` 到已有工程）→ 第 2 步模型与 Key（三级优先、JSON 示例用占位 Key、请求参数）→ 第 3 步打开窗口 + 556 测试自检 | 3 步安装说明 |
| 使用示例 | 示例 1 代码审查 / 示例 2 生成脚本 / 示例 3 自然语言改场景 + 失败护栏 / 示例 4 用量与 JSONL | 使用示例 |
| 测试与质量 | 556 个 EditMode 测试覆盖点、真实接口试跑、无头 Unity | 可信度 |
| 已知限制 | 平台 / 接口 / 工具集 / 生成脚本 / 代码审查 / 上下文 / 会话 / 费用 / 网络 / 语言（10 条） | 已知限制 |
| Roadmap | v1.0 第 6 周 5 项（W6-01/02/03 已完成、W6-04/05 待做）+ 第 7 周 NPC Demo + v1.x | Roadmap |
| 项目文档导航 | ARCHITECTURE / practice / weekly / demo / images / tools.json / AGENTS | 延伸阅读 |
| 目录结构 / 开发约定 | 精简目录树；不入库产物、Key 红线、测试与评测复跑 | 上手 |
| 学习背景与进度 | 6 行表格（第 1 ~ 5 周 ✅ + 第 6 周 3/6 进行中，链到 `docs/weekly/weekN.md`） | 保留 8 周计划上下文但不占屏 |

## 三、截图（`docs/images/`）

4 张 Unity 实机截图由九思在 Unity 2022.3.17f1c1 中截取，文件名固定，README 按名引用；以后换图同名覆盖即可，不改 README。截图要求、每张的截法与脱敏清单写在 `docs/images/README.md`：

| 文件 | 画面 | README 位置 |
|---|---|---|
| `01-main-window.png` | 主窗口：顶部状态条 + 审查结果卡片 + 底部「请求用量与费用估算」 | 「界面截图」主图 |
| `02-tool-confirm.png` | 「确认执行 AI 操作」确认框（工具名 + 参数 + 撤销提示） | 「界面截图」② |
| `03-tool-summary.png` | 确认执行后：Hierarchy 变化 + 输出区两次 `set_property` 的 ✓ 结果与「AI 操作完成：共 3 轮模型请求，执行 3 个工具调用（可 Ctrl+Z 撤销）」+ 底部状态行 | 「界面截图」③ |
| `04-generate-script.png` | 「脚本生成」区：类名 / 保存路径 / 五项 ✓ / 代码预览 / 保存按钮 | 「界面截图」④ |

脱敏：画面不出现 API Key、`%APPDATA%` 配置文件、无关窗口；设置页 API Key 输入框保持为空（本版未放设置页截图，如后续补 `05-settings-request-params.png` 再加引用）。

**实际入库（2027-01-01）**：九思截了 4 张图（原文件名 `01.png` ~ `04.png`），已按约定改为固定文件名并入库：

| 文件 | 尺寸 | 大小 | 实际画面 |
|---|---|---|---|
| `01-main-window.png` | 1920×1030 | 约 262 KB | 整屏 AI 窗口：`BadExample.cs` 审查 4 条问题卡片（高 / 中 / 低）+ 底部请求用量（`审查 · 模型 deepseek-chat · 耗时 1.26s · 输入 852 / 输出 233 / 合计 1,085 tokens · 费用约 ¥0.0036`） |
| `02-tool-confirm.png` | 454×209 | 约 9 KB | 仅确认框特写：`rename_objects`、`{"keyword":"Cube","prefix":"Prop_"}`、撤销提示、执行 / 取消 |
| `03-tool-summary.png` | 1920×1029 | 约 381 KB | 整屏 Unity 编辑器：AI 窗口（两次 `set_property` 的 ✓ 结果与「AI 操作完成：共 3 轮模型请求，执行 3 个工具调用（可 Ctrl+Z 撤销）」+ 底部状态行）+ Hierarchy（`Prop_Cube` / `Prop_Cube (1)` / `Sphere`）+ Inspector（`Prop_Cube` Static 勾选） |
| `04-generate-script.png` | 1920×1030 | 约 228 KB | 整屏 AI 窗口：`BatchAddPrefixTool`、保存路径、五项检查 ✓、代码预览、保存 / 复制按钮、底部用量（`生成脚本 · 耗时 3.09s · 合计 1,311 tokens · 费用约 ¥0.0075`） |

尺寸说明：整屏图为 1920×1030（略超出原建议的 1200–1600 px），单张均 ≤ 500 KB，GitHub 会自适应缩放；`02` 为对话框特写（454×209）。`docs/images/README.md` 的通用要求已改为允许整屏与对话框特写，并补了「当前入库截图」表。

## 四、架构图（Mermaid）

- 用 GitHub 原生支持的 Mermaid `flowchart LR`，分三个子图：**窗口层**（`AIAssistantWindow` / `AIAssistantSettingsWindow`）、**核心层**（`LLMConfig` / `LLMRequestSettings` / `LLMClient` / Prompt 与解析 / 工具执行 / 请求用量）、**本地存储**（`%APPDATA%` 配置 / `Logs/ai-assistant-requests.jsonl` / `Assets/Editor/Generated/` / `EditorPrefs`），外加 `LLM API` 与 `Unity 场景 / 选中脚本` 两个外部节点。
- 边只画已存在的事实：`CreateClient 快照`、`HTTPS / SSE`、`用户确认后 → ToolExecutor → Undo 组 / 失败回滚`、`保存确认后 → Generated`、`DurationMilliseconds → 请求用量 → jsonl`。
- 图下补「一次执行 AI 操作怎么走」文字链路与分层约束（Core 不依赖 UI；`ToolExecutor` 唯一改场景入口；`RequestUsageWriter` 唯一写用量日志入口；仅 Editor 程序集），细节指向 `docs/ARCHITECTURE.md`。

## 五、验证

- **链接检查**：README 中的相对链接（`docs/ARCHITECTURE.md` / `docs/practice/` / `docs/weekly/` / `docs/demo/README.md` / `docs/images/README.md` / `tools.json` / `AGENTS.md` / `docs/weekly/week1.md` ~ `week5.md`）与 4 张截图文件逐一存在性校验通过；Mermaid 代码块语法自检（节点标签均加引号、无未转义括号）。
- **数字核对**：556 测试（`ARCHITECTURE.md` §7.7 口径）、14 项功能、评测基线（4 雷 5 轮 / 行号 20/20 / 误报 0 / 降级 0）、3 个生成需求（89 / 88 / 113 行，编译 0/0）、5 条指令 5/5、工具选择 5/5、费用单价（chat 2/8、reasoner 4/16）——逐项与 `docs/practice/` 和各周复盘一致。
- **脱敏**：README 与 `docs/images/README.md` 不含任何真实 Key；配置 JSON 示例 `apiKey` 为 `<你的 API Key>` 占位；4 张截图已逐张人工查看：无 API Key / 无 `%APPDATA%` 配置文件 / 无无关窗口（`03` 为 Unity 编辑器整屏，Hierarchy / Inspector 是演示所需内容）。
- **无代码改动**：测试仍为 556（W6-02 已由无头 Unity 556/556 与九思 Unity 验收通过），本次为纯文档提交，不需要重跑编译 / 测试。

## 六、设计取舍与边界

- **README 写给陌生人，不是写给自己的日志**：8 周学习过程压成一张 6 行表，过程细节留给 `docs/weekly/` 与 `docs/practice/`；首页只保留「定位 → 证据 → 能力 → 架构 → 怎么跑 → 怎么用 → 限制 → 路线」。
- **截图用实机，不用示意图**：验收要求「含截图」，界面示意（SVG）会让人误以为不是真实界面；实机截图 + `docs/images/README.md` 的统一脱敏 / 命名约定，换图即可更新。
- **架构图用 Mermaid 而不是图片**：GitHub 原生渲染、可 diff、改文字不用重画；缺点是不支持复杂样式，复杂细节看 `docs/ARCHITECTURE.md`。
- **安装写成三步**：把「拿工程（含拷 `Assets/Editor` 到已有工程）/ 配模型与 Key / 打开窗口」各压成一步，每步只留必须的信息；Cursor git 包解析失败的处理写在第 1 步的引用块里。
- **边界**：不承诺未验证的平台 / 模型 / 工具能力（见「已知限制」）；仓库公开与 Release、技术文章、demo 视频不在本任务内（W6-04 / W6-05 负责）；本版没有放设置页截图与动图（动图需要录制，demo 视频 12-31 决定暂时跳过）。

## 七、下一步

- **W6-04 发布一篇技术文章**（3h）：在掘金 / 知乎 / 公众号发 1500–2500 字文章（为什么做 → 架构 → 关键难点 SSE / Tool Calling / 评测数据 → 收获），至少完成 1 个平台并附 GitHub 链接；README 的「30 秒看懂」「四道闸门」「实测数字」可直接作为文章骨架。
