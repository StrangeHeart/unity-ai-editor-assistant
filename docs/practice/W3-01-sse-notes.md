# W3-01 · SSE 流式输出样例分析（2026-12-25）

> 原始抓包：同目录 `W3-01-sse-sample.txt`（`curl -N` 原样输出，共 201 行，其中 100 行 `data:`）。
> 目的：先看清 DeepSeek 流式响应的真实结构，再写 C# 解析，不靠猜。

## 1. 抓包命令

```bash
curl.exe -N -sS --noproxy "*" --max-time 60 "https://api.deepseek.com/chat/completions" \
  -H "Content-Type: application/json" \
  -H "Authorization: Bearer <API_KEY>" \
  -d '{"model":"deepseek-chat","messages":[{"role":"user","content":"用三句话解释什么是 SSE，回答里带一个短代码示例"}],"stream":true,"max_tokens":200}'
```

- `-N`（`--no-buffer`）关闭 curl 的输出缓冲，数据到一块打印一块，才能看到「流」。
- `--noproxy "*"` 直连，绕开本机 Clash Verge 的系统代理 7897（否则会报 `curl: (35) schannel`，见第 2 周日志）。
- 请求体只比第 2 周多一个 `"stream": true`；`max_tokens` 用小值即可看结构。

## 2. 真实结构（看这 5 类行就够了）

| 顺序 | 行内容（节选） | 说明 |
|---|---|---|
| 1 | `data: {"choices":[{"index":0,"delta":{"role":"assistant","content":""},"finish_reason":null}]}` | 首块只有 `delta.role`，`content` 是空串，不输出 |
| 2~N | `data: {"choices":[{"index":0,"delta":{"content":"SS"},"finish_reason":null}]}` | 每个增量块 1~几个字符（示例里有 `"SS"`、`"E"` 这样的逐字块） |
| 中间 | `data: {"choices":[{"delta":{"content":""},"finish_reason":null}]}` | 可能夹杂空内容块，要跳过空串 |
| 末尾 | `data: {"choices":[{"index":0,"delta":{"content":""},"finish_reason":"stop"}],"usage":{"prompt_tokens":18,"completion_tokens":97,"total_tokens":115}}` | 最后一块带 `finish_reason` 和 `usage`（DeepSeek 不用传 `stream_options` 也会返回） |
| 结束 | `data: [DONE]` | 结束标记，收到后停止解析 |

其他观察到的事实：

- 每个事件之间有一个**空行**；整份样例里所有非空行都是 `data:` 开头（前缀统计 `{'data': 100}`），没有 `event:` / `id:` / `:` 注释行，但解析器仍按 SSE 规范忽略它们。
- 样例请求的是 `deepseek-chat`，返回块里的 `model` 字段是 `deepseek-flash`（服务端路由），说明**不要依赖响应里的 model 字段做判断**，以请求配置为准。
- 每块 JSON 里还有 `id`、`object`、`created`、`system_fingerprint`、`logprobs`、`prompt_tokens_details` 等字段，解析时只声明需要的（`choices[0].delta.content`、`choices[0].finish_reason`、`usage`），其余 `JsonUtility` 自动忽略。

## 3. 对 C# 实现的 4 点约束

1. **按行解析**：`data:` 之后到换行为止是完整 JSON；只有遇到 0x0A 才把整行按 UTF-8 解码，避免把 JSON 或汉字切成两半。
2. **按字节缓冲**：网络分块可以切在任意位置（行中、JSON 中、UTF-8 三字节中间）。UTF-8 多字节序列不会出现 0x0A，所以「按字节找换行 → 整行解码」天然不会出现半个汉字乱码（对应测试 `Feed_Utf8CharSplitAcrossChunks_NoGarbledText`）。
3. **处理 `[DONE]`**：收到后 `IsDone = true`，忽略同一批里后续字节，也不再读取。
4. **解析收尾**：最后一行可能没有换行符，流关闭时（`CompleteContent`）要补解析一次（对应测试 `Complete_FlushesLastLineWithoutTrailingNewline`）。

## 4. 实现落点

- `Assets/Editor/Core/SseParser.cs`：纯逻辑解析器（字节缓冲 → 整行 → `SseEvent` 列表；记录 `finish_reason` 与 `usage`；错误 JSON / 接口 `error` 块分别标记）。
- `Assets/Editor/Core/SseDownloadHandler.cs`：`DownloadHandlerScript` 子类，把 `ReceiveData` 分块字节喂给解析器，事件先入队，由 `LLMClient` 在主线程取走。
- `Assets/Editor/Core/LLMClient.cs`：`SendChatStreamAsync`（流式主入口，空闲超时 + 仅未输出前重试 + 取消保留已输出内容）。
- `Assets/Editor/UI/AIAssistantWindow.cs`：改为流式显示，增量直接追加到输出区。
