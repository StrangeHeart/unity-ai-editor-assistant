# 第 2 周复盘 · 最小闭环 — Unity 编辑器里发出第一个 LLM 请求（2026-12-23 ~ 2026-12-29）

> 复盘时间：2026-12-22（提前完成：12-21 提前开工，两天做完 6 项）｜ 状态：✅ 已补全
> 工时口径：按 Excel「任务清单」节奏，每项 0.5h，合计 3h（每日记录按 0.3h/项记）。
> 模板：`docs/weekly/_template.md` ｜ Excel 同步：已同步「任务清单」W2-01 ~ W2-06 与「进度复盘」第 5 行

## 0. 本周三行（W2-06 验收）

1. **做了什么**：W2-01 ~ W2-06 六项全部完成——`Window/AI 助手` 能发真实请求并显示回复；`LLMClient` 有 30s 超时、1s/2s 退避重试、401/402/429/5xx/网络/解析分类中文提示与取消；Key 改为仓库外配置 + 环境变量 + 会话临时 Key 三级优先级并新增设置页；做了第一次 AI Code Review（13 条采纳 5 条），40 个 EditMode 测试全绿。
2. **最大收获**：LLM 调用剥开就是「异步 HTTP + JSON」，难的是失败路径——超时、限流、401、代理证书、重定向都要提前设计成可读的结果对象；Code Review 能发现手工测试测不出的隐患（取消回调线程安全）。
3. **下周想改的**：改任何提示文案/接口/常量后都跑全量 Run All；第 3 周第一件事先用 `curl -N` 把 SSE 原始 `data:` 行看清楚再写 C#。

## 1. 一句话结论

6 项任务 6/6 完成，编辑器内的「提问 → 请求 → 回复 / 可读报错 / 可取消 / Key 不落库」最小闭环跑通（计划 20h / 实际 3h）；唯一没达标的是节奏——两天集中做完（开工 2 天，目标 ≥5 天）。

## 2. 任务与工时

| 任务 | 计划(h) | 实际(h) | 状态 | 产出 / 链接 |
|---|---:|---:|---|---|
| W2-01 创建 EditorWindow 骨架 | 3 | 0.5 | ✅ 12-21 | `Assets/Editor/UI/AIAssistantWindow.cs`（菜单 `Window/AI 助手`；输入/字数/发送/清空/可滚动输出，空输入禁用）；提交 `9cef567` |
| W2-02 写 LLMClient：POST + JSON 解析 | 4 | 0.5 | ✅ 12-21 | `Assets/Editor/Core/LLMClient.cs`、`LLMConfig.cs`、`LLMResult.cs`；10 个测试；实测 DeepSeek 回复 `total_tokens=38`；提交 `56f2817` + `372af5a` |
| W2-03 超时、错误处理与重试 | 4 | 0.5 | ✅ 12-21 | 30s 超时 + 1s/2s 退避重试 2 次；401/402/429/5xx/网络/解析分类提示；`Attempts` 标注；新增 14 个测试（共 24 个）；提交 `4ba1db3` |
| W2-04 API Key 安全存储 | 3 | 0.5 | ✅ 12-21 | `LLMConfig` 重写（环境变量 > 会话临时 > 仓库外 `%APPDATA%\UnityAiAssistant\ai-assistant.json` > 旧版回退）；新增设置页 `AIAssistantSettingsWindow.cs`；新增 12 个测试（共 36 个）；提交 `1cb7a00` |
| W2-05 第一次用 AI 做 Code Review | 3 | 0.5 | ✅ 12-22 | `docs/practice/W2-05-review.md`：审查 13 条 → 采纳 5（取消主线程逐帧检查、异常兜底、`baseUrl` 限 http/https、`redirectLimit = 0`、超时判断去重）、不采纳 8 条记理由；修遗留红测试；新增 4 个测试（共 40 个）；提交 `49c7825` |
| W2-06 第 2 周复盘 | 3 | 0.5 | ✅ 12-22 | 本篇 `docs/weekly/week2.md`；更新 `AGENTS.md` v0.2（Key 存储、红线补充、已知坑）；勾选第 2 周 README 底部复盘；同步 Excel「任务清单」「进度复盘」；提交 `a27cf62` 已推 |

