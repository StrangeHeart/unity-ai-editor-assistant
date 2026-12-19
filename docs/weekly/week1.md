# 第 1 周复盘 · 工具与规范就位（2026-12-16 ~ 2026-12-22）

> 复盘时间：2026-12-19 晚（提前完成 12-20 周日复盘）｜ 状态：✅ 已补全
> 工时口径：按 Excel「任务清单」，每项 1h，合计 6h。
> 模板：`docs/weekly/_template.md` ｜ Excel 同步：待填「进度复盘」第 4 行

## 0. 本周三行（W1-06 验收）

1. **做了什么**：W1-01 ~ W1-06 六项全部完成——Cursor + Git + Unity 工程就位，AGENTS.md v0.1 定稿，Prompt 四要素做过 A/B 对比，DeepSeek API 用 curl / ps1 跑通（usage 5/11/16），每日 20:00 提醒与周复盘模板上线。
2. **最大收获**：AI 协作三件底事——先约定（AGENTS.md）、有安全网（改代码前先 commit）、用四要素提问；LLM 调用本质就是 HTTP + JSON，返回 `choices[0].message.content`，按 usage 的 token 计费。
3. **下周想改的**：把「先用 curl 验证、再搬进 C#」当固定套路；写 C# 前把 Cursor 的 C# 补全与 Unity 的 `.sln/.csproj` 生成配好。

## 1. 一句话结论

6 项任务 6/6 完成，工具链与协作规范全部就位（计划 18h / 实际 6h）；唯一没达标的是开工天数 4/7（12-18 空缺一天，距 5 天差 1 天）。

## 2. 任务与工时

| 任务 | 计划(h) | 实际(h) | 状态 | 产出 / 链接 |
|---|---:|---:|---|---|
| W1-01 安装并配置 AI 编码工具 | 3 | 1 | ✅ 12-16 | Cursor 3.34.8（`F:\Cursor`）；`Hello.cs` 用 AI 改代码看 diff；截图 `进度/截图/` |
| W1-02 建 Git 仓库与 Unity 工程 | 3 | 1 | ✅ 12-17 | Unity 2022.3.17f1c1 2D 工程 `F:\Projects\unity-ai-editor-assistant`；`.gitignore`；首次提交 `ea40627`（29 文件） |
| W1-03 起草项目约定 AGENTS.md v0.1 | 3 | 1 | ✅ 12-17 | 仓库 `AGENTS.md` v0.1（环境 / 命名 / 目录 / 7 条红线 / 验收 / 协作），提交 `f4d43a2` |
| W1-04 练习 Prompt 四要素 | 3 | 1 | ✅ 12-17 | `docs/practice/W1-04-prompts.md`、`W1-04-compare.md`、`W1-04-review-sample.cs`，提交 `2495882` |
| W1-05 申请 LLM API Key 并跑通请求 | 3 | 1 | ✅ 12-19 | Key 存 `UserSettings/ai-assistant.local.json`（已 gitignore）；`w1-05-ask.sh` / `.ps1` / `W1-05-api-test.md`，提交 `e8c296b`；返回 usage 5/11/16 |
| W1-06 建立每日节奏与周复盘模板 | 3 | 1 | ✅ 12-19 | 每日 20:00 提醒；`模板/每日节奏卡.md`；`docs/weekly/_template.md` + `week1.md`（本篇），提交 `d738d6f` |

- **合计：计划 18h / 实际 6h**（偏差 −12h，实际为计划的 33%）。原因：任务难度低于预估，建仓库 / Git / 文档有既有经验；「3h/任务」按上限看，省下的时间留给 W2 加码。
- **开工天数：4 / 7**（目标 ≥ 5，差 1 天）：12-16、12-17、12-19 学习 + 12-20 周日复盘；**12-18 空缺**。
- **本周提交**：`ea40627` → `f4d43a2` → `2495882` → `27a8a3d` → `e8c296b` → `d738d6f`（6 次，均已推送 origin/main）。

