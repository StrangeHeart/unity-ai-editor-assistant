using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityAiAssistant.Editor.Core;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>
    /// W4-05：审查报告（Markdown）与紧凑问题清单的纯逻辑测试。
    /// 真实落盘（写项目根目录）与剪贴板写入分别由 ReviewReportWriterTests 与窗口手工验收覆盖。
    /// </summary>
    public class ReviewReportBuilderTests
    {
        private const string BadExamplePath = "Assets/Scripts/Test/BadExample.cs";
        private static readonly DateTime FixedTime = new DateTime(2026, 12, 29, 17, 45, 30);

        private static ScriptReviewInput.ReviewInput MakeInput()
        {
            string source =
                "using System.Collections.Generic;\n" +
                "\n" +
                "public class BadExample\n" +
                "{\n" +
                "    public float moveSpeed = 5f;\n" +
                "    void Update()\n" +
                "    {\n" +
                "        Vector3 p = _target.position;\n" +
                "    }\n" +
                "}\n";
            return ScriptReviewInput.Prepare(BadExamplePath, source);
        }

        private static CodeReviewResult MakeResult()
        {
            // 注意：CodeReviewResult.Success 不做 severity 归一（归一发生在 ReviewResultParser.Parse），
            // 直接构造时用已归一的「高 / 中 / 低」，否则计数会算进「未识别严重度」。
            List<ReviewIssue> issues = new List<ReviewIssue>
            {
                new ReviewIssue(8, ReviewSeverity.High, "空引用风险", "使用前判空"),
                new ReviewIssue(5, ReviewSeverity.Low, "公共字段命名", "改为私有字段"),
            };
            return CodeReviewResult.Success(issues, "raw", 0, 0, 10);
        }

        // ---- 文件名 ----

        [Test]
        public void BuildTimestampedFileName_FormatsPrefixAndTimestamp()
        {
            Assert.AreEqual(
                "review-report-20261229-174530.md",
                ReviewReportBuilder.BuildTimestampedFileName(FixedTime));
        }

        [Test]
        public void BuildTimestampedFileName_PadsSingleDigits()
        {
            DateTime time = new DateTime(2027, 1, 5, 8, 9, 10);

            Assert.AreEqual("review-report-20270105-080910.md", ReviewReportBuilder.BuildTimestampedFileName(time));
        }

        // ---- 完整报告 ----

        [Test]
        public void BuildReport_FullReport_MatchesExpectedMarkdown()
        {
            ScriptReviewInput.ReviewInput input = MakeInput();
            string expected =
                "# 代码审查报告：BadExample.cs\n" +
                "\n" +
                "> 生成时间：2026-12-29 17:45:30 ｜ 脚本：`Assets/Scripts/Test/BadExample.cs` ｜ 10 行 ｜ 模型：`deepseek-chat`\n" +
                "\n" +
                "## 概览\n" +
                "\n" +
                $"- 脚本：`Assets/Scripts/Test/BadExample.cs`（10 行 / {input.CharCount.ToString("N0")} 字符）\n" +
                "- 审查结果：共 2 条问题（高 1 / 中 0 / 低 1）\n" +
                "- 排序：高 → 中 → 低，同行号升序\n" +
                "- 说明：「修复前」取自脚本原文对应行；「修复后」是模型给出的建议方向（文字要点），不是可直接套用的完整改写，请人工核对后再改代码。\n" +
                "\n" +
                "## 问题清单\n" +
                "\n" +
                "| # | 严重度 | 行号 | 问题 | 修复建议 |\n" +
                "|---|---|---|---|---|\n" +
                "| 1 | 【高】 | 8 | 空引用风险 | 使用前判空 |\n" +
                "| 2 | 【低】 | 5 | 公共字段命名 | 改为私有字段 |\n" +
                "\n" +
                "## 修复前后对比\n" +
                "\n" +
                "### 1. 【高】第 8 行\n" +
                "\n" +
                "- 位置：`Assets/Scripts/Test/BadExample.cs:8`\n" +
                "- 问题：空引用风险\n" +
                "- 建议：使用前判空\n" +
                "\n" +
                "**修复前**（`BadExample.cs` 第 8 行）：\n" +
                "\n" +
                "```csharp\n" +
                "        Vector3 p = _target.position;\n" +
                "```\n" +
                "\n" +
                "**修复后**（建议方向）：\n" +
                "\n" +
                "使用前判空\n" +
                "\n" +
                "### 2. 【低】第 5 行\n" +
                "\n" +
                "- 位置：`Assets/Scripts/Test/BadExample.cs:5`\n" +
                "- 问题：公共字段命名\n" +
                "- 建议：改为私有字段\n" +
                "\n" +
                "**修复前**（`BadExample.cs` 第 5 行）：\n" +
                "\n" +
                "```csharp\n" +
                "    public float moveSpeed = 5f;\n" +
                "```\n" +
                "\n" +
                "**修复后**（建议方向）：\n" +
                "\n" +
                "改为私有字段\n";

            string report = ReviewReportBuilder.BuildReport(MakeResult(), MakeInput(), FixedTime, "deepseek-chat");

            Assert.AreEqual(expected, report);
        }

        [Test]
        public void BuildReport_NoModel_OmitsModelSegment()
        {
            string report = ReviewReportBuilder.BuildReport(MakeResult(), MakeInput(), FixedTime, null);

            StringAssert.Contains("> 生成时间：2026-12-29 17:45:30 ｜ 脚本：`Assets/Scripts/Test/BadExample.cs` ｜ 10 行\n", report);
            StringAssert.DoesNotContain("模型：", report);
        }

        [Test]
        public void BuildReport_BlankModel_OmitsModelSegment()
        {
            string report = ReviewReportBuilder.BuildReport(MakeResult(), MakeInput(), FixedTime, "   ");

            StringAssert.DoesNotContain("模型：", report);
        }

        [Test]
        public void BuildReport_WithoutParseNotes_OmitsParseLine()
        {
            string report = ReviewReportBuilder.BuildReport(MakeResult(), MakeInput(), FixedTime, "deepseek-chat");

            StringAssert.DoesNotContain("解析提示", report);
        }

        [Test]
        public void BuildReport_WithSkippedAndOutOfRange_AddsParseNotes()
        {
            List<ReviewIssue> issues = new List<ReviewIssue>
            {
                new ReviewIssue(44, ReviewSeverity.Medium, "空引用风险", "使用前判空"),
            };
            CodeReviewResult result = CodeReviewResult.Success(issues, "raw", invalidItemCount: 2, lineOutOfRangeCount: 1, maxLine: 10);

            string report = ReviewReportBuilder.BuildReport(result, MakeInput(), FixedTime, null);

            StringAssert.Contains("- 解析提示：字段不全已跳过 2 条；行号超出范围 1 条（脚本共 10 行）\n", report);
        }

        [Test]
        public void BuildReport_SortsIssuesBySeverityThenLine()
        {
            List<ReviewIssue> issues = new List<ReviewIssue>
            {
                new ReviewIssue(9, ReviewSeverity.Low, "d", "s"),
                new ReviewIssue(4, ReviewSeverity.High, "b", "s"),
                new ReviewIssue(8, ReviewSeverity.Medium, "c", "s"),
                new ReviewIssue(1, ReviewSeverity.High, "a", "s"),
            };

            string report = ReviewReportBuilder.BuildReport(CodeReviewResult.Success(issues, "raw", 0, 0, 10), MakeInput(), FixedTime, null);

            StringAssert.Contains("### 1. 【高】第 1 行", report);
            StringAssert.Contains("### 2. 【高】第 4 行", report);
            StringAssert.Contains("### 3. 【中】第 8 行", report);
            StringAssert.Contains("### 4. 【低】第 9 行", report);
        }

        [Test]
        public void BuildReport_EscapesPipeAndNewlineInTableCells()
        {
            List<ReviewIssue> issues = new List<ReviewIssue>
            {
                new ReviewIssue(8, "高", "用 | 管道\n第二行", "建议 | x\ny"),
            };

            string report = ReviewReportBuilder.BuildReport(CodeReviewResult.Success(issues, "raw", 0, 0, 10), MakeInput(), FixedTime, null);

            StringAssert.Contains("| 1 | 【高】 | 8 | 用 \\| 管道 第二行 | 建议 \\| x y |\n", report);
            StringAssert.Contains("- 问题：用 | 管道 第二行\n", report);
        }

        [Test]
        public void BuildReport_OutOfRangeLine_NotesRangeWithoutFence()
        {
            List<ReviewIssue> issues = new List<ReviewIssue>
            {
                new ReviewIssue(44, ReviewSeverity.Medium, "空引用风险", "使用前判空"),
            };

            string report = ReviewReportBuilder.BuildReport(CodeReviewResult.Success(issues, "raw", 0, 1, 10), MakeInput(), FixedTime, null);

            StringAssert.Contains("**修复前**：第 44 行超出脚本范围（脚本共 10 行），无法提取对应源码。\n", report);
            StringAssert.DoesNotContain("```csharp", report);
        }

        [Test]
        public void BuildReport_BlankSourceLine_NotesBlankLine()
        {
            ScriptReviewInput.ReviewInput input = ScriptReviewInput.Prepare(BadExamplePath, "a\n\nc");
            List<ReviewIssue> issues = new List<ReviewIssue>
            {
                new ReviewIssue(2, ReviewSeverity.Low, "空行问题", "补上内容"),
            };

            string report = ReviewReportBuilder.BuildReport(CodeReviewResult.Success(issues, "raw", 0, 0, 3), input, FixedTime, null);

            StringAssert.Contains("**修复前**：第 2 行为空行，无对应源码。\n", report);
            StringAssert.DoesNotContain("```csharp", report);
        }

        [Test]
        public void BuildReport_NullInput_DegradesGracefully()
        {
            string report = ReviewReportBuilder.BuildReport(MakeResult(), null, FixedTime, null);

            StringAssert.StartsWith("# 代码审查报告：（未知脚本）", report);
            StringAssert.Contains("脚本：`（未知脚本）`\n", report);
            StringAssert.Contains("- 位置：`（未知脚本）:8`", report);
            StringAssert.Contains("**修复前**：缺少脚本原文，无法提取对应源码。\n", report);
            StringAssert.DoesNotContain("- 脚本：`", report);
        }

        [Test]
        public void BuildReport_UnknownSeverity_ShowsRawTagAndCount()
        {
            List<ReviewIssue> issues = new List<ReviewIssue>
            {
                new ReviewIssue(3, "待确认", "待确认问题", "人工确认"),
            };

            string report = ReviewReportBuilder.BuildReport(CodeReviewResult.Success(issues, "raw", 0, 0, 10), MakeInput(), FixedTime, null);

            StringAssert.Contains("- 审查结果：共 1 条问题（高 0 / 中 0 / 低 0 / 未识别严重度 1）\n", report);
            StringAssert.Contains("| 1 | 【待确认】 | 3 | 待确认问题 | 人工确认 |\n", report);
            StringAssert.Contains("### 1. 【待确认】第 3 行", report);
        }

        [Test]
        public void BuildReport_NullResult_ReturnsEmpty()
        {
            Assert.AreEqual(string.Empty, ReviewReportBuilder.BuildReport(null, MakeInput(), FixedTime, null));
        }

        [Test]
        public void BuildReport_FallbackResult_ReturnsEmpty()
        {
            CodeReviewResult result = CodeReviewResult.Fallback("不是 JSON", "没有找到 JSON 数组");

            Assert.AreEqual(string.Empty, ReviewReportBuilder.BuildReport(result, MakeInput(), FixedTime, null));
        }

        [Test]
        public void BuildReport_ZeroIssues_ReturnsEmpty()
        {
            CodeReviewResult result = ReviewResultParser.Parse("[]", 10);

            Assert.AreEqual(string.Empty, ReviewReportBuilder.BuildReport(result, MakeInput(), FixedTime, null));
        }

        // ---- 紧凑问题清单 ----

        [Test]
        public void BuildIssueList_FormatsCompactList()
        {
            string expected =
                "BadExample.cs 审查问题清单：共 2 条问题（高 1 / 中 0 / 低 1）\n" +
                "\n" +
                "1. 【高】Assets/Scripts/Test/BadExample.cs:8\n" +
                "   问题：空引用风险\n" +
                "   建议：使用前判空\n" +
                "2. 【低】Assets/Scripts/Test/BadExample.cs:5\n" +
                "   问题：公共字段命名\n" +
                "   建议：改为私有字段\n";

            Assert.AreEqual(expected, ReviewReportBuilder.BuildIssueList(MakeResult(), MakeInput()));
        }

        [Test]
        public void BuildIssueList_FallbackOrEmpty_ReturnsEmpty()
        {
            Assert.AreEqual(string.Empty, ReviewReportBuilder.BuildIssueList(null, MakeInput()));
            Assert.AreEqual(string.Empty, ReviewReportBuilder.BuildIssueList(CodeReviewResult.Fallback("x", "原因"), MakeInput()));
            Assert.AreEqual(string.Empty, ReviewReportBuilder.BuildIssueList(ReviewResultParser.Parse("[]"), MakeInput()));
        }

        [Test]
        public void BuildIssueList_FlattensNewlinesInIssueAndSuggestion()
        {
            List<ReviewIssue> issues = new List<ReviewIssue>
            {
                new ReviewIssue(8, "高", "第一行\n第二行", "建议一\r\n建议二"),
            };

            string issueList = ReviewReportBuilder.BuildIssueList(CodeReviewResult.Success(issues, "raw", 0, 0, 10), MakeInput());

            StringAssert.Contains("   问题：第一行 第二行\n", issueList);
            StringAssert.Contains("   建议：建议一 建议二\n", issueList);
        }

        // ---- 计数摘要 ----

        [Test]
        public void FormatCountsSummary_WithUnknownSeverity_IncludesUnknown()
        {
            List<ReviewIssue> issues = new List<ReviewIssue>
            {
                new ReviewIssue(1, ReviewSeverity.High, "a", "s"),
                new ReviewIssue(2, "待确认", "b", "s"),
            };
            CodeReviewResult result = CodeReviewResult.Success(issues, "raw", 0, 0, 10);

            Assert.AreEqual("共 2 条问题（高 1 / 中 0 / 低 0 / 未识别严重度 1）", ReviewReportBuilder.FormatCountsSummary(result));
        }

        [Test]
        public void FormatCountsSummary_Null_ReturnsNotParsed()
        {
            Assert.AreEqual("未解析", ReviewReportBuilder.FormatCountsSummary(null));
        }

        // ---- 状态 / 日志文案 ----

        [Test]
        public void FormatExportStatus_ReportsFileNamesCountsAndChars()
        {
            string stamped = @"F:\Projects\unity-ai-editor-assistant\review-report-20261229-174530.md";
            string latest = @"F:\Projects\unity-ai-editor-assistant\review-report.md";

            string status = ReviewReportBuilder.FormatExportStatus(stamped, latest, 4, 1234);

            Assert.AreEqual("已导出：review-report-20261229-174530.md（同时更新 review-report.md）；共 4 条问题；1,234 字符。", status);
        }

        [Test]
        public void FormatExportLog_ReportsFullPathsAndCounts()
        {
            string stamped = @"F:\Projects\unity-ai-editor-assistant\review-report-20261229-174530.md";
            string latest = @"F:\Projects\unity-ai-editor-assistant\review-report.md";

            string log = ReviewReportBuilder.FormatExportLog(stamped, latest, 4, 1234);

            Assert.AreEqual(
                "[AI 助手] 已导出审查报告：F:\\Projects\\unity-ai-editor-assistant\\review-report-20261229-174530.md" +
                "（同时更新 F:\\Projects\\unity-ai-editor-assistant\\review-report.md）；共 4 条问题；1,234 字符。",
                log);
        }

        [Test]
        public void FormatExportFailedLog_ReportsReason()
        {
            Assert.AreEqual(
                "[AI 助手] 导出审查报告失败：写入报告文件失败：磁盘已满。",
                ReviewReportBuilder.FormatExportFailedLog("写入报告文件失败：磁盘已满"));
        }

        [Test]
        public void FormatExportFailedLog_NullError_UsesUnknownReason()
        {
            Assert.AreEqual("[AI 助手] 导出审查报告失败：未知原因。", ReviewReportBuilder.FormatExportFailedLog(null));
        }

        [Test]
        public void FormatCopyReportLog_ReportsFileNameCountAndChars()
        {
            Assert.AreEqual(
                "[AI 助手] 已复制审查报告到剪贴板：BadExample.cs，共 4 条问题（1,234 字符）。",
                ReviewReportBuilder.FormatCopyReportLog("BadExample.cs", 4, 1234));
        }

        [Test]
        public void FormatCopyReportLog_NullName_UsesPlaceholder()
        {
            StringAssert.Contains("已复制审查报告到剪贴板：（未知脚本）", ReviewReportBuilder.FormatCopyReportLog(null, 1, 10));
        }

        [Test]
        public void FormatCopyIssueListLog_ReportsFileNameCountAndChars()
        {
            Assert.AreEqual(
                "[AI 助手] 已复制问题清单到剪贴板：BadExample.cs，共 4 条问题（456 字符）。",
                ReviewReportBuilder.FormatCopyIssueListLog("BadExample.cs", 4, 456));
        }
    }
}