- **合计：计划 20h / 实际 3h**（偏差 −17h，实际为计划的 15%）。原因：每项任务被拆得足够小、已有第 1 周接口验证与规范基础、AI 协作直接产出完整文件；「3~4h/任务」是上限估计，未把省下的时间转为加码。
- **开工天数：2 / 7**（12-21、12-22 两天集中完成；本周计划窗口 12-23 ~ 12-29，属提前开工并提前收尾）。目标 ≥5 天未达，原因：连续两天各约 1h 把 6 项做完，没有分散到每天。
- **本周提交**：`9cef567` → `56f2817` → `372af5a` → `4ba1db3` → `1cb7a00` → `49c7825` → `a27cf62` → `ec6a9c3`（8 次，均已推送 origin/main）；另 W2 前环境准备 `c66e522`（Cursor 集成包）、`4b090b9`（`.cursorignore`）。
- **本周交付物**：`Assets/Editor/Core/`（`LLMClient.cs` / `LLMConfig.cs` / `LLMResult.cs`）、`Assets/Editor/UI/`（`AIAssistantWindow.cs` / `AIAssistantSettingsWindow.cs`）、`Assets/Tests/Editor/` 4 个测试文件共 40 个测试、`docs/practice/W2-05-review.md`、桌面 `进度/第2周工作总结.md`、`docs/weekly/week2.md`。

## 3. 最大收获（能讲给别人听）

1. **失败路径才是工具的主要工作量**：一个「能发请求」的窗口 1 小时就能写完，但可用性来自 30s 超时、1s/2s 退避重试、401/402/429/5xx 分开提示、取消后保留输入、未配置 Key 的明确指引——而每一项都对应一个 `LLMResult.ErrorKind` 与一个测试。
2. **密钥安全是一套机制，不是一句「别写死」**：来源有优先级（环境变量 > 会话临时 Key > 仓库外配置 `%APPDATA%\UnityAiAssistant\ai-assistant.json` > 旧位置回退）、展示有掩码（只露后 4 位）、删除配置后必须给「未配置 API Key」、提交前用 `git grep -nE "sk-[A-Za-z0-9]{10,}"` 与 `git log -S` 自查；同时把 W1-04 练习里的假 Key 换成占位文字避免误报。
3. **AI 审查 + 自己判断**：T2 提示词让 AI 按 Bug/安全/性能/可读性带行号与严重度列了 13 条，只采纳 5 条——最有价值的一条（取消回调可能在后台线程 `Abort`）是手工点取消永远测不出来的；不采纳也要写理由，审查报告的行号要自己对照 `git show <commit>:<file>` 抽查，不能盲信。

## 4. 卡点与解决

| 卡点 | 怎么解决的 / 还没解决 | 以后怎么避免 |
|---|---|---|
| Unity 根目录没有 `.sln/.csproj`；Cursor 扩展选哪个（12-21 前环境准备） | `com.unity.ide.visualstudio` 只认 `*Code*.exe`，Cursor 路径下 Generate 面板不出现 → 接入 `com.boxqkrtm.ide.cursor` v2.0.31，生成 `.slnx` + SDK-style `.csproj`；`.slnx` 需 .NET SDK ≥9 → 安装 10.0.405；删 TestScript 后旧 csproj 成孤儿 → 手动删除由包自动重建；加 `.cursorignore` 排除 Unity 生成目录 | Cursor 自定义路径用社区集成包；装包后确认 SDK 版本；删源文件后顺手看 csproj 引用 |
| 迁移 Key 后请求报 `HTTPS 证书校验失败（原始错误：Unable to complete SSL connection）`（12-21） | 先核对配置（baseUrl/model/Key 35 位无空格）→ curl 直连 `GET /models` 200（Key 有效）→ curl 走 `127.0.0.1:7897` 报 `curl: (35) schannel: failed to receive handshake` 同源 → 7897 属于 Clash Verge（verge-mihomo，global 模式），代理节点 TLS 握手失败；关闭系统代理即恢复；验证后从备份恢复仓库外配置 | 用 AI 助手前关 Clash Verge 系统代理，或加 `DOMAIN-SUFFIX,deepseek.com,DIRECT`；报错先分层验证「配置 → 直连 → 代理」 |
| `git push` 直连多次失败（`Empty reply` / 超时 / `Connection was reset`） | 改走 7897 代理 `git -c "http.https://github.com.proxy=http://127.0.0.1:7897" push origin main` 成功 | 直连失败立即换代理；两条命令都写进状态卡与 AGENTS.md 已知坑 |
| W2-05 验证时 `BuildHttpErrorMessage_401_PointsToApiKey` 爆红 | W2-03 测试断言 401 文案含旧路径 `ai-assistant.local.json`，W2-04 把提示改指「Window/AI 助手设置」时漏改断言（当时误判无测试断言旧文案）→ 断言改为含「AI 助手设置」并加注释 | 改提示文案/错误信息/接口返回后**全量** Run All，不只跑新加的测试 |
| W2-02 验证日志只看到 `请求成功：prompt_tokens=…` 没看到 `max_tokens:1024`（12-21） | 正常现象：usage 成功日志与请求体日志是两条，请求体日志在发送前打印 | 验收时按「发送前」与「完成后」两条日志对照看 |

