using System;
using System.IO;
using System.Text;
using UnityEditor;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W4-03：审查问题列表的「定位脚本行 / 复制问题」逻辑。
    ///
    /// 背景：W4-02 把模型回复解析成 <see cref="CodeReviewResult"/>（含行号 / 严重度 / 问题 / 建议），
    /// W4-03 要把它们变成可操作的结果——点击条目直接跳到脚本对应行，或把问题复制到剪贴板。
    ///
    /// 设计要点：
    /// - 纯逻辑（<see cref="ResolveTarget"/> / <see cref="FormatLocation"/> / <see cref="FormatSeverityTag"/> /
    ///   <see cref="FormatIssueCardText"/> / <see cref="FormatIssueClipboardText"/> / 各 Format*Log / <see cref="FormatLocateStatus"/>）
    ///   不依赖 Unity API，可直接 EditMode 单测；
    /// - 行号容错：解析器（W4-02）会保留超出脚本总行数的条目，这里统一钳制到 [1, 总行数]，
    ///   返回 <see cref="LineTarget"/> 让调用方知道「是否被钳制 / 原行号是否越界」，UI 与日志据此提示；
    /// - 打开脚本用公开 API <see cref="AssetDatabase.OpenAsset(UnityEngine.Object, int)"/>：
    ///   它按 Unity 的 External Tools 脚本编辑器设置打开资源并跳转到指定行（1 起）；
    ///   不用 UnityEditorInternal 的内部接口，避免版本升级失效；
    /// - 打开失败（脚本被删 / 改名 / 外部编辑器未配置）不抛异常，返回 false + 中文原因，
    ///   窗口层把「路径:行号」写入剪贴板兜底，仍可手动跳转。
    /// </summary>
    public static class ReviewIssueLocator
    {
        /// <summary>脚本行号从 1 开始（与 <see cref="ScriptReviewInput"/> 的带行号文本一致）。</summary>
        public const int FirstLine = 1;

        /// <summary>
        /// 一次定位解析后的目标行信息（纯数据，便于单测与日志拼装）。
        /// </summary>
        public readonly struct LineTarget
        {
            /// <summary>请求定位的原始行号（来自问题条目）。</summary>
            public readonly int RequestedLine;

            /// <summary>实际跳转的行号（1 起；脚本为 0 行时为 0，表示无法定位）。</summary>
            public readonly int TargetLine;

            /// <summary>脚本总行数（用于提示越界范围）。</summary>
            public readonly int ScriptLineCount;

            /// <summary>目标行号是否被钳制（请求行号不在 [1, 总行数] 内）。</summary>
            public readonly bool Clamped;

            /// <summary>请求行号是否超出脚本有效范围（小于 1 或大于总行数）。</summary>
            public readonly bool OutOfRange;

            public LineTarget(int requestedLine, int targetLine, int scriptLineCount, bool clamped, bool outOfRange)
            {
                RequestedLine = requestedLine;
                TargetLine = targetLine;
                ScriptLineCount = scriptLineCount;
                Clamped = clamped;
                OutOfRange = outOfRange;
            }

            /// <summary>是否存在可跳转的目标行（脚本为空时无法定位）。</summary>
            public bool CanLocate
            {
                get { return TargetLine >= FirstLine; }
            }
        }

        /// <summary>
        /// 计算定位目标行：
        /// - 行号在 [1, lineCount] 内：原样返回；
        /// - 行号大于 lineCount（模型写大了）：钳制到最后一行的 lineCount；
        /// - 行号小于 1（防御性处理，解析器已丢弃）：钳制到第 1 行；
        /// - 脚本 0 行：返回 TargetLine = 0（<see cref="LineTarget.CanLocate"/> 为 false），不抛异常。
        /// </summary>
        public static LineTarget ResolveTarget(int requestedLine, int lineCount)
        {
            int safeLineCount = lineCount < 0 ? 0 : lineCount;
            if (safeLineCount == 0)
            {
                return new LineTarget(requestedLine, 0, 0, false, true);
            }

            if (requestedLine < FirstLine)
            {
                return new LineTarget(requestedLine, FirstLine, safeLineCount, true, true);
            }

            if (requestedLine > safeLineCount)
            {
                return new LineTarget(requestedLine, safeLineCount, safeLineCount, true, true);
            }

            return new LineTarget(requestedLine, requestedLine, safeLineCount, false, false);
        }

        /// <summary>位置文本：`Assets/Scripts/Test/BadExample.cs:9`（行号无效时只返回路径）。</summary>
        public static string FormatLocation(string assetPath, int line)
        {
            string path = assetPath ?? string.Empty;
            return line >= FirstLine ? $"{path}:{line}" : path;
        }

        /// <summary>
        /// 严重度标记：`【高】` / `【中】` / `【低】`；无法识别的 severity 保留原文 `【…】`，空白为 `【未分级】`。
        /// </summary>
        public static string FormatSeverityTag(string severity)
        {
            string normalized = ReviewSeverity.Normalize(severity);
            if (string.IsNullOrEmpty(normalized))
            {
                return "【未分级】";
            }

            return $"【{normalized}】";
        }

        /// <summary>
        /// 列表里每个问题卡片的文本（显示在可点击按钮上），三行结构：
        /// `【高】第 9 行`（越界时追加 `（超出脚本范围，共 33 行）`）
        /// `问题：{issue}`
        /// `建议：{suggestion}`
        /// 不用富文本标签：模型输出的代码片段（如 List&lt;Vector3&gt;）里的尖括号在 richText 样式下可能被当标签解析，
        /// 纯文本最稳，严重度靠行首 `【高 / 中 / 低】` 与排序区分。
        /// </summary>
        public static string FormatIssueCardText(ReviewIssue issue, int scriptLineCount)
        {
            if (issue == null)
            {
                return string.Empty;
            }

            StringBuilder builder = new StringBuilder();
            builder.Append(FormatSeverityTag(issue.Severity))
                .Append("第 ").Append(issue.Line).Append(" 行");
            if (scriptLineCount > 0 && issue.Line > scriptLineCount)
            {
                builder.Append("（超出脚本范围，共 ").Append(scriptLineCount).Append(" 行）");
            }

            builder.Append('\n').Append("问题：").Append(issue.Issue);
            builder.Append('\n').Append("建议：").Append(issue.Suggestion);
            return builder.ToString();
        }

        /// <summary>
        /// 复制到剪贴板的问题文本（路径:行号 + 严重度 + 问题 + 建议），方便贴进笔记 / issue：
        /// ```text
        /// Assets/Scripts/Test/BadExample.cs:9 【高】
        /// 问题：…
        /// 建议：…
        /// ```
        /// </summary>
        public static string FormatIssueClipboardText(string assetPath, ReviewIssue issue)
        {
            if (issue == null)
            {
                return string.Empty;
            }

            return $"{FormatLocation(assetPath, issue.Line)} {FormatSeverityTag(issue.Severity)}\n" +
                   $"问题：{issue.Issue}\n" +
                   $"建议：{issue.Suggestion}";
        }

        /// <summary>复制问题的 Console 验收日志（纯逻辑，便于单测）。</summary>
        public static string FormatCopyIssueLog(string assetPath, ReviewIssue issue)
        {
            if (issue == null)
            {
                return "[AI 助手] 复制问题失败：没有问题内容。";
            }

            string clipboardText = FormatIssueClipboardText(assetPath, issue);
            return $"[AI 助手] 已复制问题到剪贴板：{FormatLocation(assetPath, issue.Line)} {FormatSeverityTag(issue.Severity)}" +
                   $"（{clipboardText.Length} 字符）。";
        }

        /// <summary>
        /// 定位成功后的窗口状态提示（显示在问题列表下方）：
        /// - 正常：`已定位：BadExample.cs 第 9 行（已调用 AssetDatabase.OpenAsset 在外部脚本编辑器打开）。`
        /// - 越界钳制：`已定位：BadExample.cs 第 33 行（请求第 44 行超出脚本总行数 33，已改为最后一行）。`
        /// - 无法定位：`无法定位：脚本总行数为 0。`
        /// </summary>
        public static string FormatLocateStatus(string assetPath, LineTarget target)
        {
            if (!target.CanLocate)
            {
                return "无法定位：脚本总行数为 0。";
            }

            string fileName = string.IsNullOrEmpty(assetPath) ? "脚本" : Path.GetFileName(assetPath);
            if (!target.Clamped)
            {
                return $"已定位：{fileName} 第 {target.TargetLine} 行（已调用 AssetDatabase.OpenAsset 在外部脚本编辑器打开）。";
            }

            string note = target.RequestedLine > target.ScriptLineCount
                ? $"请求第 {target.RequestedLine} 行超出脚本总行数 {target.ScriptLineCount}，已改为最后一行"
                : $"请求第 {target.RequestedLine} 行无效，最小为 1，已改为第 1 行";
            return $"已定位：{fileName} 第 {target.TargetLine} 行（{note}）。";
        }

        /// <summary>
        /// 定位的 Console 验收日志：
        /// - 正常：`[AI 助手] 已定位问题：Assets/…/BadExample.cs:9（第 9 行），已调用 AssetDatabase.OpenAsset 在外部脚本编辑器打开。`
        /// - 越界：`[AI 助手] 已定位问题：请求第 44 行超出脚本总行数 33，已改为第 33 行（Assets/…/BadExample.cs:33），已调用 AssetDatabase.OpenAsset 在外部脚本编辑器打开。`
        /// - 无法定位：`[AI 助手] 定位问题失败：脚本总行数为 0，无法定位到第 9 行。`
        /// </summary>
        public static string FormatLocateLog(string assetPath, LineTarget target)
        {
            if (!target.CanLocate)
            {
                return $"[AI 助手] 定位问题失败：脚本总行数为 0，无法定位到第 {target.RequestedLine} 行。";
            }

            if (!target.Clamped)
            {
                return $"[AI 助手] 已定位问题：{FormatLocation(assetPath, target.TargetLine)}（第 {target.TargetLine} 行），" +
                       "已调用 AssetDatabase.OpenAsset 在外部脚本编辑器打开。";
            }

            string note = target.RequestedLine > target.ScriptLineCount
                ? $"请求第 {target.RequestedLine} 行超出脚本总行数 {target.ScriptLineCount}，已改为第 {target.TargetLine} 行"
                : $"请求第 {target.RequestedLine} 行无效，最小为 1，已改为第 {target.TargetLine} 行";
            return $"[AI 助手] 已定位问题：{note}（{FormatLocation(assetPath, target.TargetLine)}），" +
                   "已调用 AssetDatabase.OpenAsset 在外部脚本编辑器打开。";
        }

        /// <summary>
        /// 定位失败时的 Console 日志（调用方已把位置复制到剪贴板兜底）。
        /// `[AI 助手] 定位问题失败：{原因}（Assets/…/BadExample.cs:12）；已把位置复制到剪贴板，可手动跳转。`
        /// </summary>
        public static string FormatLocateFailedLog(string assetPath, int line, string error)
        {
            string reason = string.IsNullOrEmpty(error) ? "未知原因" : error;
            return $"[AI 助手] 定位问题失败：{reason}（{FormatLocation(assetPath, line)}）；已把位置复制到剪贴板，可手动跳转。";
        }

        /// <summary>
        /// 打开脚本并定位到指定行（W4-03 的唯一 Unity API 依赖点）：
        /// 1. 先用 <see cref="ResolveTarget"/> 钳制行号（越界不直接报错，改为定位到最后一行）；
        /// 2. <see cref="AssetDatabase.LoadAssetAtPath{T}"/> 取 <see cref="MonoScript"/>（找不到说明脚本已删除 / 改名）；
        /// 3. <see cref="AssetDatabase.OpenAsset(UnityEngine.Object, int)"/> 打开外部脚本编辑器并跳到目标行（1 起）。
        /// 失败时返回 false 并给出中文原因（不抛异常），由调用方决定兜底方式。
        /// 注意：目标行号是「脚本原文行号」，与 <see cref="ScriptReviewInput.ReviewInput.NumberedContent"/> 左侧的 N 一致。
        /// </summary>
        public static bool TryOpenAtLine(
            string assetPath,
            int requestedLine,
            int lineCount,
            out LineTarget target,
            out string error)
        {
            target = ResolveTarget(requestedLine, lineCount);
            error = string.Empty;

            if (string.IsNullOrEmpty(assetPath))
            {
                error = "脚本路径为空";
                return false;
            }

            if (!target.CanLocate)
            {
                error = "脚本总行数为 0，无法定位";
                return false;
            }

            try
            {
                MonoScript script = AssetDatabase.LoadAssetAtPath<MonoScript>(assetPath);
                if (script == null)
                {
                    error = "找不到脚本资源（可能已删除、移动或改名）";
                    return false;
                }

                // AssetDatabase.OpenAsset(assetObject, lineNumber)：lineNumber 1 起，按 External Tools 设置的脚本编辑器打开。
                if (!AssetDatabase.OpenAsset(script, target.TargetLine))
                {
                    error = "编辑器未能打开脚本（请检查 Preferences > External Tools 的脚本编辑器设置）";
                    return false;
                }
            }
            catch (Exception ex)
            {
                // 外部编辑器启动失败等异常统一转成中文原因，不让 UI 回调因未捕获异常中断。
                error = $"打开脚本时发生异常：{ex.Message}";
                return false;
            }

            return true;
        }
    }
}
