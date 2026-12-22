# 项目说明与架构（从建项到当前）

> 仓库：`unity-ai-editor-assistant`  
> 最后更新：2026-12-22 ｜ 对应代码状态：`bdb4f94` ｜ 阶段：第 2 周完成（W2-01 ~ W2-06）  
> 维护约定：本文档只写**已经发生的事实**；每次任务收尾按 [§9 维护清单](#9-如何扩展本文档维护约定) 补充。新增/修改脚本、调用链、配置项、错误类型后必须同步本文件。

## 目录

| 章节 | 内容 | 什么时候看 |
|---|---|---|
| [1. 文档说明](#1-文档说明) | 用途、读者、约定 | 第一次读 |
| [2. 项目概览](#2-项目概览) | 目标、边界、技术栈 | 了解背景 |
| [3. 目录结构](#3-目录结构) | 每个目录 / 文件的用途 | 找文件 |
| [4. 改动时间线](#4-改动时间线从建项开始) | 建项至今每次提交改了什么 | 回顾 / 交接 |
| [5. 架构与模块职责](#5-架构与模块职责) | 分层、依赖、模块关系 | 改代码前 |
| [6. 代码调用流程](#6-代码调用流程) | 发送、配置、重试、取消、设置页 | 调试 / 面试讲流程 |
| [7. 脚本说明](#7-脚本说明) | 每个脚本的职责、成员、调用关系 | 改某个脚本前 |
| [8. 配置、外部接口与日志](#8-配置外部接口与日志) | 配置文件、请求体、Console 日志 | 排查请求问题 |
| [9. 如何扩展本文档](#9-如何扩展本文档维护约定) | 补充模板与检查清单 | 每次任务收尾 |
| [10. 相关文档与术语](#10-相关文档与术语) | 链接、术语表 | 延伸阅读 |

---

## 1. 文档说明

- **目的**：把「项目怎么一步步长成现在这样」「代码之间怎么调用」「每个脚本负责什么」写清楚，作为开发、复盘、面试讲解和后续扩展的**单一事实文档**。
- **读者**：项目作者（九思）、协作 AI（Cursor / WorkBuddy 等）、以及后续查看作品集的面试官。
- **写法约定**：
  - 只写已提交、已验证的事实；计划中的内容写在周计划 / README，不写进本文档。
  - 不出现任何真实 API Key；配置示例统一写占位文字。
  - 章节编号保持稳定；新增内容优先**追加到对应表格末尾**，不要重排旧行。
- **怎么读**：
  - 第一次了解项目：§2 → §3 → §4 → §5。
  - 要改代码 / 改调用链：§5 → §6 → §7 对应脚本 → §9 清单。
  - 排查请求失败：§6.2 ~ §6.4 → §8。

---

## 2. 项目概览

**是什么**：在 Unity Editor 中接入大模型（LLM）的编辑器工具。当前已实现「在编辑器窗口里向 DeepSeek（OpenAI 兼容接口）提问并显示回复」的最小闭环；后续向代码审查、生成 Editor 脚本、Tool Calling 驱动编辑器操作扩展。

**当前能力（截至第 2 周）**：

- 菜单 `Window/AI 助手` 打开聊天窗口：输入问题 → 异步请求 → 显示回复与 token 用量。
- 失败可读：超时 / 网络 / 401 / 402 / 429 / 5xx / 解析失败 / 未配置 / 取消，分类给出中文提示。
- 自动重试：对临时性错误按 1s、2s 退避重试，最多重试 2 次（共 3 次尝试）。
- 请求可取消：请求中可点「取消」，关闭窗口自动取消；取消不影响编辑器的其他操作。
- API Key 安全存储：环境变量 / 设置页临时 Key（仅内存）/ 仓库外本地配置三级优先，另有旧位置回退；界面只显示掩码。
- 40 个 EditMode 测试全绿；不进入 Player 构建（仅 Editor 程序集）。

**边界与技术栈**：

| 项目 | 约定 |
|---|---|
| Unity | 2022.3.17f1c1（LTS），2D 模板，Built-in 渲染管线 |
| 语言 | C# 9 / .NET Standard 2.1，4 空格缩进，Allman 大括号 |
| 程序集 | 仅 Editor 侧：`Assets/Editor/`、`Assets/Tests/Editor/` 编入 `Assembly-CSharp-Editor`（无 asmdef） |
| 命名空间 | 根 `UnityAiAssistant`，当前使用 `UnityAiAssistant.Editor.Core`、`.UI`、`.Tests` |
| LLM 接口 | OpenAI 兼容 `/chat/completions`（默认 DeepSeek：`https://api.deepseek.com`、`deepseek-chat`） |
| 测试 | Unity Test Framework 1.1.33，EditMode 测试 |
| 依赖说明 | `com.boxqkrtm.ide.cursor`（Cursor 集成，生成 `.slnx` + SDK-style `.csproj`）；`.cursorignore` 排除 Unity 生成目录 |

**红线与规范**：见仓库根目录 [`AGENTS.md`](../AGENTS.md)（当前 v0.2）。本文档不重复红线全文，只在涉及脚本时提示注意点。

---

## 3. 目录结构

```
unity-ai-editor-assistant/
├─ Assets/
│  ├─ Editor/                       # 编辑器代码（不进入 Player 构建）
│  │  ├─ Core/                      # 纯逻辑与配置：不依赖 UI
│  │  │  ├─ LLMClient.cs            # 请求、超时、重试、取消、响应解析
│  │  │  ├─ LLMConfig.cs            # 配置读取/保存/校验/Key 安全/路径
│  │  │  └─ LLMResult.cs            # 请求结果与错误分类
│  │  └─ UI/                        # EditorWindow 面板
│  │     ├─ AIAssistantWindow.cs           # 聊天窗口 Window/AI 助手
│  │     └─ AIAssistantSettingsWindow.cs   # 设置窗口 Window/AI 助手设置
│  ├─ Tests/Editor/                 # EditMode 测试（40 个）
│  │  ├─ LLMClientTests.cs          # 7 个：请求体 / 响应解析 / 错误体提取
│  │  ├─ LLMConfigTests.cs          # 3 个：配置文件读取与校验
│  │  ├─ LLMErrorHandlingTests.cs   # 16 个：状态码 / 中文提示 / 网络错误 / 重试判定
│  │  └─ LLMConfigSecurityTests.cs  # 14 个：Key 优先级 / 保存删除 / 掩码 / 路径偏好
│  └─ Scenes/SampleScene.unity      # 默认场景（未使用）
├─ Packages/manifest.json           # 包依赖（含 cursor 集成、test-framework 1.1.33）
├─ ProjectSettings/                 # Unity 工程设置（按红线不随意修改）
├─ docs/
│  ├─ ARCHITECTURE.md               # 本文档：项目说明与架构
│  ├─ weekly/                       # 周复盘：_template.md、week1.md、week2.md
│  └─ practice/                     # 第 1~2 周练习与记录
│     ├─ W1-04-prompts.md           # W1-04 A/B 提示词
│     ├─ W1-04-compare.md           # W1-04 A/B 对比结论
│     ├─ W1-04-review-sample.cs     # W1-04 审查练习素材（不参与编译）
│     ├─ W1-05-api-test.md          # W1-05 接口验证记录
│     ├─ w1-05-ask.ps1 / .sh        # W1-05 手动测试脚本（读旧版本地配置）
│     └─ W2-05-review.md            # W2-05 代码审查记录（13 条 → 采纳 5 / 不采纳 8）
├─ AGENTS.md                        # 项目约定 v0.2（AI 协作前必读）
├─ README.md                        # 仓库说明与入口
├─ .gitignore                       # 忽略 Library/Temp/Logs/UserSettings 等
└─ .cursorignore                    # 让 Cursor 索引时跳过 Unity 生成目录与工程文件
```

> 说明：`Library/`、`Temp/`、`Obj/`、`Logs/`、`UserSettings/` 等由 Unity 生成或属本机数据，不提交。

---

## 4. 改动时间线（从建项开始）

> 日期均为**实际提交日期**（与八周计划表里的「计划周日期」不同：第 2 周提前在 12-21 ~ 12-22 完成）。  
> 统计：建项至今共 21 次提交（第 1 周 8 次 + 第 2 周前环境准备 3 次 + 第 2 周 10 次），另加本文档提交。

### 4.1 总览

| 阶段 | 实际日期 | 提交数 | 关键结果 |
|---|---|---|---|
| 建项与第 1 周 | 2026-12-17 ~ 12-19 | 8 | Unity 工程、`.gitignore`、`AGENTS.md` v0.1、W1-04/W1-05 练习、第 1 周复盘 |
| 第 2 周前环境准备 | 2026-12-19 | 3 | `com.boxqkrtm.ide.cursor`、场景同步、`.cursorignore` |
| 第 2 周（最小闭环） | 2026-12-21 ~ 12-22 | 10 | EditorWindow、LLMClient、超时/重试、Key 安全存储与设置页、Code Review 修复、周复盘（8 次任务提交 + 2 次口径修正提交） |
| 本文档 | 2026-12-22 | 1 | 新增 `docs/ARCHITECTURE.md`，并同步 README / AGENTS 入口 |

### 4.2 建项与第 1 周（2026-12-17 ~ 12-19）

| 提交 | 时间 | 任务 | 改动要点 | 影响文件 |
|---|---|---|---|---|
| `ea40627` | 12-17 20:13 | 建项 | 初始化 Unity 2022.3.17f1c1 2D 工程；加 `.gitignore`（Library/Temp/Logs/UserSettings 等）与 README | 工程骨架、`.gitignore`、`README.md` |
| `f4d43a2` | 12-17 20:38 | W1-03 | 定稿 `AGENTS.md` v0.1：环境、命名、目录边界、红线与验收标准 | `AGENTS.md` |
| `d1bf5b8` | 12-17 20:46 | W1-04 | 添加代码审查练习素材、A/B 提示词与对比模板 | `docs/practice/W1-04-*` |
| `2495882` | 12-17 21:22 | W1-04 | 填写 A/B 对比笔记（A 版 9 条散文 vs B 版 10 条 JSON，B 版行号整体 -5 偏移等差异） | `docs/practice/W1-04-compare.md` |
| `27a8a3d` | 12-19 20:40 | W1-05 | 添加 API Key 说明与 curl 测试脚本（从 `UserSettings/ai-assistant.local.json` 读 Key） | `docs/practice/W1-05-api-test.md`、`w1-05-ask.sh` |
| `e8c296b` | 12-19 21:03 | W1-05 | 脚本去掉 Python 依赖，新增 PowerShell 版（TLS 1.2、绕过系统代理、BOM 处理） | `docs/practice/w1-05-ask.ps1`、`.sh` |
| `d738d6f` | 12-19 21:21 | W1-06 | 新增周复盘模板与第 1 周复盘初稿 | `docs/weekly/_template.md`、`week1.md` |
| `17f86a6` | 12-19 21:30 | W1-06 | 补全第 1 周复盘（任务 / 工时 / 收获 / 卡点 / 调整） | `docs/weekly/week1.md` |

**这一阶段做成了什么**：工程与仓库就位、协作规范写成 `AGENTS.md`、用「同一段坏代码 A/B 提示词」验证了「输出格式决定可检查性」、用 curl 验证 DeepSeek 接口与 Key 读取方式、沉淀了第 1 周复盘。此时**还没有任何 C# 业务代码**。

### 4.3 第 2 周前环境准备（2026-12-19 晚）

| 提交 | 时间 | 改动要点 | 影响文件 |
|---|---|---|---|
| `c66e522` | 12-19 22:49 | 接入 Cursor 编辑器集成包 `com.boxqkrtm.ide.cursor`：自动生成 `.slnx` 与 SDK-style `.csproj`，解决 Cursor 中 C# 语言服务与「无 .sln/.csproj」问题（需 .NET SDK ≥ 9，本机已装 10.0.405） | `Packages/manifest.json`、`Packages/packages-lock.json` |
| `eecd929` | 12-19 23:36 | 同步 Unity 2022.3 重存的 `SampleScene` 与 `SceneTemplateSettings` | `Assets/Scenes/*`、`ProjectSettings/SceneTemplateSettings.json` |
| `4b090b9` | 12-19 23:41 | 添加 `.cursorignore`：排除 `Library/Temp/Obj/Logs/UserSettings/Build` 与 `*.csproj`、`*.slnx` | `.cursorignore` |

### 4.4 第 2 周：最小闭环（2026-12-21 ~ 12-22）

| 提交 | 时间 | 任务 | 改动要点 | 影响脚本 / 文件 |
|---|---|---|---|---|
| `9cef567` | 12-21 15:13 | W2-01 | 创建聊天窗口骨架：菜单 `Window/AI 助手`，输入框 + 字数、发送 / 清空（空输入禁用）、可滚动输出区；发送先 `Debug.Log` 占位 | `Assets/Editor/UI/AIAssistantWindow.cs` |
| `56f2817` | 12-21 15:31 | W2-02 | 新增 `LLMClient`（`UnityWebRequest` 异步 POST + `JsonUtility` 解析）与 `LLMConfig`、`LLMResult`；窗口接入真实请求（请求中禁用发送、取消按钮、tokens 用量）；10 个测试 | `LLMClient.cs`、`LLMConfig.cs`、`LLMResult.cs`、`AIAssistantWindow.cs`、`LLMClientTests.cs`、`LLMConfigTests.cs` |
| `372af5a` | 12-21 15:31 | W2-02 收尾 | 配置示例改用占位文字，避免密钥扫描误报 | `docs/practice/W1-04-review-sample.cs` |
| `4ba1db3` | 12-21 15:48 | W2-03 | 30s 超时（`timeout` + 逐帧 Stopwatch 兜底）；临时错误 1s/2s 退避重试 2 次；错误分类与中文提示；`Attempts` / `IsRetryable()`；新增 14 个测试（累计 24） | `LLMClient.cs`、`LLMResult.cs`、`AIAssistantWindow.cs`、`LLMErrorHandlingTests.cs` |
| `1cb7a00` | 12-21 16:33 | W2-04 | `LLMConfig` 重写：Key 三级优先 + 旧位置回退 + 路径存 EditorPrefs + 保存/删除/掩码；新增设置页（临时 Key、保存、删除、改路径、迁移旧配置）；窗口加「设置…」；新增 12 个测试（累计 36） | `LLMConfig.cs`、`AIAssistantSettingsWindow.cs`、`LLMConfigSecurityTests.cs`、`AIAssistantWindow.cs`、`LLMClient.cs` |
| `49c7825` | 12-22 16:11 | W2-05 | 按 Code Review 修 5 处：取消改为逐帧主线程检查并 Abort（删除 `SynchronizationContext` / `AbortRequest`）；发送异常兜底转 `LLMResult`；`baseUrl` 仅 http/https；`redirectLimit = 0` + 3xx 提示；超时判断抽 `ContainsTimeoutKeyword`；修 W2-04 遗留的 401 测试断言；新增 4 个测试（累计 40） | `LLMClient.cs`、`LLMConfig.cs`、`LLMErrorHandlingTests.cs`、`LLMConfigSecurityTests.cs`、`docs/practice/W2-05-review.md` |
| `a27cf62` | 12-22 16:43 | W2-06 | 第 2 周复盘 `week2.md`；`AGENTS.md` 升 v0.2（Key 存储、网络红线、测试全量 Run All、已知坑 5 条） | `docs/weekly/week2.md`、`AGENTS.md` |
| `ec6a9c3` | 12-22 16:44 | W2-06 收尾 | 补 `week2.md` 的 W2-06 提交号 | `docs/weekly/week2.md` |
| `21cfcab` | 12-22 16:51 | 文档 | 第 2 周工作总结改为 Markdown 并更新交付物引用 | `docs/weekly/week2.md` |
| `bdb4f94` | 12-22 16:56 | 文档 | 统一第 2 周提交次数口径为 8 次（`9cef567` → `ec6a9c3`） | `docs/weekly/week2.md` |

**这一阶段的关键演进**：

1. **10 → 24 → 36 → 40 个测试**：W2-02 先建立最小单测（请求体/解析/配置），W2-03 补齐错误与重试，W2-04 补齐 Key 安全，W2-05 补齐重定向与 `baseUrl` 协议校验。
2. **一次真实隐患的暴露与修复**：W2-04 改了 401 提示文案，却漏改断言旧路径的测试；W2-05 全量 Run All 时暴露，随后修复并写进 `AGENTS.md`。
3. **W2-05 审查采纳项的价值**：取消回调线程安全问题靠手工点「取消」测不出来（点取消时表现正常），只能靠读代码发现；这促成了「AI 审查 + 自己核对行号 + 全量回归」的流程。

### 4.5 提交前自查（历史规律）

- 敏感信息扫描：`git grep -nE "sk-[A-Za-z0-9]{10,}" -- . ':!*.meta'` 应无结果。
- 新文件带 `.meta` 一起提交；根目录 `.csproj` 由 Unity 的 Cursor 包自动重建，不入库。
- 推送：先试 7897 代理，失败再清掉代理环境变量直连（详见 `AGENTS.md` 已知坑）。

---

## 5. 架构与模块职责

### 5.1 分层

```
┌───────────────────────────── UI 层（UnityAiAssistant.Editor.UI）──────────────────────────────┐
│  AIAssistantWindow.cs                      AIAssistantSettingsWindow.cs                       │
│  菜单 Window/AI 助手                        菜单 Window/AI 助手设置                              │
│  输入 / 发送 / 取消 / 清空 / 输出区            当前状态 / 临时 Key / 保存 / 删除 / 路径 / 迁移    │
└───────────────┬────────────────────────────────────────────────┬──────────────────────────────┘
                │ 调用（读取配置、发请求、展示结果）                │ 调用（读取/修改配置）
                ▼                                                ▼
┌──────────────────────────── Core 层（UnityAiAssistant.Editor.Core）───────────────────────────┐
│  LLMConfig.cs                    LLMClient.cs                          LLMResult.cs           │
│  配置读取 / Key 优先级 / 校验      POST 请求 / 超时 / 重试 / 取消 / 解析    结果对象 / 错误分类   │
│  保存 / 删除 / 掩码 / 路径偏好     错误翻译为中文提示                                                 │
└───────────────┬───────────────────────────────────────────────────────────────────────────────┘
                │ HTTPS POST {baseUrl}/chat/completions（Bearer 放请求头，不写日志）
                ▼
┌──────────────────────────── 外部依赖 ─────────────────────────────┐
│  DeepSeek 或任意 OpenAI 兼容接口    ｜    Unity 本地配置 / 环境变量   │
└───────────────────────────────────────────────────────────────────┘

测试层（UnityAiAssistant.Editor.Tests）：只引用 Core，纯逻辑不联网，用临时文件与静态方法验证。
```

**依赖规则**：

| 方向 | 允许 | 说明 |
|---|---|---|
| UI → Core | ✅ | 窗口只调用 Core 的公开 API；不直接拼 JSON 或发请求 |
| Core → UI | ❌ | Core 不引用任何 EditorWindow，便于单测 |
| Tests → Core | ✅ | 测试可访问 `internal` 静态方法（同程序集） |
| Core → UnityEditor | 仅 `LLMConfig` 用 `EditorPrefs` | 整个程序集本就是 Editor-only，无需再拆 |

### 5.2 模块职责速查

| 模块 | 对外职责 | 不负责 |
|---|---|---|
| `LLMConfig` | 决定「用哪个 Key、哪个地址、哪个模型」；读写本地配置；校验 `baseUrl`；掩码 | 不发请求、不管重试、不碰 UI |
| `LLMClient` | 发请求、超时、重试、取消、解析成功/失败响应、生成中文提示、打日志 | 不读写配置文件、不碰 EditorWindow、不保存历史 |
| `LLMResult` | 承载一次调用的结果（成功内容 / token / 错误类别 / 尝试次数） | 不做 I/O、不管状态机 |
| `AIAssistantWindow` | 交互：输入、按钮状态、取消、输出区、生命周期（关窗取消） | 不解析 JSON、不拼请求体 |
| `AIAssistantSettingsWindow` | 交互：展示配置状态与来源、输入 Key、保存/删除/迁移/改路径 | 不直接读写文件（全部委托 `LLMConfig`） |
| 测试 | 锁定请求体格式、解析、错误分类、提示文案、Key 优先级与磁盘行为 | 不发真实网络请求 |

---

## 6. 代码调用流程

### 6.1 发送一条消息：主链路

```
[菜单 Window/AI 助手] → AIAssistantWindow.Open() → GetWindow<AIAssistantWindow>("AI 助手")
        │
        ▼
[OnGUI] 每帧重绘：DrawHeader → DrawInputArea → DrawActionBar → DrawOutputArea
        │  点击「发送」（输入非空且未在请求中才可点）
        ▼
Send() → 取 _inputText.Trim() → _ = SendAsync(question)        // 不等待，立即返回 OnGUI
        │
        ▼
SendAsync(question)
  1. LLMConfig config = LLMConfig.Load()
        ├─ !config.IsValid → AppendOutput("> 问题\n[配置错误] ...") 并 return（不置 _isSending）
        └─ 有效 → 继续
  2. _isSending = true；_requestCts = new CancellationTokenSource()；Repaint()
  3. new LLMClient(config).SendChatAsync(question, _requestCts.Token)
        ├─ prompt 为空 → 抛 ArgumentException（仅参数校验；窗口已保证非空）
        ├─ !config.IsValid → ConfigError（窗口入口已提前拦截）
        ├─ token 已取消 → Cancelled
        ├─ BuildRequestBody(model, prompt, 1024) → JSON 字符串
        ├─ Debug.Log 打印 POST 地址与请求体（不含 Key）
        └─ 重试循环 for attempt = 1 .. _maxRetries + 1（默认 1..3）
              │
              ├─ 每次先检查 token → 已取消直接返回 Cancelled
              ├─ try await SendOnceAsync(url, json, token)
              │     ├─ BuildRequest：POST + UploadHandlerRaw(UTF-8) + DownloadHandlerBuffer
              │     │                 + Content-Type + Authorization: Bearer <Key>
              │     │                 + redirectLimit = 0（禁止自动重定向）
              │     ├─ request.timeout = 30；request.SendWebRequest()
              │     ├─ while (!operation.isDone)          // 每帧让出主线程，不卡编辑器
              │     │     ├─ token 已取消 → request.Abort() → 返回 Cancelled
              │     │     ├─ Stopwatch 超过 30s → timedOut = true；Abort()；break
              │     │     └─ await Task.Yield()           // 续体回到 Unity 主线程
              │     ├─ 循环后再查取消 / timedOut
              │     └─ HandleResponse(request)
              │           ├─ Result.Success → ParseResponse(body)
              │           │     ├─ 解析 choices[0].message.content 与 usage → Success
              │           │     └─ 空 / 非法 JSON / 缺字段 → ParseError
              │           ├─ Result.ProtocolError → ClassifyHttpStatus + TryExtractErrorMessage
              │           │     → BuildHttpErrorMessage → Failure(kind, ...)
              │           └─ 其他（连接错误等）→ ClassifyNetworkError + BuildNetworkErrorMessage
              │                 → Failure(kind, ...)
              ├─ catch OperationCanceledException → Cancelled
              ├─ catch Exception → 记警告 → Failure(NetworkError, "请求发送失败（未预期异常）...")
              └─ 结束判定：
                    成功 / !IsRetryable(kind) / 已是最后一次 → return WithAttempts(attempt)
                    否则：打印「第 n/3 次请求失败…x 秒后重试」→ Task.Delay(1s, 2s，可被取消)
  4. 回到 UI（await 续体在主线程）：
        ├─ this == null → 窗口已关闭，直接 return
        ├─ 成功 → AppendOutput("> 问题\n回复\n（tokens: ...）")
        ├─ Cancelled → AppendOutput("> 问题\n[已取消] 请求已取消。")
        └─ 其他失败 → AppendOutput("> 问题\n[请求失败] 原因（共尝试 N 次，仅 N>1 时显示）")
  5. finally：销毁并置空 CTS；_isSending = false；Repaint()
```

**主链路涉及的方法一览**：

| 顺序 | 方法 | 所在脚本 | 作用 |
|---|---|---|---|
| 1 | `Open()` | `AIAssistantWindow` | 菜单入口，打开/聚焦窗口 |
| 2 | `Send()` | `AIAssistantWindow` | 校验未在发送且输入非空，启动异步发送 |
| 3 | `SendAsync()` | `AIAssistantWindow` | 读取配置、管理 `_isSending` 与 CTS、调用客户端、回写输出 |
| 4 | `LLMConfig.Load()` | `LLMConfig` | 选文件、选 Key、校验并返回配置 |
| 5 | `SendChatAsync()` | `LLMClient` | 校验、拼请求体、重试循环、返回 `LLMResult` |
| 6 | `SendOnceAsync()` | `LLMClient` | 单次请求：超时、逐帧等待、取消、超时中止、交给 `HandleResponse` |
| 7 | `BuildRequest()` | `LLMClient` | 构造 `UnityWebRequest`（请求头 / 禁止重定向） |
| 8 | `HandleResponse()` | `LLMClient` | 按 `UnityWebRequest.Result` 分流 |
| 9 | `ParseResponse()` | `LLMClient` | 成功响应 → 内容与 token |
| 10 | `AppendOutput()` | `AIAssistantWindow` | 追加输出并滚到底部、重绘 |

### 6.2 配置加载与 Key 优先级

```
LLMConfig.Load()
  │
  ├─ primaryPath = GetConfiguredConfigPath()
  │      = EditorPrefs["UnityAiAssistant.ConfigPath"]（非空）  或  %APPDATA%\UnityAiAssistant\ai-assistant.json
  ├─ legacyPath  = <项目根>/UserSettings/ai-assistant.local.json
  ├─ pathToRead  = primary 存在 ? primary : (legacy 存在 ? legacy : primary)
  │
  └─ LoadFrom(pathToRead, env = DEEPSEEK_API_KEY, session = SessionApiKey, sourcePath = pathToRead)
        1) 初始值 provider=deepseek、baseUrl=https://api.deepseek.com、model=deepseek-chat
        2) 文件不存在：
             没有 env 且没有 session → 直接报「未配置 API Key：缺少本地配置文件 ...」
             有 env 或 session → 用默认 baseUrl/model，继续
           文件存在：
             读 UTF-8 → JsonUtility.FromJson<LocalConfig>
             失败（IO/非 JSON/空内容）→ 写入对应 ValidationError 并返回
             成功 → 用文件里的 provider/baseUrl/model 覆盖默认值（有值才覆盖）
        3) Key 取值优先级（高 → 低）：
             DEEPSEEK_API_KEY（环境变量）
             → 设置页「临时使用」的 SessionApiKey（仅内存）
             → 文件中的 apiKey
             → 都没有：Key 为空，报「未配置 API Key（...）」
        4) ApiKey 非空 → ValidateBaseUrl(baseUrl)
             Uri 能构造（baseUrl 去尾斜杠 + /chat/completions）且 scheme ∈ {http, https}
             否则写入中文 ValidationError；通过则 ValidationError = null（IsValid = true）
        5) 返回 LLMConfig（不可变，仅 private set）
```

**Key 来源对照**：

| 优先级 | 来源 | 存放位置 | 何时失效 | 适合场景 |
|---|---|---|---|---|
| 1 | 环境变量 `DEEPSEEK_API_KEY` | 系统环境变量 | 取消变量后 | CI / 本机临时切换 |
| 2 | 设置页临时 Key | 进程内存（`static _sessionApiKey`） | 脚本重编译 / 关 Unity | 不想落盘的临时验证 |
| 3 | 本地配置文件 | 默认 `%APPDATA%\UnityAiAssistant\ai-assistant.json`（仓库外） | 删除文件 | 日常使用 |
| 回退 | 旧版 `UserSettings/ai-assistant.local.json` | 项目内，但被 `.gitignore` 忽略 | 迁移/删除 | 兼容 W1-05 旧配置 |

**注意**：`LLMConfig.LoadFromFile(path)` 是纯文件读取，**不叠加**环境变量与会话 Key，供测试与「迁移旧版配置」使用；环境/临时 Key 只在 `Load()` 与 `LoadFrom(...)` 中生效。

### 6.3 错误分类与重试决策

| 触发情形 | `ErrorKind` | 可重试？ | 最终展示（摘要） |
|---|---|---|---|
| 未配置 Key / 配置非法 / 读取失败 | `ConfigError` | ❌ | 含「未配置 API Key」或具体校验原因，指引设置页 |
| JSON 解析失败 / 响应为空 / 缺 `choices[0].message` | `ParseError` | ❌ | 解析失败原因 |
| HTTP 401 | `AuthError` | ❌ | 认证失败，去 `Window/AI 助手设置` 检查 Key 来源 |
| HTTP 402 | `InsufficientBalance` | ❌ | 余额不足，去开放平台充值 |
| HTTP 429 | `RateLimited` | ✅ | 被限流，稍后自动重试 |
| HTTP 5xx | `ServerError` | ✅ | 服务端错误，自动重试 |
| 其他 HTTP（400 / 404 / 422 / 3xx 等） | `HttpError` | ❌ | 参数有误 / 重定向提示 / 通用失败；附接口 `error.message` |
| 底层文本含 timeout / timed out / time out | `Timeout` | ✅ | 请求超时（超过 30 秒） |
| 其他网络层错误（DNS / TLS / 连接失败 / 重置等） | `NetworkError` | ✅ | 按关键字翻译成中文并保留原始错误 |
| 用户取消 / 关窗 | `Cancelled` | ❌ | 请求已取消 |
| 发送阶段未预期异常（W2-05 兜底） | `NetworkError` | ✅（按网络错误进入重试） | 请求发送失败（未预期异常）：异常消息 |

**重试节奏**：总尝试次数 = `MaxRetries + 1` = 3。第 1 次失败后延迟 `1000ms × 2^0 = 1s`，第 2 次失败后延迟 `1000ms × 2^1 = 2s`；等待过程可被 `CancellationToken` 取消。`LLMResult.Attempts` 记录实际尝试次数（首次成功 = 1）。

**网络错误文案分支**（`BuildNetworkErrorMessage`，保留 `（原始错误：...）`）：

| 关键字（小写匹配） | 中文提示 |
|---|---|
| 空字符串 | 未返回具体原因，请检查网络连接 |
| timeout / timed out / time out | 请求超时（超过 N 秒） |
| redirect | 接口返回重定向，改 `baseUrl` 为最终地址 |
| cannot resolve host / could not resolve / name or service not known / no such host | 无法解析域名 |
| ssl / certificate / tls | HTTPS 证书校验失败（代理/防火墙） |
| failed to connect / could not connect / cannot connect / connection refused | 无法连接到服务器 |
| reset / closed / broken pipe / aborted | 连接被中断 |
| 其他 | 网络请求失败，请检查网络连接 |

### 6.4 取消流程

```
请求进行中：
  用户点「取消」→ _requestCts.Cancel()
  （或关闭窗口 → OnDisable() → _requestCts?.Cancel()）
        │
        ▼
  LLMClient 主线程逐帧循环检测 cancellationToken.IsCancellationRequested
        ├─ 请求等待阶段：Debug.Log "请求已取消。" → request.Abort()（主线程）→ Cancelled
        ├─ 重试等待 Task.Delay 阶段：抛 OperationCanceledException → Catch → Cancelled
        └─ 循环结束后 / 每次重试开始前的预检查：直接 Cancelled
        │
        ▼
  窗口 SendAsync 收到 Cancelled → AppendOutput("> 问题\n[已取消] 请求已取消。")
  finally 还原按钮状态；若窗口已销毁（this == null）则不写 UI
```

**设计要点**：

- 取消动作**不在回调线程里执行**；`CancellationToken` 只被读取，`Abort()` 与 UI 更新都在 Unity 主线程（`await Task.Yield()` 之后）。
- 等待最多延迟 1 帧（编辑器下一帧），即可感知取消。
- 取消后保留已输入的问题与已有输出，按钮恢复可发送。

### 6.5 设置页操作流程（`Window/AI 助手设置`）

```
Open() → GetWindow → ReloadFields()  // 读 LLMConfig.Load() 回填 baseUrl/model，清空 Key 输入框，回填当前路径
OnEnable() → ReloadFields()
OnGUI() → DrawCurrentState → DrawEditorFields → DrawKeyActions → DrawPathSettings → 可选状态提示
```

| 操作 | 窗口方法 | 调用的 Core API | 效果 |
|---|---|---|---|
| 临时使用（仅本次会话） | `UseTemporarily()` | `SetSessionApiKey(input)` | 写入静态内存；清空输入框；不写磁盘 |
| 清除临时 Key | 按钮内联 | `ClearSessionApiKey()` | 清内存中的会话 Key |
| 保存到本地配置（仓库外） | `SaveToLocalConfig()` | `SaveToLocalConfig(baseUrl, model, key)` → `SaveToFile` | 写 UTF-8 无 BOM JSON 到当前生效路径（自动建目录）；清空临时 Key；环境变量来源且输入为空时提示需重新粘贴 |
| 删除本地配置… | `DeleteLocalConfigs()` | `DeleteLocalConfig(primary)`、`DeleteLocalConfig(legacy)`、`ClearSessionApiKey()` | 先弹确认框列出要删路径；删除生效路径与旧版路径；清临时 Key；环境变量不受影响 |
| 应用路径 | `ApplyConfigPath()` | `SetConfiguredConfigPath(path)` | 绝对路径写入 EditorPrefs；拒绝相对路径；留空等价恢复默认 |
| 恢复默认路径 | 按钮内联 | `SetConfiguredConfigPath("")` | 删除 EditorPrefs 覆盖项 |
| 迁移旧版配置 | `MigrateLegacyConfig()` | `LoadFromFile(legacy)` → `SaveToFile(target)` → `DeleteLocalConfig(legacy)` → `ClearSessionApiKey()` | 校验旧文件合法、目标路径不同 → 确认框 → 写新文件并删旧文件 |

---

## 7. 脚本说明

### 7.1 索引

| 脚本 | 层 | 命名空间 | 行数 | 职责 | 测试数 |
|---|---|---|---|---|---|
| `Assets/Editor/Core/LLMClient.cs` | Core | `UnityAiAssistant.Editor.Core` | 507 | LLM 请求、超时、重试、取消、响应解析与错误文案 | 7 + 16（间接） |
| `Assets/Editor/Core/LLMConfig.cs` | Core | `UnityAiAssistant.Editor.Core` | 369 | 配置读取/保存/校验、Key 优先级、掩码、路径 | 3 + 14 |
| `Assets/Editor/Core/LLMResult.cs` | Core | `UnityAiAssistant.Editor.Core` | 111 | 调用结果不可变对象、错误枚举、重试判定 | 覆盖于上述测试 |
| `Assets/Editor/UI/AIAssistantWindow.cs` | UI | `UnityAiAssistant.Editor.UI` | 222 | 聊天窗口：输入、发送/取消/清空、输出区 | — |
| `Assets/Editor/UI/AIAssistantSettingsWindow.cs` | UI | `UnityAiAssistant.Editor.UI` | 368 | 设置窗口：Key 状态与来源、临时 Key、保存/删除/迁移/路径 | — |
| `Assets/Tests/Editor/LLMClientTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 76 | 请求体拼装、响应解析、错误体提取 | 7 |
| `Assets/Tests/Editor/LLMConfigTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 73 | 本地配置文件读取与校验 | 3 |
| `Assets/Tests/Editor/LLMErrorHandlingTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 181 | 状态码映射、中文提示、网络错误翻译、重试判定、构造参数 | 16 |
| `Assets/Tests/Editor/LLMConfigSecurityTests.cs` | Tests | `UnityAiAssistant.Editor.Tests` | 266 | Key 优先级、保存/删除、掩码、`baseUrl` 协议、路径偏好 | 14 |
| `docs/practice/w1-05-ask.ps1` / `.sh` | 练习脚本 | — | — | W1-05 手动 curl 测试（不参与 Unity 编译） | — |
| `docs/practice/W1-04-review-sample.cs` | 练习素材 | — | — | W1-04 审查练习用坏代码（不参与编译） | — |

> 行数为 2026-12-22 统计；脚本改动后可在更新本文档时顺手更新数字（或删掉行数列，避免过期）。

### 7.2 `LLMClient.cs`（核心请求客户端）

- **位置 / 命名空间**：`Assets/Editor/Core/LLMClient.cs`，`UnityAiAssistant.Editor.Core`
- **类**：`public sealed class LLMClient`
- **职责**：一条用户消息 → 一次或多次 HTTP 尝试 → 统一的 `LLMResult`。对外承诺：除 `prompt` 为空抛 `ArgumentException` 外，网络/HTTP/解析/发送异常**不向外抛**，都转为 `LLMResult`。
- **依赖**：`UnityEngine`、`UnityEngine.Networking`、`System.Threading`、`System.Threading.Tasks`；不依赖 UI 与配置文件读写（构造时接收 `LLMConfig`）。

**常量与构造**：

| 成员 | 值 / 说明 |
|---|---|
| `DefaultMaxTokens` | `1024` |
| `DefaultTimeoutSeconds` | `30` |
| `DefaultMaxRetries` | `2`（总尝试 3 次） |
| `DefaultRetryBaseDelayMilliseconds` | `1000`（退避基数） |
| `TimeoutSeconds` / `MaxRetries` | 只读属性，便于窗口与测试读取 |
| 构造函数 | `LLMClient(LLMConfig config, int timeoutSeconds = 30, int maxRetries = 2, int retryBaseDelayMilliseconds = 1000)`；`config` 为 null、超时 ≤ 0、重试 < 0、间隔 < 0 抛参数异常 |

**方法**：

| 方法 | 可见性 | 说明 |
|---|---|---|
| `SendChatAsync(string prompt, CancellationToken)` | public async | 主入口：参数/配置/预取消检查 → 拼请求体 → 打日志 → 重试循环 → 返回带 `Attempts` 的 `LLMResult` |
| `SendOnceAsync(url, json, token)` | private async | 单次请求：`redirectLimit = 0`；`timeout = _timeoutSeconds`；逐帧 `while (!operation.isDone)` 检查取消与 Stopwatch 超时；超时/取消时在主线程 `Abort()`；否则 `HandleResponse` |
| `HandleResponse(UnityWebRequest)` | private | `Success` → `ParseResponse`；`ProtocolError` → 状态码分类 + 错误体提取 + 中文提示；其余 → 网络错误分类与翻译 |
| `ClassifyHttpStatus(long)` | internal static | 401→`AuthError`、402→`InsufficientBalance`、429→`RateLimited`、5xx→`ServerError`、其余→`HttpError` |
| `BuildHttpErrorMessage(long, string)` | internal static | 生成中文提示并追加 `接口返回：{error.message}`；3xx 提示不要自动跟随重定向 |
| `ContainsTimeoutKeyword(string)` | private static | 判断小写文本是否含 `timeout` / `timed out` / `time out`（分类与文案共用） |
| `ClassifyNetworkError(string)` | internal static | 含超时关键字 → `Timeout`，否则 `NetworkError` |
| `BuildNetworkErrorMessage(string, int)` | internal static | 按关键字翻译中文提示，末尾保留 `（原始错误：...）` |
| `BuildRequestBody(model, prompt, maxTokens)` | internal static | `JsonUtility.ToJson` 生成 `model` / `messages` / `stream:false` / `max_tokens` |
| `BuildRequest(url, apiKey, requestJson)` | private static | POST + 原始字节上传 + 缓冲下载 + `Content-Type` + `Authorization: Bearer` + `redirectLimit = 0` |
| `ParseResponse(string)` | internal static | 空体/非法 JSON/缺 `choices[0].message` → `ParseError`；否则取 content 与 usage |
| `TryExtractErrorMessage(string)` | internal static | 解析 `{"error":{"message":"..."}}`；非 JSON 返回 null |

**内部 DTO**（`[Serializable] private sealed class`，字段名必须与接口 JSON 一致，故不用 `_camelCase`）：

- `ChatMessage { role, content }`
- `ChatRequestBody { model, messages[], stream, max_tokens }`
- `ChatResponse { choices[], usage }` → `Choice { message }`
- `Usage { prompt_tokens, completion_tokens, total_tokens }`
- `ErrorResponse { error }` → `ErrorDetail { message, type, code }`

**维护注意**：

- 日志前缀 `[LLMClient]`；会打印请求体（不含 Key）与结果；**永远不要打印 `Authorization` 头**。
- 新增错误类型时同步：`LLMResult.ErrorKind`、`LLMResult.IsRetryable`、`ClassifyHttpStatus` / `BuildHttpErrorMessage` 或网络分支、测试、本表格。
- 若改为流式（第 3 周）：新的 SSE 接收/解析应保持 `LLMResult` 对外契约或明确扩展字段，取消与超时机制复用「主线程逐帧检查」。
- `SendWebRequest()` 后不要用阻塞式 `while (!isDone)`，必须 `await Task.Yield()` 让出主线程。

### 7.3 `LLMConfig.cs`（配置与 Key 安全）

- **位置 / 命名空间**：`Assets/Editor/Core/LLMConfig.cs`，`UnityAiAssistant.Editor.Core`
- **类**：`public sealed class LLMConfig`（私有构造函数，只通过静态工厂创建）
- **职责**：选配置文件、按优先级取 Key、校验地址、读写 JSON 配置、掩码展示、管理 EditorPrefs 路径偏好。
- **依赖**：`UnityEngine`（`Application`、`JsonUtility`）、`UnityEditor`（`EditorPrefs`）、`System.IO`。

**常量**：

| 常量 | 值 |
|---|---|
| `DefaultProvider` | `deepseek` |
| `DefaultBaseUrl` | `https://api.deepseek.com` |
| `DefaultModel` | `deepseek-chat` |
| `EnvVarName` | `DEEPSEEK_API_KEY` |
| `ConfigPathPrefKey` | `UnityAiAssistant.ConfigPath` |
| `DefaultConfigFolderName` / `DefaultConfigFileName` | `UnityAiAssistant` / `ai-assistant.json` |
| 旧版相对路径（私有） | `UserSettings/ai-assistant.local.json` |

**枚举 `KeySource`**：`None`、`EnvironmentVariable`、`SessionOverride`、`LocalFile`。

**实例属性**：`Provider`、`BaseUrl`、`Model`、`ApiKey`、`ApiKeySource`、`SourcePath`、`ValidationError`（无效原因，有效时为 null）、`IsValid`、`ChatCompletionsUrl`（`{BaseUrl.TrimEnd('/')}/chat/completions`）。

**静态 API**：

| 分组 | 方法 / 属性 | 说明 |
|---|---|---|
| 会话 Key | `SessionApiKey`、`SetSessionApiKey`、`ClearSessionApiKey` | 仅内存；空或空白等价清除/空串 |
| 路径 | `GetProjectRoot` | `Application.dataPath` 的上一级 |
| 路径 | `GetDefaultConfigPath` | `%APPDATA%\UnityAiAssistant\ai-assistant.json`；无 APPDATA 时回退 `<项目根>/UserSettings/ai-assistant.json` |
| 路径 | `GetLegacyConfigPath` | `<项目根>/UserSettings/ai-assistant.local.json` |
| 路径 | `GetConfiguredConfigPath` | EditorPrefs 有覆盖用覆盖，否则默认路径 |
| 路径 | `SetConfiguredConfigPath` | 非空写 EditorPrefs，空白删除键（恢复默认） |
| 读取 | `Load` | 主路径存在则读主路径，否则旧路径存在读旧路径，否则按主路径走「缺文件」分支；叠加环境变量与会话 Key |
| 读取 | `LoadFromFile(path)` | 纯文件读取（不叠加 env / session），供迁移与测试 |
| 读取 | `LoadFrom(path, envKey, sessionKey, sourcePath)`（internal） | 核心解析；便于测试注入来源 |
| 校验 | `ValidateBaseUrl(baseUrl)`（internal） | 必须能构造绝对 Uri 且 scheme 为 http/https；否则返回中文原因，通过返回 null |
| 写入 | `SaveToLocalConfig(baseUrl, model, apiKey)` | 写到当前生效路径（`GetConfiguredConfigPath`） |
| 写入 | `SaveToFile(path, baseUrl, model, apiKey)` | 参数/地址校验 → 建目录 → 写 UTF-8 无 BOM JSON（`provider=deepseek`）→ 返回路径 |
| 删除 | `DeleteLocalConfig(path)` | 存在则删并返回 true，否则 false |
| 展示 | `MaskApiKey(apiKey)` | 空 →「未配置」；长度 ≤ 4 →「****」；否则「**** + 后 4 位」 |

**配置文件格式**（示例中 Key 为占位）：

```json
{
    "provider": "deepseek",
    "baseUrl": "https://api.deepseek.com",
    "model": "deepseek-chat",
    "apiKey": "<你的 API Key>"
}
```

**维护注意**：

- `LocalConfig` 字段名必须与文件键名一致（`JsonUtility` 按字段名序列化）。
- 新增配置字段时同步：`LocalConfig`、`SaveToFile`、页面输入框、测试、§8.1 字段表。
- 改错误文案（尤其 401、域名、未配置提示）后必须全量跑测试（已有测试断言文案）。

### 7.4 `LLMResult.cs`（结果模型）

- **位置 / 命名空间**：`Assets/Editor/Core/LLMResult.cs`，`UnityAiAssistant.Editor.Core`
- **类**：`public sealed class LLMResult`（私有构造，只读属性）
- **职责**：一次聊天调用的不可变结果对象；不进行任何 I/O。

**`ErrorKind` 枚举**：`None`、`ConfigError`、`NetworkError`、`Timeout`、`HttpError`、`AuthError`、`InsufficientBalance`、`RateLimited`、`ServerError`、`ParseError`、`Cancelled`。

**属性**：`IsSuccess`、`Kind`、`Content`、`ErrorMessage`、`StatusCode`、`RawBody`、`PromptTokens`、`CompletionTokens`、`TotalTokens`、`Attempts`。

**方法**：

| 方法 | 说明 |
|---|---|
| `Success(content, promptTokens, completionTokens, totalTokens, rawBody, attempts = 1)` | 工厂：成功结果 |
| `Failure(kind, errorMessage, statusCode = 0, rawBody = null, attempts = 1)` | 工厂：失败结果（`ErrorMessage` 空则填「未知错误」） |
| `IsRetryable(ErrorKind)` | 仅 `Timeout`、`NetworkError`、`RateLimited`、`ServerError` 返回 true |
| `WithAttempts(int)`（internal） | 复制一份并更新 `Attempts`，保持对象对外只读 |

**维护注意**：新增 `ErrorKind` 时同步 `IsRetryable` 与 `LLMClient` 的分类 / 文案 / 测试。

### 7.5 `AIAssistantWindow.cs`（聊天窗口）

- **位置 / 命名空间**：`Assets/Editor/UI/AIAssistantWindow.cs`，`UnityAiAssistant.Editor.UI`
- **类**：`public class AIAssistantWindow : EditorWindow`
- **入口**：`[MenuItem("Window/AI 助手")]` → `Open()`（`minSize = 420 × 360`）

**字段**：

| 字段 | 类型 | 用途 |
|---|---|---|
| `_inputText` | `string` | 用户输入的问题 |
| `_outputText` | `string` | 追加式输出记录 |
| `_outputScroll` | `Vector2` | 输出区滚动位置 |
| `_isSending` | `bool` | 是否正在请求（驱动按钮禁用 / 取消显示） |
| `_requestCts` | `CancellationTokenSource` | 当前请求的取消源 |

**方法**：

| 方法 | 说明 |
|---|---|
| `Open()` | 菜单入口，打开/聚焦窗口并设最小尺寸 |
| `OnGUI()` | 每帧渲染：标题与说明 → 输入区（含字数）→ 操作栏 → 输出区 |
| `OnDisable()` | 窗口关闭时触发 `_requestCts?.Cancel()`，避免回写已销毁窗口 |
| `DrawHeader()` / `DrawInputArea()` / `DrawActionBar()` / `DrawOutputArea()` | 各区块绘制；操作栏含「设置…」「请求中… / 取消」「发送」「清空」 |
| `Send()` | 防重入、取 trim 后非空问题，`_ = SendAsync(question)` |
| `SendAsync(question)` | 读配置 → 管状态与 CTS → 等 `LLMClient.SendChatAsync` → 按成功/取消/失败追加输出 → finally 恢复状态 |
| `AppendOutput(text)` | 追加文本、滚动到底部、重绘 |
| `Clear()` | 清空输入/输出/滚动位置并刷新 |

**交互规则**：

- 发送按钮：输入为空或请求中时禁用；请求中显示「请求中…」与「取消」；请求中「清空」禁用。
- 配置无效时只输出 `[配置错误] ...`，不进入 `_isSending`，也不创建 CTS。
- 请求成功显示回复 + `（tokens: prompt=..., completion=..., total=...）`；取消显示 `[已取消] 请求已取消。`；失败显示 `[请求失败] ...`，仅 `Attempts > 1` 时附 `（共尝试 N 次）`。
- 窗口在请求期间关闭：`OnDisable` 取消；`SendAsync` 恢复后先判断 `this == null` 再决定是否写 UI。

**维护注意**：不要在 `OnGUI` 中直接创建/发送请求或做重计算；新增按钮时同步更新禁用条件与 `_isSending` 状态恢复路径。

### 7.6 `AIAssistantSettingsWindow.cs`（设置窗口）

- **位置 / 命名空间**：`Assets/Editor/UI/AIAssistantSettingsWindow.cs`，`UnityAiAssistant.Editor.UI`
- **类**：`public class AIAssistantSettingsWindow : EditorWindow`
- **入口**：`[MenuItem("Window/AI 助手设置")]` → `Open()`（`minSize = 480 × 460`；`OnEnable()` 也会 `ReloadFields()`）

**字段**：`_baseUrl`、`_model`、`_apiKeyInput`（密码框，不回填已有 Key）、`_configPath`、`_statusMessage`、`_statusType`、`_scroll`。

**方法**：

| 方法 | 说明 |
|---|---|
| `Open()` / `OnEnable()` / `ReloadFields()` | 打开、启用、重新读取 `LLMConfig.Load()` 与当前路径 |
| `OnGUI()` | 滚动视图内依次绘制：状态、连接参数、Key 操作、路径设置、状态提示 |
| `DrawCurrentState()` | 显示当前是否可用、Key 来源中文说明、掩码、本地配置文件路径、校验错误；检测旧版配置存在时提示迁移 |
| `DrawEditorFields()` | Base URL、Model、API Key（`PasswordField`）输入框 |
| `DrawKeyActions()` | 「临时使用（仅本次会话）」「清除临时 Key」「保存到本地配置（仓库外）」「删除本地配置…」 |
| `DrawPathSettings()` | 路径输入框、默认路径提示、「应用路径」「恢复默认路径」「迁移旧版配置」 |
| `UseTemporarily()` / `SaveToLocalConfig()` / `DeleteLocalConfigs()` / `ApplyConfigPath()` / `MigrateLegacyConfig()` | 对应 §6.5 的操作流程；删除与迁移前 `EditorUtility.DisplayDialog` 二次确认 |
| `SetStatus(message, type)` | 设置状态提示并 `Repaint()` |
| `DescribeSource(config)`（private static） | 将 `KeySource` 描述成中文（含「当前生效」提示） |

**维护注意**：

- 所有文件/路径/Key 操作都经 `LLMConfig`；窗口不直接 `File.*`。
- 删除配置、迁移配置属于破坏性操作，必须保留确认框。
- 新增配置项时同步输入框、`SaveToLocalConfig` 调用参数与 `ReloadFields`。

### 7.7 测试脚本

统一位于 `Assets/Tests/Editor/`，命名空间 `UnityAiAssistant.Editor.Tests`，`[Test]` 方法的纯逻辑测试不联网；需要文件时写到系统临时目录并在 `finally` 清理。

| 文件 | 测试数 | 覆盖内容 | 典型断言 / 注意点 |
|---|---|---|---|
| `LLMClientTests.cs` | 7 | `BuildRequestBody` 精确 JSON；`ParseResponse` 正常 / 非法 JSON / 缺 `choices` / 空 body；`TryExtractErrorMessage` 正常与 HTML 体 | 请求体字段顺序与 `stream:false`、`max_tokens:1024` 固定；空 body 会触发 `JsonUtility` 的 `ArgumentException`，必须归为 `ParseError` |
| `LLMConfigTests.cs` | 3 | 缺失文件、合法文件（读取值并拼出 `/chat/completions`）、空 Key | 验证 `ValidationError` 文案含「缺少本地配置文件」等 |
| `LLMErrorHandlingTests.cs` | 16 | 401/402/429/5xx/400/404/422 分类；各状态码提示；`error.message` 追加；3xx HTTP 与网络层 redirect 提示；网络错误关键字分类；常见网络失败翻译；保留原始错误；`IsRetryable`；构造参数默认值与非法参数；`WithAttempts` 不丢数据 | **断言了提示文案**：改 401 / 域名 / 3xx 等文案后必须同步测试；构造参数测试覆盖 `timeoutSeconds <= 0`、`maxRetries < 0`、`retryBaseDelayMilliseconds < 0` |
| `LLMConfigSecurityTests.cs` | 14 | 仅环境变量（无文件）可用；环境变量 > 会话 > 文件；文件 Key；缺文件/空 Key 报未配置；保存后读回；保存参数校验；非 http/https 读取被拒与保存被拒；掩码不泄全 Key；会话 Key 设置/清除；配置路径偏好与恢复默认；默认路径位于项目外 | `[TearDown]` 调 `ClearSessionApiKey()`；环境变量通过 `LoadFrom` 注入，不改真实环境；保存测试用临时路径 |

**怎么跑**：Unity 菜单 `Window → General → Test Runner` → `EditMode` → `Run All`，应为 **40 passed**。根据 `AGENTS.md` 要求，改完代码、提示文案或错误信息后**全量跑一遍**。

**扩展测试约定**：新测试放对应文件（或按新主题新建文件并在此表加行）；不读真实 Key、不写仓库目录、不依赖网络；涉及 `internal` 成员可直接调用（同一程序集 `Assembly-CSharp-Editor`）。

### 7.8 其他脚本与练习素材

| 文件 | 说明 |
|---|---|
| `docs/practice/w1-05-ask.ps1` | W1-05 PowerShell 版手动测试脚本：显式启用 TLS 1.2、`DefaultWebProxy = null` 绕系统代理、从 `UserSettings/ai-assistant.local.json` 读 Key/baseUrl/model，POST 到 `/chat/completions`。仅作历史练习，不参与 Unity 编译；配置迁到 `%APPDATA%` 后需改路径或改用环境变量 |
| `docs/practice/w1-05-ask.sh` | 同上，Git Bash 版，依赖 `curl / sed / grep`，不依赖 Python；同样只读旧版 `UserSettings` 路径 |
| `docs/practice/W1-04-review-sample.cs` | W1-04 代码审查练习素材（故意含问题的示例），不参与编译、不在 `Assets/` 下；假 Key 已改为占位文字 |

---

## 8. 配置、外部接口与日志

### 8.1 配置文件与路径

| 项 | 值 |
|---|---|
| 默认配置路径 | `%APPDATA%\UnityAiAssistant\ai-assistant.json`（仓库外，不入库） |
| 路径覆盖 | `EditorPrefs["UnityAiAssistant.ConfigPath"]`（设置页可改 / 恢复默认） |
| 旧版兼容路径 | `<项目根>/UserSettings/ai-assistant.local.json`（`.gitignore` 忽略，仅回退读取） |
| 环境变量 | `DEEPSEEK_API_KEY`（优先级最高） |
| JSON 字段 | `provider`（固定写 `deepseek`）、`baseUrl`、`model`、`apiKey` |
| 编码 | UTF-8 无 BOM；保存时 `JsonUtility.ToJson(local, true)` 缩进 |
| 验证逻辑 | Key 非空 + `baseUrl` 为 http/https 绝对地址（保存时同样校验） |

### 8.2 外部接口（OpenAI 兼容）

**请求**：

```
POST {baseUrl}/chat/completions
Content-Type: application/json; charset=utf-8
Authorization: Bearer <API Key>
```

```json
{
    "model": "deepseek-chat",
    "messages": [
        { "role": "user", "content": "用户的问题" }
    ],
    "stream": false,
    "max_tokens": 1024
}
```

**成功响应（节选字段）**：

```json
{
    "choices": [
        { "index": 0, "message": { "role": "assistant", "content": "模型回复" } }
    ],
    "usage": { "prompt_tokens": 8, "completion_tokens": 30, "total_tokens": 38 }
}
```

**错误响应（节选字段）**：

```json
{ "error": { "message": "Authentication Fails", "type": "authentication_error", "code": "invalid_request_error" } }
```

### 8.3 Console 日志约定

| 前缀 | 示例 / 含义 | 级别 |
|---|---|---|
| `[LLMClient] POST {url}` + `请求体: {...}` | 请求开始（**不含 Key**） | Log |
| `[LLMClient] 请求成功：prompt_tokens=...，completion_tokens=...，total_tokens=...` | 成功与用量 | Log |
| `[LLMClient] 请求已取消。` | 用户在逐帧循环中取消 | Log |
| `[LLMClient] 第 n/3 次请求失败（Kind）：原因，x 秒后重试。` | 自动重试前提示 | Warning |
| `[LLMClient] 请求超时（超过 30 秒）...` / 各类错误中文提示 | 失败最终原因 | Warning |
| `[LLMClient] 响应解析失败：...` | JSON 结构不符合预期 | Warning |
| `[AI 助手] 发送时发生未预期异常：...` | 窗口侧兜底异常（正常不应出现） | Error |

> 排查提示：看到「HTTPS 证书校验失败（Unable to complete SSL connection）」时先查系统代理（Clash Verge 7897 节点 TLS 握手失败），不是 Key 配错；用 curl 直连 `/models` 可快速区分。

---

## 9. 如何扩展本文档（维护约定）

### 9.1 每次任务收尾的固定动作

按以下顺序更新，**不重排旧内容**：

| 发生了什么 | 必须更新哪里 |
|---|---|
| 新提交（代码 / 文档） | §4 对应阶段表格**末尾加一行**：提交号、日期、任务、改动要点、影响文件；更新顶部「最后更新 / 对应代码状态 / 阶段」 |
| 新增脚本 | §3 目录树加一行；§7.1 索引表加一行；§7 新增该脚本小节（复制下方模板）；若新增测试，同步 §7.7 表与顶部测试总数 |
| 修改已有脚本的职责 / 成员 | 改对应 §7.x 的成员表与「维护注意」；若调用关系变了，改 §6 流程图与步骤表；更新行数（如保留行数列） |
| 新增 / 修改配置项、路径、环境变量 | §6.2 流程图、§7.3、§8.1 |
| 新增错误类型 / 状态码分支 / 重试规则 | §6.3 表格、§7.2、§7.4、对应测试 |
| 新增 UI 窗口或按钮 | §5.1 分层图、§6 增加流程小节、§7 对应窗口小节 |
| 新增周 / 新阶段 | §4.1 总览加一行；新增 §4.x 小节；必要时补「这一阶段解决了什么」 |

### 9.2 新增脚本的详情模板（复制后填写）

```markdown
### 7.x `文件名.cs`（一句话职责）

- **位置 / 命名空间**：`Assets/...`，`UnityAiAssistant.Editor.Xxx`
- **类 / 类型**：`public ...`
- **职责**：（3 句以内，说清输入、输出、边界）
- **依赖**：（引用了哪些 Unity / 系统 / 本项目类型）

**关键成员**：

| 成员 | 类型 | 说明 |
|---|---|---|
|  |  |  |

**调用关系**：
- 谁调用它：
- 它调用谁：

**维护注意**：
- （修改时容易踩的坑、必须同步改的地方）
```

### 9.3 新增任务的提交前检查清单

- [ ] 代码/文档改动已自查 diff；无真实 Key（`git grep -nE "sk-[A-Za-z0-9]{10,}" -- . ':!*.meta'` 无结果）
- [ ] 新文件带 `.meta`（如涉及 Unity 资源）
- [ ] Unity Console 0 error（不引入新 warning）；全量 Test Runner 通过
- [ ] 本文档 §4 时间线、§7 脚本说明已按 §9.1 同步；顶部版本行已更新
- [ ] 如涉及规范 / 坑点：同步 `AGENTS.md`（必要时升版本号）
- [ ] 任务粒度提交并推送 `origin/main`

### 9.4 文档质量约定

1. **一表一事实**：表格行只写已验证事实；不确定的内容不写，或标注「待验证」并在验证后删除标注。
2. **代码块可复制**：命令、JSON、流程文本可直接复制；不要把关键路径写死为某台机器的绝对路径（`%APPDATA%`、`<项目根>` 这类占位写法优先）。
3. **章节编号稳定**：新增小节用「追加」的方式（如 7.9、4.6），不插入打乱编号，避免外部链接失效。
4. **控制长度**：每个脚本小节 ≤ 60 行；细节写进代码注释，文档保留结构、接口、调用关系与维护提醒。

---

## 10. 相关文档与术语

### 10.1 相关文档

| 文档 | 内容 |
|---|---|
| [`README.md`](../README.md) | 仓库入口与打开方式 |
| [`AGENTS.md`](../AGENTS.md) | 项目约定 v0.2：环境、命名、红线、验收、已知坑 |
| [`docs/weekly/week1.md`](weekly/week1.md) | 第 1 周复盘（工具与规范就位） |
| [`docs/weekly/week2.md`](weekly/week2.md) | 第 2 周复盘（最小闭环，40 测试） |
| [`docs/practice/W2-05-review.md`](practice/W2-05-review.md) | W2-05 代码审查记录（13 条 → 采纳 5 / 不采纳 8） |
| [`docs/practice/W1-05-api-test.md`](practice/W1-05-api-test.md) | W1-05 接口验证记录 |

### 10.2 术语表

| 术语 | 说明 |
|---|---|
| LLM | 大语言模型；本项目通过 OpenAI 兼容接口调用 |
| OpenAI 兼容接口 | `POST /chat/completions`，请求/响应字段与 OpenAI Chat Completions API 对齐（DeepSeek 等均兼容） |
| Editor-only | 只编入 `Assembly-CSharp-Editor`，只在 Unity 编辑器内运行，不进入 Player 构建 |
| EditMode 测试 | 不需要运行场景 / 进入 Play 模式的单元测试，放在 `Assets/Tests/Editor/` |
| SSE | Server-Sent Events，流式响应格式（`data: ...` 行），第 3 周 W3-01 将接入；当前 `stream:false` |
| EditorPrefs | Unity 编辑器的本机键值存储（Windows 在注册表），本项目用它存配置路径覆盖值 |
| 退避重试 | 失败后按递增间隔重试：本项目为 1s → 2s，最多重试 2 次 |
| 掩码 | 只展示 Key 后 4 位（如 `****e1cf`），界面与日志永不显示完整 Key |