## 3. 最大收获（能讲给别人听）

1. **上下文工程比 prompt 技巧更底层**：模型不会读心，把约定写进 `AGENTS.md` 就是给 AI 长期记忆；W1-04 也验证了四要素出 JSON 便于检查，但仍要抽查（B 版行号整体 −5、漏 2 点）。
2. **LLM 调用剥开就是 HTTP + JSON**：`POST /chat/completions`，body 是 `model / messages / stream`，取 `choices[0].message.content`，按 `usage` 的 token 计费；Key 只从被 gitignore 的本地配置读。
3. **实测优先于想当然**：本机 `python` 是商店占位符、普通终端没有 `bash`、PowerShell 里 `curl` 是别名、`git push` 走代理会 schannel 握手失败——排障先验证环境。

## 4. 卡点与解决

| 卡点 | 怎么解决的 / 还没解决 | 以后怎么避免 |
|---|---|---|
| 命令行启动 Cursor 被环境拦截（12-16） | 改为手动打开，不影响验收 | 被拦截的操作不硬刚，记录一句即可 |
| Unity 启动崩溃 0xC0000135、Hub 报 `ERROR.PROJECT.PATH_NOT_FOUND`（12-17） | 解析依赖表发现缺 `VCRUNTIME140_1.dll` → 管理员装 VC_redist 后恢复 | 启动崩溃先看退出码 + 依赖，别只看 Hub 的笼统报错 |
| Git 凭据浏览器回调卡住（12-17） | `git-credential-manager github login --device` 设备码授权成功 | 浏览器回调不顺时改用设备码 |
| `git push` 走代理报 `schannel: failed to receive handshake`（12-19） | 加 `-c "http.https://github.com.proxy="` 直推成功 | 备用命令已写进状态卡 |
| W1-05 首次执行失败：python 占位符、普通终端无 bash；ps1 又遇 TLS / 系统代理（12-19） | 脚本去 Python 依赖 + 新增 ps1（显式 TLS1.2、绕系统代理），实测跑通 | 写脚本前先实测本机运行时；给 Windows 原生版 |
| **12-18 未开工**（唯一没达标的验收项） | 未补，如实记录 | 20:00 提醒已建；没空也花 10 分钟看一眼状态卡，保住连续性 |

## 5. 下周调整（最多 3 条，可执行）

- [ ] **20:00 提醒响后 10 分钟内开工**：先看 `进度/当前状态.md` + 当周当前任务，再对 AI 说「开工」；只有 30 分钟也算开工。
- [ ] **第 2 周固定套路**：先用 curl / ps1 验证（URL、模型名、请求体）→ 原样搬进 C# `HttpClient` → 小步 commit → 对照验收。
- [ ] **卡住 30 分钟就止损**：报错原文写进状态卡「遗留问题」或日志，再问 AI。

## 6. 需要 AI / 计划调整的事项

- **计划不用改**：6 个任务的 3h 仍按上限看；若第 2 周实际仍远低于计划，再把省下的时间投到加码（每个任务补 1 个 EditMode 测试或一篇小记）。
- **W2 写 C# 前的可选准备**（不阻塞）：① Unity → Preferences → External Tools → External Script Editor 选 `F:\Cursor\Cursor.exe`，生成 `.sln/.csproj`；② Cursor 装 C# 语言服务扩展（市场搜不到微软系扩展时从 VS Code 市场下 `.vsix` 再 Install from VSIX）；③ 可选给仓库加 `.cursorignore` 排除 `Library/Temp/Logs`。
- **遗留问题**：无（状态卡「⏳ 遗留问题」为空）。

## 7. 验收对照（W1-06）

- [x] 定时提醒建好——WorkBuddy 每日 20:00（含周末），首次触发 12-20 20:00
- [ ] 本周 5 天以上按计划开工——实际 4 天（16 / 17 / 19 / 20），差 1 天（12-18 空缺）
- [x] week1.md 写了 3 行——见第 0 节
