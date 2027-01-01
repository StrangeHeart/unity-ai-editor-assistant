# README 截图（W6-03）

> 本目录存放仓库 [`README.md`](../../README.md) 引用的 **Unity 实机截图**（Unity 2022.3.17f1c1 / Windows，由九思截取）。

## 通用要求

- 格式 **PNG**；整屏截图 1920×1030（GitHub 会自适应缩放）或只截窗口 / 对话框均可；单张建议 ≤ 500 KB。
- **脱敏**：不出现 API Key、`%APPDATA%` 配置文件内容、Clash / 浏览器 / 聊天窗口等无关画面；设置页里的 API Key 输入框必须为空。
- 截图前确认 Console **0 error / 0 warning**，窗口顶部状态条为「就绪」。
- 建议先把 AI 助手窗口拉宽到约 520–560 px（最小 440×640），保证文字清晰。

### 当前入库截图（2027-01-01，九思实机截取）

| 文件 | 尺寸 | 大小 | 画面 |
|---|---|---|---|
| `01-main-window.png` | 1920×1030 | 约 262 KB | 整屏：AI 窗口（`BadExample.cs` 审查 4 条问题卡片 + 底部请求用量），顶部状态条与参数摘要可见 |
| `02-tool-confirm.png` | 454×209 | 约 9 KB | 仅「确认执行 AI 操作」对话框特写（`rename_objects` + 参数 JSON + 撤销提示 + 执行 / 取消） |
| `03-tool-summary.png` | 1920×1029 | 约 381 KB | 整屏：Unity 编辑器 + AI 窗口（两次 `set_property` 的 ✓ 结果与「AI 操作完成：共 3 轮模型请求，执行 3 个工具调用（可 Ctrl+Z 撤销）」）+ Hierarchy（`Prop_Cube` / `Prop_Cube (1)`）+ Inspector Static 勾选 |
| `04-generate-script.png` | 1920×1030 | 约 228 KB | 整屏：AI 窗口「脚本生成」区（`BatchAddPrefixTool`、五项检查 ✓、代码预览、保存 / 复制按钮、底部用量） |

> 以上 4 张即当前 `README.md` 引用的实机截图（截图时原文件名 `01.png` ~ `04.png`，已按本目录约定改为固定文件名）；换图时同名覆盖即可。

## 文件清单

| 文件名 | 画面 | README 位置 |
|---|---|---|
| `01-main-window.png` | 主窗口：顶部状态条 +「审查结果（W4-03）」卡片（高 / 中 / 低，带「定位」「复制」「导出报告 (.md)」）+ 底部「请求用量与费用估算」 | 「界面截图」主图 |
| `02-tool-confirm.png` | 「确认执行 AI 操作」确认框：工具名 + 参数 +「执行后会修改当前场景，可用 Ctrl+Z 撤销」/ 按钮「执行」「取消」 | 「界面截图」第 ② 张 |
| `03-tool-summary.png` | 确认执行后：Hierarchy 名字 / Static 变化 + 输出区两次 `set_property` 的 ✓ 执行结果与「AI 操作完成：共 3 轮模型请求，执行 3 个工具调用（可 Ctrl+Z 撤销）」+ 底部状态行 | 「界面截图」第 ③ 张 |
| `04-generate-script.png` | 「脚本生成（W5-01 生成 / W5-02 保存）」区：类名 / 保存路径 / 五项检查 ✓ / 完整代码预览 /「复制脚本」「保存到 Assets/Editor/Generated」 | 「界面截图」第 ④ 张 |

可选补充（不强制、README 暂未引用）：`05-settings-request-params.png`——菜单 `Window/AI 助手设置` 的「请求参数（存 EditorPrefs，应用后下一次请求立即生效）」区。

## 每张怎么截

### 01-main-window.png

1. 在 Project 窗口选中 `Assets/Scripts/Test/BadExample.cs`（或任一 `.cs`）。
2. 打开 `Window/AI 助手`，点「审查选中脚本」，等「审查结果（W4-03）」区出现 4 条问题卡片。
3. 截 AI 助手窗口本体：顶部标题 + 状态条（就绪 + 参数摘要）+ 审查结果区 + 底部「请求用量与费用估算」（应有最近一次请求的摘要）。

### 02-tool-confirm.png

1. 场景里留 `Cube`、`Cube (1)`、`Sphere` 三个物体（清掉旧的测试物体）。
2. 输入框输入「给所有 Cube 加 Prop_ 前缀并标记 static」，点「执行 AI 操作」。
3. 等弹出标题「确认执行 AI 操作」的对话框（列出 `rename_objects` 与参数 JSON），**先截图**（对话框 + 背后窗口的工具调用区 / 输出区），截完再点「执行」继续。

### 03-tool-summary.png

1. 接着上一张，依次点「执行」直到结束（`rename_objects` → `set_property` → 总结）。
2. 看到 Hierarchy 里 `Cube` → `Prop_Cube`、`Cube (1)` → `Prop_Cube (1)`（Static 勾选）、输出区 `[AI 总结]` 与状态行「AI 操作完成：…」。
3. 截 Unity 编辑器整窗（Hierarchy + Inspector Static + AI 窗口总结）或至少「Hierarchy + AI 窗口输出区与状态行」。
4. 截完多按几次 `Ctrl+Z` 把名字与 Static 还原。

### 04-generate-script.png

1. 输入「写一个批量给选中物体加前缀的编辑器工具」，点「生成脚本」。
2. 等「脚本生成（W5-01 生成 / W5-02 保存）」区显示类名、保存路径、五项 ✓、完整代码预览与按钮。
3. 滚动到该区域后截 AI 助手窗口（建议把窗口拉宽 / 拉高，保证检查清单与按钮都在画面里）。

## 替换 / 更新

截图更新时保持文件名不变、直接覆盖即可；`README.md` 按上述文件名引用，无需改动。
