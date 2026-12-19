# W1-05 · 申请 API Key 并用 curl 跑通第一个请求

## 0. 前置：注册并创建 Key（你来做，约 10 分钟）

1. 打开 DeepSeek 开放平台 `https://platform.deepseek.com`，用手机号 / 邮箱注册并登录。
2. 左侧 **充值**：先充 **10 元**（`deepseek-chat` 按 token 计费，练习用很久；价格以官网当期为准）。
3. 左侧 **API Keys** → **创建 API Key** → 起个名字（如 `unity-ai-practice`）→ 复制生成的 `sk-...`。
   - Key 只在创建时完整显示一次，先粘到记事本里再填配置。
4. 打开本仓库的 `UserSettings/ai-assistant.local.json`，把 Key 填进 `apiKey`（该文件已被 `.gitignore` 忽略，**不会入库**）：

```json
{
  "provider": "deepseek",
  "baseUrl": "https://api.deepseek.com",
  "model": "deepseek-chat",
  "apiKey": "sk-你的Key"
}
```

## 1. 在终端跑通请求（我带你验证）

仓库根目录执行（Git Bash / 任意带 bash 的终端）：

```bash
bash docs/practice/w1-05-ask.sh "你好"
```

脚本做的事：从本地配置读 Key → `POST https://api.deepseek.com/chat/completions` → 打印原始 JSON、`choices[0].message.content` 和 token 用量。只依赖 Git Bash 自带的 `curl`/`sed`/`grep`，**不需要 Python**。

> **为什么第一次跑失败**：本机的 `python` / `python3` 只是微软商店的占位符（`WindowsApps\python.exe`），且普通 PowerShell 里没有 `bash` 命令。所以脚本已改成不依赖 Python；另外提供了 PowerShell 版：
>
> ```powershell
> powershell -ExecutionPolicy Bypass -File docs\practice\w1-05-ask.ps1
> powershell -ExecutionPolicy Bypass -File docs\practice\w1-05-ask.ps1 -Prompt "用一句话介绍 Unity"
> ```
>
> PowerShell 版已处理两件事：显式启用 TLS 1.2；绕过系统代理（Clash 走海外节点访问 DeepSeek 会超时）。

等价的手写 curl（理解用）：

```bash
curl https://api.deepseek.com/chat/completions \
  -H "Content-Type: application/json" \
  -H "Authorization: Bearer $DEEPSEEK_API_KEY" \
  -d '{"model":"deepseek-chat","messages":[{"role":"user","content":"你好"}],"stream":false}'
```

## 2. 正常返回长什么样（记住这四个字段）

```json
{
  "id": "chatcmpl-...",
  "choices": [
    { "index": 0, "message": { "role": "assistant", "content": "你好！..." }, "finish_reason": "stop" }
  ],
  "usage": { "prompt_tokens": 4, "completion_tokens": 18, "total_tokens": 22 }
}
```

- 请求三件套：`model`、`messages`（`role` = `system`/`user`/`assistant`，`content` 是内容）、`stream`。
- 响应取内容：`choices[0].message.content`；计费看 `usage` 的 token 数。
- 第 2 周写 C# 时，就是把上面 curl 换成 `HttpClient`，JSON 结构完全一样。

## 3. 常见错误码

| HTTP | 含义 | 处理 |
|---|---|---|
| 401 | Key 错误 / 没带 `Authorization: Bearer` | 检查配置里的 `apiKey` 是否粘全 |
| 402 | 余额不足 | 去开放平台充值 |
| 422 | 请求体参数错 | 检查 JSON 是否合法、`model` 名是否写错 |
| 429 | 频率超限 | 等几秒重试 |
| 超时 / 连接失败 | 网络问题 | 本机直连 `api.deepseek.com` 已测通（可能慢一点），无需代理 |

## 4. 验收清单

- [x] 终端打印出 `choices[0].message.content`（中文回复）—— 2026-12-19 已跑通（`deepseek-chat` → 返回 `choices[0].message.content`，usage: prompt=5/completion=11/total=16）
- [x] 输出留档：`进度/日志/2026-12-19-w1-05-response.txt`（终端文本，无需截图）
- [x] `git check-ignore -v UserSettings/ai-assistant.local.json` 有输出（文件被忽略）
- [x] `git status` 里没有出现 Key 文件
