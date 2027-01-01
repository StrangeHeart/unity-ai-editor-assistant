# W6-05 · 录演示视频 + GitHub Release — 实现记录

> 日期：2027-01-01 ｜ 任务：W6-05（录 2–3 分钟演示 + 打 tag v1.0 写 GitHub Release Notes） ｜ 结果：**GitHub Release v1.0 已发布、仓库已转公开、MIT 许可证**；**演示视频按九思决定暂不录**（不阻塞验收）
> 交付：`LICENSE`、`docs/release/v1.0.md`、tag `v1.0`（发布材料提交 `b675f0e`）、GitHub Release <https://github.com/StrangeHeart/unity-ai-editor-assistant/releases/tag/v1.0>、本记录
> 边界：**无代码改动**，测试仍为 556（未重跑）

## 1. 要解决什么

W6-05 原计划包含两件事：录 2–3 分钟演示视频（打开窗口 → 审查脚本 → 生成脚本 → Tool Calling 改场景），以及打 tag `v1.0`、写 Release Notes 并发布 GitHub Release。演示视频在 2026-12-31（W5-06）已决定暂时跳过，W6-05 开工时九思再次确认「演示视频先不录」；本次把重点放在 Release、许可证与仓库公开，让 v1.0 成为可访问、可引用、可复用的公开作品。

## 2. 发布前检查（转公开前）

- **密钥**：`git grep -nE "sk-[A-Za-z0-9]{10,}"` → 0 命中；仓库内无真实 API Key、无 `apiKey` 字面量赋值、无真实邮箱。
- **本机路径**：`C:/Users`、`MSI-NB` 等个人路径 → 0 命中（文档中只出现 `%APPDATA%` 一类通用路径）。
- **运行产物与二进制**：`git ls-files` 共 207 个文件（发布材料提交前）；入库二进制仅 `docs/images/` 4 张截图（单张 ≤ 381 KB）；`Logs/`、`review-report*.md`、`Assets/Editor/Generated/` 均在 `.gitignore` 未入库；工作区仅 `Assets/Scenes/SampleScene.unity` 本地改动（不提交）。
- **文档卫生**：清理 `docs/ARCHITECTURE.md`（2 处）与 `docs/practice/W4-02-review-prompt-notes.md`（1 处）残留的转义反引号（`\``），避免公开后阅读出现杂字符。

## 3. 新增与修改的文件

| 文件 | 内容 |
|---|---|
| `LICENSE` | MIT License（`Copyright (c) 2027 StrangeHeart`），九思确认选 MIT |
| `docs/release/v1.0.md` | GitHub Release 正文源稿（4,226 字符）：能做什么 / 四道闸门 / 4 个可复现数字 / 三步上手 / 第 6 周里程碑 / 已知限制 / 文档；链接全部用 GitHub 绝对地址（`blob/v1.0/...` 与 `raw.githubusercontent.com/.../v1.0/...` 两张实机图），Release 页与仓库内都能正常渲染 |
| `docs/practice/W6-05-release-notes.md` | 本记录 |
| `README.md` | 版本行改为 `v1.0（2027-01-01）` · `MIT`；新增「发布版本」小节（Release 链接 + 源稿 + 公开仓库 + 视频说明）；Roadmap W6-05 ✅；文档导航加 `docs/release/v1.0.md`；目录结构加发布说明与 `LICENSE`；新增「许可证」节；学习进度 5/6 |
| `AGENTS.md` | 升 **v1.5**：目录树加 `docs/release/` 与 `LICENSE`；验收项新增「发版 / 改发布材料」；已知坑新增「发版与 Release」；变更记录追加 |
| `docs/demo/README.md` | 状态行补「W6-05 复核仍不录」 |
| `docs/ARCHITECTURE.md` | 头部 / §2 能力条 / §3 目录树 / §4 统计 / §4.1 第 6 周 / §4.9 时间线与 W6-05 阶段小结 / §10.1 |

## 4. 发布过程

