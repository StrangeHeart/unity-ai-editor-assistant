# AGENTS.md — 项目约定 v0.1

> 任何 AI（Cursor / Copilot / 其他助手）在本仓库写代码前**先读本文件**。人也要照它 review。
> 上次更新：2026-12-17（v0.1，首次定稿）。

## 1. 项目是什么

**Unity 编辑器 AI 助手**：在 Unity Editor 里接入大模型（LLM），用自然语言完成
① 代码审查（GC / 性能 / 空引用）② 生成 Editor 工具脚本 ③ Tool Calling 驱动编辑器操作。
最终作为求职作品集开源。仓库：`unity-ai-editor-assistant`。

## 2. 环境与边界（已确认）

| 项目 | 约定 |
|---|---|
| Unity | **2022.3.17f1c1**（LTS），2D 模板，**Built-in 渲染管线**（未引 URP） |
| C# | C# 9 / .NET Standard 2.1（Unity 2022.3 默认），4 空格缩进，Allman 大括号 |
| 程序集 | 仅 Editor 侧（`Assets/Editor/` → `Assembly-CSharp-Editor`）；**不涉及热更**（无 HybridCLR / YooAsset），不引入第三方 DLL，除非先讨论并说明理由 |
| 命名空间 | 根 `UnityAiAssistant`，按层：`UnityAiAssistant.Editor.Core` / `.Tools` / `.UI` |
| AI 编码工具 | Cursor；LLM 走 **OpenAI 兼容接口**（默认 DeepSeek，`baseUrl` / `model` 可配置） |
| 测试 | Unity Test Framework 1.1.33（EditMode 测试放 `Assets/Tests/Editor/`） |

## 3. 目录结构

```
Assets/
  Editor/                # 编辑器代码（不进入 Player 构建）
    Core/                # LLMClient、配置、SSE 解析等纯逻辑
    Tools/               # Tool Calling 的指令执行器
    UI/                  # EditorWindow 面板
  Scripts/               # 运行时代码（目前为空，非必要不放）
  Tests/Editor/          # EditMode 测试
  Scenes/                # 演示场景
docs/
  weekly/                # 周进展 week1.md ...
AGENTS.md                # 本文件
README.md
```

新文件必须带 `.meta` 一起提交；不要在仓库根乱放临时文件。

## 4. 命名规范

- 类型 / 方法 / 属性 / 常量 / 枚举值：`PascalCase`；私有/受保护字段：`_camelCase`；局部变量、参数：`camelCase`。
- 接口 `ILLMClient`；异步方法后缀 `Async`；事件 `OnXxx`；EditorWindow 类以 `Window` 结尾；配置类以 `Settings` 结尾。
- 序列化私有字段写 `[SerializeField] private int _maxTokens;`，不写 public 字段。
- 文件名 = 主类名；一个文件一个 public 类型。
- 提交信息：`feat|fix|docs|chore|test(scope): 中文简述`，一次提交 = 一个完整任务。

## 5. 禁止事项（红线）

1. **密钥不入库**：API Key 只从 `UserSettings/ai-assistant.local.json`（已 gitignore）或环境变量读取，代码、注释、日志里都不得出现真实 Key；提交前看 diff。
2. **AI 改动前先 commit**：工作区不干净时不接受 AI 批量改写。
3. **生成的脚本 / 文件操作不自动执行**：写文件、改场景物体、批量重命名前必须弹窗确认，并调用 `Undo.RegisterCompleteObjectUndo` 支持撤销。
4. **不写占位代码**：不留 `TODO` / `NotImplementedException` / 假数据冒充结果；交付必须能编译。
5. **不臆造 API**：只用 Unity 2022.3 真实存在的 API；旧 API 用新写法（`FindObjectOfType` → `FindFirstObjectByType`）。不确定就先说明假设。
6. **不阻塞编辑器主线程**：网络请求一律异步（`HttpClient` / `UnityWebRequest` 均可，流式用 SSE 增量解析），支持 `CancellationToken`；不得在 `OnGUI` / `Update` 里发请求或每帧产生大块 GC 分配。
7. **不改 `Packages/manifest.json`、`ProjectSettings/`**，除非任务明确要求且说明影响。

## 6. 什么算完成（验收标准）

- [ ] Unity Console **0 error**（新代码不引入新 warning），能编译。
- [ ] 功能有可见验证：菜单 / 窗口能打开并跑通一次；核心逻辑至少有 1 个 EditMode 测试。
- [ ] 满足上面 7 条红线（尤其 Key 安全、无占位、支持取消）。
- [ ] 有改动说明（改了什么、为什么、风险/后续项），并已 `git diff` 自检。
- [ ] 按任务粒度提交并推送到 `origin/main`。

## 7. 和 AI 协作时

- 给 AI 的上下文 = 相关文件 + 本文件 + 明确的验收标准；需求不清先问，不要猜着写。
- 输出偏好：**完整文件（可直接替换）+ 关键注释 + 风险与注意事项**，不要零碎补丁。
- 报错时给最小复现 + 完整报错原文；AI 修改后必须自己读 diff 再接受。

---
_变更记录：v0.0 项目初始化草稿（2026-12-15）→ v0.1 补全环境、命名、目录边界、红线与验收（2026-12-17）。_
