using NUnit.Framework;
using UnityAiAssistant.Editor.Core;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>
    /// W4-03：审查问题定位与复制的纯逻辑测试（行号钳制、卡片文本、剪贴板文本、定位状态 / Console 日志）。
    /// 真实点击条目 → AssetDatabase.LoadAssetAtPath&lt;MonoScript&gt; + AssetDatabase.OpenAsset 打开外部脚本编辑器并跳行，
    /// 依赖 Unity 编辑器与本地脚本编辑器配置，需在窗口里手工验收（Console 看 [AI 助手] 已定位问题 / 定位问题失败 日志）。
    /// </summary>
    public class ReviewIssueLocatorTests
    {
        private const string BadExamplePath = "Assets/Scripts/Test/BadExample.cs";

        [Test]
        public void ResolveTarget_InRange_ReturnsRequestedLineWithoutClamp()
        {
            ReviewIssueLocator.LineTarget target = ReviewIssueLocator.ResolveTarget(9, 33);

            Assert.AreEqual(9, target.RequestedLine);
            Assert.AreEqual(9, target.TargetLine);
            Assert.AreEqual(33, target.ScriptLineCount);
            Assert.IsFalse(target.Clamped);
            Assert.IsFalse(target.OutOfRange);
            Assert.IsTrue(target.CanLocate);
        }

        [Test]
        public void ResolveTarget_OutOfRange_ClampsToLastLine()
        {
            ReviewIssueLocator.LineTarget target = ReviewIssueLocator.ResolveTarget(44, 33);

            Assert.AreEqual(44, target.RequestedLine);
            Assert.AreEqual(33, target.TargetLine);
            Assert.AreEqual(33, target.ScriptLineCount);
            Assert.IsTrue(target.Clamped);
            Assert.IsTrue(target.OutOfRange);
            Assert.IsTrue(target.CanLocate);
        }

        [Test]
        public void ResolveTarget_LineZero_ClampsToFirstLine()
        {
            ReviewIssueLocator.LineTarget target = ReviewIssueLocator.ResolveTarget(0, 10);

            Assert.AreEqual(1, target.TargetLine);
            Assert.IsTrue(target.Clamped);
            Assert.IsTrue(target.OutOfRange);
            Assert.IsTrue(target.CanLocate);
        }

        [Test]
        public void ResolveTarget_NegativeLine_ClampsToFirstLine()
        {
            ReviewIssueLocator.LineTarget target = ReviewIssueLocator.ResolveTarget(-5, 10);

            Assert.AreEqual(1, target.TargetLine);
            Assert.IsTrue(target.Clamped);
            Assert.IsTrue(target.OutOfRange);
            Assert.IsTrue(target.CanLocate);
        }

        [Test]
        public void ResolveTarget_EmptyScript_CannotLocate()
        {
            ReviewIssueLocator.LineTarget target = ReviewIssueLocator.ResolveTarget(9, 0);

            Assert.AreEqual(0, target.TargetLine);
            Assert.IsFalse(target.CanLocate);
            Assert.IsTrue(target.OutOfRange);
        }

        [Test]
        public void ResolveTarget_FirstAndLastLine_AreInRange()
        {
            ReviewIssueLocator.LineTarget first = ReviewIssueLocator.ResolveTarget(1, 33);
            ReviewIssueLocator.LineTarget last = ReviewIssueLocator.ResolveTarget(33, 33);

            Assert.IsFalse(first.Clamped);
            Assert.AreEqual(1, first.TargetLine);
            Assert.IsFalse(last.Clamped);
            Assert.AreEqual(33, last.TargetLine);
        }

        [Test]
        public void FormatLocation_WithLine_ReturnsPathColonLine()
        {
            Assert.AreEqual("Assets/Scripts/Test/BadExample.cs:9", ReviewIssueLocator.FormatLocation(BadExamplePath, 9));
        }

        [Test]
        public void FormatLocation_InvalidLine_ReturnsPathOnly()
        {
            Assert.AreEqual("Assets/Scripts/Test/BadExample.cs", ReviewIssueLocator.FormatLocation(BadExamplePath, 0));
            Assert.AreEqual(string.Empty, ReviewIssueLocator.FormatLocation(null, 0));
        }

        [TestCase("高")]
        [TestCase("high")]
        [TestCase("critical")]
        public void FormatSeverityTag_HighAliases_ReturnsHighTag(string raw)
        {
            Assert.AreEqual("【高】", ReviewIssueLocator.FormatSeverityTag(raw));
        }

        [TestCase("中")]
        [TestCase("medium")]
        [TestCase("warning")]
        public void FormatSeverityTag_MediumAliases_ReturnsMediumTag(string raw)
        {
            Assert.AreEqual("【中】", ReviewIssueLocator.FormatSeverityTag(raw));
        }

        [TestCase("低")]
        [TestCase("low")]
        [TestCase("minor")]
        public void FormatSeverityTag_LowAliases_ReturnsLowTag(string raw)
        {
            Assert.AreEqual("【低】", ReviewIssueLocator.FormatSeverityTag(raw));
        }

        [Test]
        public void FormatSeverityTag_UnknownSeverity_KeepsRawText()
        {
            Assert.AreEqual("【待确认】", ReviewIssueLocator.FormatSeverityTag("待确认"));
        }

        [Test]
        public void FormatSeverityTag_Blank_ReturnsUnclassified()
        {
            Assert.AreEqual("【未分级】", ReviewIssueLocator.FormatSeverityTag(null));
            Assert.AreEqual("【未分级】", ReviewIssueLocator.FormatSeverityTag("  "));
        }

        [Test]
        public void FormatIssueCardText_Normal_ContainsSeverityLineIssueSuggestion()
        {
            ReviewIssue issue = new ReviewIssue(9, ReviewSeverity.High, "Update 每帧 new List<Vector3> 产生 GC", "把 List 提为字段复用");

            string text = ReviewIssueLocator.FormatIssueCardText(issue, 33);

            Assert.AreEqual(
                "【高】第 9 行\n问题：Update 每帧 new List<Vector3> 产生 GC\n建议：把 List 提为字段复用",
                text);
        }

        [Test]
        public void FormatIssueCardText_OutOfRange_AppendsRangeNote()
        {
            ReviewIssue issue = new ReviewIssue(44, ReviewSeverity.Medium, "空引用风险", "使用前判空");

            string text = ReviewIssueLocator.FormatIssueCardText(issue, 33);

            StringAssert.StartsWith("【中】第 44 行（超出脚本范围，共 33 行）\n", text);
            StringAssert.Contains("问题：空引用风险", text);
            StringAssert.Contains("建议：使用前判空", text);
        }

        [Test]
        public void FormatIssueCardText_ZeroScriptLines_OmitsRangeNote()
        {
            ReviewIssue issue = new ReviewIssue(4, ReviewSeverity.Low, "命名不规范", "改为私有字段");

            string text = ReviewIssueLocator.FormatIssueCardText(issue, 0);

            StringAssert.StartsWith("【低】第 4 行\n", text);
            StringAssert.DoesNotContain("超出脚本范围", text);
        }

        [Test]
        public void FormatIssueCardText_NullIssue_ReturnsEmpty()
        {
            Assert.AreEqual(string.Empty, ReviewIssueLocator.FormatIssueCardText(null, 33));
        }

        [Test]
        public void FormatIssueClipboardText_Normal_FormatsThreeLines()
        {
            ReviewIssue issue = new ReviewIssue(12, "high", "每帧 GetComponent 很耗时", "在 Awake 中缓存组件引用");

            string text = ReviewIssueLocator.FormatIssueClipboardText(BadExamplePath, issue);

            Assert.AreEqual(
                "Assets/Scripts/Test/BadExample.cs:12 【高】\n" +
                "问题：每帧 GetComponent 很耗时\n" +
                "建议：在 Awake 中缓存组件引用",
                text);
        }

        [Test]
        public void FormatIssueClipboardText_NullIssue_ReturnsEmpty()
        {
            Assert.AreEqual(string.Empty, ReviewIssueLocator.FormatIssueClipboardText(BadExamplePath, null));
        }

        [Test]
        public void FormatCopyIssueLog_Normal_ReportsLocationTagAndChars()
        {
            ReviewIssue issue = new ReviewIssue(9, ReviewSeverity.High, "GC 垃圾", "复用 List");
            string clipboardText = ReviewIssueLocator.FormatIssueClipboardText(BadExamplePath, issue);

            string log = ReviewIssueLocator.FormatCopyIssueLog(BadExamplePath, issue);

            Assert.AreEqual(
                $"[AI 助手] 已复制问题到剪贴板：Assets/Scripts/Test/BadExample.cs:9 【高】（{clipboardText.Length} 字符）。",
                log);
        }

        [Test]
        public void FormatCopyIssueLog_NullIssue_ReportsFailure()
        {
            Assert.AreEqual("[AI 助手] 复制问题失败：没有问题内容。", ReviewIssueLocator.FormatCopyIssueLog(BadExamplePath, null));
        }

        [Test]
        public void FormatLocateStatus_Normal_ReportsFileNameAndLine()
        {
            ReviewIssueLocator.LineTarget target = ReviewIssueLocator.ResolveTarget(9, 33);

            string status = ReviewIssueLocator.FormatLocateStatus(BadExamplePath, target);

            Assert.AreEqual(
                "已定位：BadExample.cs 第 9 行（已调用 AssetDatabase.OpenAsset 在外部脚本编辑器打开）。",
                status);
        }

        [Test]
        public void FormatLocateStatus_OutOfRange_ReportsClampedNote()
        {
            ReviewIssueLocator.LineTarget target = ReviewIssueLocator.ResolveTarget(44, 33);

            string status = ReviewIssueLocator.FormatLocateStatus(BadExamplePath, target);

            Assert.AreEqual(
                "已定位：BadExample.cs 第 33 行（请求第 44 行超出脚本总行数 33，已改为最后一行）。",
                status);
        }

        [Test]
        public void FormatLocateStatus_InputLineBelowOne_ReportsMinimumNote()
        {
            ReviewIssueLocator.LineTarget target = ReviewIssueLocator.ResolveTarget(0, 10);

            Assert.AreEqual(
                "已定位：BadExample.cs 第 1 行（请求第 0 行无效，最小为 1，已改为第 1 行）。",
                ReviewIssueLocator.FormatLocateStatus(BadExamplePath, target));
        }

        [Test]
        public void FormatLocateStatus_EmptyScript_ReportsZeroLines()
        {
            ReviewIssueLocator.LineTarget target = ReviewIssueLocator.ResolveTarget(9, 0);

            Assert.AreEqual("无法定位：脚本总行数为 0。", ReviewIssueLocator.FormatLocateStatus(BadExamplePath, target));
        }

        [Test]
        public void FormatLocateLog_Normal_ContainsLocationAndOpenAsset()
        {
            ReviewIssueLocator.LineTarget target = ReviewIssueLocator.ResolveTarget(9, 33);

            string log = ReviewIssueLocator.FormatLocateLog(BadExamplePath, target);

            Assert.AreEqual(
                "[AI 助手] 已定位问题：Assets/Scripts/Test/BadExample.cs:9（第 9 行），已调用 AssetDatabase.OpenAsset 在外部脚本编辑器打开。",
                log);
        }

        [Test]
        public void FormatLocateLog_OutOfRange_ReportsOriginalAndTargetLine()
        {
            ReviewIssueLocator.LineTarget target = ReviewIssueLocator.ResolveTarget(44, 33);

            string log = ReviewIssueLocator.FormatLocateLog(BadExamplePath, target);

            Assert.AreEqual(
                "[AI 助手] 已定位问题：请求第 44 行超出脚本总行数 33，已改为第 33 行（Assets/Scripts/Test/BadExample.cs:33），" +
                "已调用 AssetDatabase.OpenAsset 在外部脚本编辑器打开。",
                log);
        }

        [Test]
        public void FormatLocateLog_EmptyScript_ReportsFailure()
        {
            ReviewIssueLocator.LineTarget target = ReviewIssueLocator.ResolveTarget(9, 0);

            Assert.AreEqual(
                "[AI 助手] 定位问题失败：脚本总行数为 0，无法定位到第 9 行。",
                ReviewIssueLocator.FormatLocateLog(BadExamplePath, target));
        }

        [Test]
        public void FormatLocateFailedLog_ReportsReasonLocationAndClipboardHint()
        {
            string log = ReviewIssueLocator.FormatLocateFailedLog(BadExamplePath, 12, "找不到脚本资源（可能已删除、移动或改名）");

            Assert.AreEqual(
                "[AI 助手] 定位问题失败：找不到脚本资源（可能已删除、移动或改名）（Assets/Scripts/Test/BadExample.cs:12）；" +
                "已把位置复制到剪贴板，可手动跳转。",
                log);
        }

        [Test]
        public void FormatLocateFailedLog_NullError_UsesUnknownReason()
        {
            string log = ReviewIssueLocator.FormatLocateFailedLog(BadExamplePath, 12, null);

            StringAssert.Contains("定位问题失败：未知原因（Assets/Scripts/Test/BadExample.cs:12）", log);
        }
    }
}