1. **发布材料提交** `b675f0e`：`docs(release): 新增 MIT 许可证与 v1.0 Release Notes 发布材料（W6-05）`，7 个文件 +132 / −21；推送 `main`（`220df76..b675f0e`）。
2. **打 tag**：annotated tag `v1.0`（tag 对象 `8aa78ce`，指向 `b675f0e`），消息「v1.0 — Unity 编辑器 AI 助手（首个公开版本）」，推送 tag。
3. **九思确认后执行对外操作**（先用选项卡确认「转公开并发布 Release」「MIT」）：
   - 用本机已登录的 GitHub 凭据（`git credential fill`，不落盘、不打印）调用 GitHub REST API；
   - `PATCH /repos/StrangeHeart/unity-ai-editor-assistant` `{"private": false}` → `private: false`、`visibility: public`；
   - `POST /repos/.../releases`：`tag_name: v1.0`、`name: v1.0 — Unity 编辑器 AI 助手`、`body` 取 `docs/release/v1.0.md` 原文、`draft: false`、`prerelease: false`、`make_latest: true`；
   - 结果：Release id `506495973`，`published_at: 2027-01-01T13:20:59Z`（北京时间 21:20:59）。

## 5. 验证结果

- **Release 回读**（公开 API）：`tag_name: v1.0`、`name: v1.0 — Unity 编辑器 AI 助手`、`draft: false`、`prerelease: false`；`body` 与 `docs/release/v1.0.md` 逐字符一致（4,226 / 4,226）；正文含 2 张 `raw.githubusercontent.com/.../v1.0/...` 图片；`assets: []` 属正常（未上传二进制附件，源码 zip / tar.gz 由 GitHub 自动提供）。
- **未登录访问**（不带 token，`--noproxy`）均返回 HTTP 200：仓库首页、`/releases`、`/releases/tag/v1.0`、`/blob/v1.0/LICENSE`、`raw` 的 `README.md` / `docs/release/v1.0.md` / `docs/images/01-main-window.png`（raw 的 release 文档首次超时，重试第 1 次 200）。
- **页面渲染**：抓取 Release 页面确认标题、正文、图片、文档链接与 MIT 链接正常；下载区有 Source code (zip / tar.gz)。
- **远端引用**：`git ls-remote origin` → `refs/heads/main = b675f0e8cb605e15231a7697d9668d331efd2785`、`refs/tags/v1.0 = 8aa78ce168723e1ab66c4bbf8ee7cabc480314e7`。
- **测试**：无代码改动，仍为 **556 个**（未重跑）。
- **回填**：README 增加 Release 链接、ARCHITECTURE 统计与 §4.9 / §10.1 更新放在回填提交（本记录随该提交入库）。

## 6. 卡点与决策

- **演示视频不录**：验收「2–3 分钟视频链接」记为**暂缓**（九思决定），不阻塞 v1.0；`docs/demo/README.md` 的 3 句旁白、分镜与录制清单保留，需要时按清单补录；补录后把链接补进 README / Release Notes，**不移动已发布的 tag `v1.0`**。
- **转公开是不可逆的对外操作**：按之前约定先由九思明确选择「转公开并发布 Release」与「MIT」后才执行；转公开前先做密钥 / 本机路径 / 大文件扫描。
- **许可证**：MIT（宽松、对求职作品最省心）；版权人用 GitHub 提交身份 `StrangeHeart`，年份 2027。
- **Release 正文用绝对链接**：GitHub Release 页按发布页 URL 渲染，仓库相对路径会失效；图片用 `raw.githubusercontent.com/.../v1.0/...` 固定到 tag，保证正文与 v1.0 源码一致。
- **tag 打在发布材料提交上**：先推 `main` 再推 tag；后续回填提交不改 tag 指向，Release 仍指向 `b675f0e`。
- **环境**：GitHub API 用 `curl --noproxy '*'` 直连；git push 沿用 12-31 的 `http.curloptResolve=github.com:443:20.205.243.166` + `http.version=HTTP/1.1` 配置，`220df76..b675f0e` 与 tag 一次推送成功。

## 7. 下一步

- **W6-06 第 6 周复盘**：`docs/weekly/week6.md`（发布数据：掘金文章阅读 / 仓库 star；反馈；第 7 周是否做 NPC Demo 或备选方案）。
- 可选：演示视频按 `docs/demo/README.md` 补录；技术文章同步知乎 / 公众号（按 `docs/articles/w6-04-publish-guide.md` 同稿发布）；关注 Release 后的 issues / star。
