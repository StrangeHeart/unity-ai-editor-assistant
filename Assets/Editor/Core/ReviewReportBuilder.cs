using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W4-05：把结构化审查结果（<see cref="CodeReviewResult"/>）导出为可追溯的 Markdown 报告
    /// （`review-report.md`）与可粘贴的问题清单。
    ///
    /// 背景：W4-02 解析出结构化问题、W4-03 做成可点击列表并支持单条复制，但审查结论还需要一份
    /// 能归档 / 分享 / 进作品集的文档——即「问题清单 + 修复前后对比建议」。
    ///
    /// 设计要点：
    /// - 全部是纯函数（不碰 Unity API、不写文件），生成内容可离线单测；写文件由
    ///   <see cref="ReviewReportWriter.TryExport"/> 负责，窗口只负责提供项目根目录、时间戳与剪贴板；
    /// - 顺序与窗口列表一致：<see cref="CodeReviewResult.GetSortedIssues"/>（高 → 中 → 低、同行号升序）；
    /// - 「修复前」直接从 <see cref="ScriptReviewInput.ReviewInput.Content"/> 提取问题所在行原文（不调用模型，
    ///   不会编造代码）；行号越界 / 空行 / 缺少原文时明确写明原因，不输出假代码；
    /// - 「修复后」是模型给出的文字建议方向（审查 Schema 只有 suggestion 文本，没有改后代码），
    ///   报告概览与每节都如实标注「建议方向，不是可直接套用的完整改写」，避免误导；
    /// - 表格单元格中的 `|` 与换行做转义 / 折平，保证 Markdown 表格不破版；
    /// - 无结果 / 解析降级 / 0 条问题时 <see cref="BuildReport"/> 与 <see cref="BuildIssueList"/> 返回空字符串，
    ///   由调用方禁用或跳过导出，不生成空报告。
    /// </summary>
    public static class ReviewReportBuilder
    {
        /// <summary>每次导出同时刷新的固定文件名（项目根目录下，代表最新一份报告）。</summary>
        public const string LatestFileName = "review-report.md";

        /// <summary>带时间戳报告的文件名前缀（`review-report-yyyyMMdd-HHmmss.md`）。</summary>
        public const string TimestampedPrefix = "review-report-";

        /// <summary>时间戳文件名格式（本地时间，无空格便于双击 / 排序）。</summary>
        public const string TimestampFormat = "yyyyMMdd-HHmmss";

        /// <summary>报告标题前缀（后面接脚本文件名）。</summary>
        public const string ReportTitlePrefix = "# 代码审查报告：";

        /// <summary>脚本信息缺失时统一使用的占位名。</summary>
        public const string UnknownScriptName = "（未知脚本）";

        private const string GeneratedTimeFormat = "yyyy-MM-dd HH:mm:ss";

        /// <summary>
        /// 生成带时间戳的报告文件名：`review-report-20261229-174530.md`（本地时间、固定宽度、可直接排序）。
        /// </summary>
        public static string BuildTimestampedFileName(DateTime timestamp)
        {
            return TimestampedPrefix + timestamp.ToString(TimestampFormat, CultureInfo.InvariantCulture) + ".md";
        }

        /// <summary>
        /// 问题计数摘要：`共 4 条问题（高 1 / 中 2 / 低 1）`；存在无法归一的 severity 时追加 ` / 未识别严重度 U`。
        /// 与窗口审查结果日志的统计口径一致。
        /// </summary>
        public static string FormatCountsSummary(CodeReviewResult result)
        {
            if (result == null)
            {
                return "未解析";
            }

            StringBuilder builder = new StringBuilder();
            builder.Append("共 ").Append(result.Count).Append(" 条问题（")
                .Append("高 ").Append(result.HighCount)
                .Append(" / 中 ").Append(result.MediumCount)
                .Append(" / 低 ").Append(result.LowCount);
            if (result.UnknownSeverityCount > 0)
            {
                builder.Append(" / 未识别严重度 ").Append(result.UnknownSeverityCount);
            }

            builder.Append('）');
            return builder.ToString();
        }

        /// <summary>
        /// 生成完整审查报告（Markdown）：
        /// 标题 + 元信息行 + 概览 + 问题清单表 + 逐条「修复前后对比」。
        /// 无结果 / 解析降级 / 0 条问题返回空字符串（没有可导出的内容）。
        /// </summary>
        public static string BuildReport(
            CodeReviewResult result,
            ScriptReviewInput.ReviewInput input,
            DateTime generatedAt,
            string model = null)
        {
            if (!HasExportableIssues(result))
            {
                return string.Empty;
            }

            List<ReviewIssue> issues = result.GetSortedIssues();
            string fileName = ResolveFileName(input);
            string assetPath = ResolveAssetPath(input);
            StringBuilder builder = new StringBuilder();

            // 标题与元信息行（生成时间 / 脚本 / 行数 / 模型；模型未知时省略模型段）。
            builder.Append(ReportTitlePrefix).Append(fileName).Append("\n\n");
            List<string> meta = new List<string>();
            meta.Add("生成时间：" + generatedAt.ToString(GeneratedTimeFormat, CultureInfo.InvariantCulture));
            meta.Add("脚本：`" + assetPath + "`");
            if (input != null)
            {
                meta.Add(input.LineCount.ToString("N0", CultureInfo.InvariantCulture) + " 行");
            }

            if (!string.IsNullOrWhiteSpace(model))
            {
                meta.Add("模型：`" + model.Trim() + "`");
            }

            builder.Append("> ").Append(string.Join(" ｜ ", meta.ToArray())).Append("\n\n");

            // 概览：脚本 / 结果统计 / 排序 / 解析提示（仅异常时）/ 说明。
            builder.Append("## 概览\n\n");
            if (input != null)
            {
                builder.Append("- 脚本：`").Append(assetPath).Append("`（")
                    .Append(input.LineCount.ToString("N0", CultureInfo.InvariantCulture)).Append(" 行 / ")
                    .Append(input.CharCount.ToString("N0", CultureInfo.InvariantCulture)).Append(" 字符）\n");
            }

            builder.Append("- 审查结果：").Append(FormatCountsSummary(result)).Append('\n');
            builder.Append("- 排序：高 → 中 → 低，同行号升序\n");
            string parseNotes = FormatParseNotes(result);
            if (parseNotes.Length > 0)
            {
                builder.Append("- 解析提示：").Append(parseNotes).Append('\n');
            }

            builder.Append("- 说明：「修复前」取自脚本原文对应行；「修复后」是模型给出的建议方向（文字要点），" +
                           "不是可直接套用的完整改写，请人工核对后再改代码。\n\n");

            // 问题清单表：| # | 严重度 | 行号 | 问题 | 修复建议 |（单元格里的 | 与换行已处理）。
            builder.Append("## 问题清单\n\n");
            builder.Append("| # | 严重度 | 行号 | 问题 | 修复建议 |\n");
            builder.Append("|---|---|---|---|---|\n");
            for (int i = 0; i < issues.Count; i++)
            {
                ReviewIssue issue = issues[i];
                builder.Append("| ").Append(i + 1)
                    .Append(" | ").Append(EscapeTableCell(ReviewIssueLocator.FormatSeverityTag(issue.Severity)))
                    .Append(" | ").Append(issue.Line)
                    .Append(" | ").Append(EscapeTableCell(issue.Issue))
                    .Append(" | ").Append(EscapeTableCell(issue.Suggestion))
                    .Append(" |\n");
            }

            // 逐条修复前后对比。
            builder.Append("\n## 修复前后对比\n");
            for (int i = 0; i < issues.Count; i++)
            {
                AppendIssueComparison(builder, i + 1, issues[i], input, fileName);
            }

            return builder.ToString();
        }

        /// <summary>
        /// 生成紧凑的问题清单（适合贴进聊天 / 笔记 / 提交说明）：
        /// 标题行（文件名 + 统计）+ 每条两行（`问题：…` / `建议：…`），带 `路径:行号` 与 `【严重度】`。
        /// 无结果 / 解析降级 / 0 条问题返回空字符串。
        /// </summary>
        public static string BuildIssueList(CodeReviewResult result, ScriptReviewInput.ReviewInput input)
        {
            if (!HasExportableIssues(result))
            {
                return string.Empty;
            }

            List<ReviewIssue> issues = result.GetSortedIssues();
            string fileName = ResolveFileName(input);
            string assetPath = ResolveAssetPath(input);
            StringBuilder builder = new StringBuilder();
            builder.Append(fileName).Append(" 审查问题清单：").Append(FormatCountsSummary(result)).Append('\n');
            for (int i = 0; i < issues.Count; i++)
            {
                ReviewIssue issue = issues[i];
                builder.Append('\n')
                    .Append(i + 1).Append(". ").Append(ReviewIssueLocator.FormatSeverityTag(issue.Severity))
                    .Append(ReviewIssueLocator.FormatLocation(assetPath, issue.Line)).Append('\n')
                    .Append("   问题：").Append(NormalizeInline(issue.Issue)).Append('\n')
                    .Append("   建议：").Append(NormalizeInline(issue.Suggestion));
            }

            builder.Append('\n');
            return builder.ToString();
        }

        /// <summary>
        /// 导出成功后的窗口状态提示（显示在导出按钮下方）：
        /// `已导出：review-report-20261229-174530.md（同时更新 review-report.md）；共 4 条问题；1,234 字符。`
        /// </summary>
        public static string FormatExportStatus(string timestampedPath, string latestPath, int issueCount, int charCount)
        {
            string stampedName = GetFileNameOrPlaceholder(timestampedPath);
            string latestName = GetFileNameOrPlaceholder(latestPath);
            return $"已导出：{stampedName}（同时更新 {latestName}）；共 {issueCount} 条问题；" +
                   $"{charCount.ToString("N0", CultureInfo.InvariantCulture)} 字符。";
        }

        /// <summary>
        /// 导出成功的 Console 验收日志：
        /// `[AI 助手] 已导出审查报告：F:\...\review-report-20261229-174530.md（同时更新 F:\...\review-report.md）；共 4 条问题；1,234 字符。`
        /// </summary>
        public static string FormatExportLog(string timestampedPath, string latestPath, int issueCount, int charCount)
        {
            return $"[AI 助手] 已导出审查报告：{timestampedPath}（同时更新 {latestPath}）；" +
                   $"共 {issueCount} 条问题；{charCount.ToString("N0", CultureInfo.InvariantCulture)} 字符。";
        }

        /// <summary>导出失败的 Console 日志：`[AI 助手] 导出审查报告失败：{原因}。`</summary>
        public static string FormatExportFailedLog(string error)
        {
            string reason = string.IsNullOrEmpty(error) ? "未知原因" : error;
            return $"[AI 助手] 导出审查报告失败：{reason}。";
        }

        /// <summary>复制完整报告到剪贴板后的 Console 日志：`[AI 助手] 已复制审查报告到剪贴板：BadExample.cs，共 4 条问题（1,234 字符）。`</summary>
        public static string FormatCopyReportLog(string fileName, int issueCount, int charCount)
        {
            return $"[AI 助手] 已复制审查报告到剪贴板：{ResolveName(fileName)}，共 {issueCount} 条问题" +
                   $"（{charCount.ToString("N0", CultureInfo.InvariantCulture)} 字符）。";
        }

        /// <summary>复制问题清单到剪贴板后的 Console 日志：`[AI 助手] 已复制问题清单到剪贴板：BadExample.cs，共 4 条问题（N 字符）。`</summary>
        public static string FormatCopyIssueListLog(string fileName, int issueCount, int charCount)
        {
            return $"[AI 助手] 已复制问题清单到剪贴板：{ResolveName(fileName)}，共 {issueCount} 条问题" +
                   $"（{charCount.ToString("N0", CultureInfo.InvariantCulture)} 字符）。";
        }

        private static void AppendIssueComparison(
            StringBuilder builder,
            int index,
            ReviewIssue issue,
            ScriptReviewInput.ReviewInput input,
            string fileName)
        {
            string issueText = NormalizeInline(issue.Issue);
            string suggestionText = NormalizeInline(issue.Suggestion);
            builder.Append("\n### ").Append(index).Append(". ")
                .Append(ReviewIssueLocator.FormatSeverityTag(issue.Severity))
                .Append("第 ").Append(issue.Line).Append(" 行\n\n");
            builder.Append("- 位置：`").Append(ReviewIssueLocator.FormatLocation(ResolveAssetPath(input), issue.Line)).Append("`\n");
            builder.Append("- 问题：").Append(issueText).Append('\n');
            builder.Append("- 建议：").Append(suggestionText).Append("\n\n");

            AppendBeforeSnippet(builder, input, fileName, issue.Line);

            builder.Append("**修复后**（建议方向）：\n\n");
            builder.Append(suggestionText.Length > 0 ? suggestionText : "（模型未给出建议）").Append('\n');
        }

        /// <summary>
        /// 「修复前」小节：优先给出问题行的脚本原文（只读 <see cref="ScriptReviewInput.ReviewInput.Content"/>，
        /// 不改写、不补全）；越界 / 空行 / 缺少原文时写明原因，不输出伪造代码。
        /// </summary>
        private static void AppendBeforeSnippet(
            StringBuilder builder,
            ScriptReviewInput.ReviewInput input,
            string fileName,
            int line)
        {
            if (input == null || string.IsNullOrEmpty(input.Content))
            {
                builder.Append("**修复前**：缺少脚本原文，无法提取对应源码。\n\n");
                return;
            }

            if (line < ReviewIssueLocator.FirstLine || line > input.LineCount)
            {
                builder.Append("**修复前**：第 ").Append(line).Append(" 行超出脚本范围（脚本共 ")
                    .Append(input.LineCount).Append(" 行），无法提取对应源码。\n\n");
                return;
            }

            string sourceLine = TryGetSourceLine(input.Content, line);
            if (sourceLine == null || sourceLine.Trim().Length == 0)
            {
                builder.Append("**修复前**：第 ").Append(line).Append(" 行为空行，无对应源码。\n\n");
                return;
            }

            builder.Append("**修复前**（`").Append(fileName).Append("` 第 ").Append(line).Append(" 行）：\n\n");
            builder.Append("```csharp\n").Append(sourceLine.TrimEnd()).Append("\n```\n\n");
        }

        private static string TryGetSourceLine(string content, int line)
        {
            string[] lines = content.Split('\n');
            if (line < 1 || line > lines.Length)
            {
                return null;
            }

            return lines[line - 1];
        }

        private static bool HasExportableIssues(CodeReviewResult result)
        {
            return result != null && result.IsSuccess && result.Count > 0;
        }

        private static string ResolveFileName(ScriptReviewInput.ReviewInput input)
        {
            if (input == null || string.IsNullOrEmpty(input.FileName))
            {
                return UnknownScriptName;
            }

            return input.FileName;
        }

        private static string ResolveAssetPath(ScriptReviewInput.ReviewInput input)
        {
            if (input == null || string.IsNullOrEmpty(input.AssetPath))
            {
                return UnknownScriptName;
            }

            return input.AssetPath;
        }

        private static string ResolveName(string fileName)
        {
            return string.IsNullOrEmpty(fileName) ? UnknownScriptName : fileName;
        }

        /// <summary>把多行文本折成单行并去掉首尾空白（用于列表项 / 表格单元格 / 建议方向）。</summary>
        private static string NormalizeInline(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            return text.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Trim();
        }

        /// <summary>Markdown 表格单元格转义：折成单行并把 `|` 写成 `\|`，避免列错位。</summary>
        private static string EscapeTableCell(string text)
        {
            return NormalizeInline(text).Replace("|", "\\|");
        }

        private static string FormatParseNotes(CodeReviewResult result)
        {
            List<string> notes = new List<string>();
            if (result.InvalidItemCount > 0)
            {
                notes.Add("字段不全已跳过 " + result.InvalidItemCount + " 条");
            }

            if (result.LineOutOfRangeCount > 0)
            {
                notes.Add("行号超出范围 " + result.LineOutOfRangeCount + " 条（脚本共 " + result.MaxLine + " 行）");
            }

            return string.Join("；", notes.ToArray());
        }

        private static string GetFileNameOrPlaceholder(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return "（未知文件）";
            }

            // 手动切分（同时接受 / 与 \），避免 Path.GetFileName 在不同平台对另一种分隔符的处理差异。
            string normalized = path.Replace('\\', '/');
            int slash = normalized.LastIndexOf('/');
            return slash >= 0 && slash < normalized.Length - 1 ? normalized.Substring(slash + 1) : normalized;
        }
    }
}
