# Unity 编辑器 AI 助手（unity-ai-editor-assistant）

在 Unity Editor 中接入大模型（LLM）的编辑器工具：用自然语言完成代码审查、生成 Editor 脚本，并通过 Tool Calling 驱动编辑器操作。

## 技术栈

- Unity 2022.3.17f1c1（2D 模板）
- C#（Editor 程序集）
- LLM API：兼容 OpenAI 接口的服务（DeepSeek / 通义千问等，第 2 周接入）

## 目录结构

```
Assets/              Unity 资源（脚本、场景、编辑器扩展）
  Scenes/            默认场景 SampleScene
Packages/            包依赖清单（manifest.json）
ProjectSettings/     Unity 工程设置
.gitignore           忽略 Library/Temp/Logs/UserSettings 等本机缓存
AGENTS.md            项目约定（AI 协作前必读）
```

## 打开方式

Unity Hub → Projects → Add → 选择本目录（或在 `F:\Projects\unity-ai-editor-assistant` 中打开）。
编辑器版本：**2022.3.17f1c1**。

## 开发约定

- `Library/`、`Temp/`、`Logs/`、`UserSettings/` 不提交，由 Unity 自动生成。
- 任何 API Key、Token、本地密钥文件不得提交到仓库（已在 `.gitignore` 中忽略 `.env`、`*.env`、`secrets/`）。
- 每次提交粒度 = 一个完整任务；改代码前先 commit，方便回滚与 diff 审查。
- 完整的命名规范、目录边界、红线与验收标准见 [`AGENTS.md`](AGENTS.md)。

## 学习进度

本项目对应 8 周「Unity × AI」学习计划（2026-12-16 ~ 2027-02-09），
当前处于 **第 1 周：工具与规范就位**（W1-03 起草项目约定 AGENTS.md v0.1）。