## 5. 下周调整（最多 3 条，可执行）

- [ ] **W3-01 第一步固定为 `curl -N`**：开工先把 W1-05 的请求体复制一份改 `"stream": true`，用 `curl -N` 看原始 `data:` 行，把样例存进 `docs/practice/W3-01-sse-sample.txt`，再动手改 `LLMClient`。
- [ ] **改完任何文案/接口/公开常量后全量 Run All（40 个）**，红了先修断言再提交（W2-05 教训）。
- [ ] **用 AI 助手前先确认 Clash Verge 系统代理已关**；push 失败直接换 7897 代理命令（两条路交替）。

## 6. 需要 AI / 计划调整的事项

- **计划不用改任务，但可以加码**：本周实际 3h 远低于计划 20h，第 3 周（20h）可按计划做，也可视时间加一个小加码：给 SSE 解析补「跨块断行」与 `[DONE]` 的纯逻辑测试（W3-01 验收的一部分）。
- **第 3 周第一件事（可执行动作）**：`W3-01 接入流式输出（SSE）`——开工先执行一条 `curl -N` 流式请求，看 `data: {...}` 与 `data: [DONE]` 的实际形状，落盘为 `docs/practice/W3-01-sse-sample.txt`；再用 `DownloadHandlerScript` 在 C# 里逐块收数据。
- **需要同步到状态卡的注意**：W2-05 已把取消改成主线程逐帧检查（W3-02 在此基础上做「停止」按钮，重点放在保留已输出内容与 SSE 流关闭）；AGENTS.md 已升到 v0.2，新增「已知坑」章节。
- **遗留问题**：无（状态卡「⏳ 遗留问题」为空）；只保留非阻塞环境提醒（Clash 代理、push 代理、Unity 网络噪音日志）。

## 7. 验收对照

本周交付 / 验收（第 2 周 README 顶部）：
- [x] 窗口里输入问题能拿到回答——`Window/AI 助手` 实测 DeepSeek 返回回复（`total_tokens=38`）
- [x] 断网 / 错误 Key 时给友好错误——401/402/429/5xx/网络/解析分类中文提示；错误 Key 立即 401、错误地址重试 3 次后给中文提示且 UI 可恢复；未配置 Key 提示「未配置 API Key」
- [x] 代码提交到 Git——8 次提交全部推送 `origin/main`（`9cef567` → `ec6a9c3`）

W2-06 验收：
- [x] `docs/weekly/week2.md` 完成——本篇
- [x] 下周计划明确 1 个第一动作——见第 6 节（W3-01 先 `curl -N` 看 SSE 样例）
- [x] 新约定已同步 `AGENTS.md`——v0.2：红线 1 Key 存储更新、红线 6 补「仅 http/https、禁止自动重定向、失败统一转 LLMResult」、测试改全量、新增第 8 节「已知坑」
- [x] Excel 已同步——「任务清单」W2-01 ~ W2-06 已完成（各 0.5h）、「进度复盘」第 5 行已填
