using System;
using NUnit.Framework;
using UnityAiAssistant.Editor.Core;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>
    /// W4-01：审查输入准备（ScriptReviewInput）的纯逻辑测试——
    /// 换行归一化、行数口径、带行号文本生成（对齐 / 空行 / 缩进）、统计与文案、超出预算提示、预览截断。
    /// 真实链路（Project 窗口选中 .cs → TryReadSelectedScript 读盘）依赖编辑器状态，需在 Unity 窗口中手工验收，
    /// 见 Console 的 [AI 助手] 审查输入日志。
    /// </summary>
    public class ScriptReviewInputTests
    {
        [Test]
        public void NormalizeNewLines_ConvertsCrLfAndLoneCr()
        {
            Assert.AreEqual("a\nb\nc", ScriptReviewInput.NormalizeNewLines("a\r\nb\rc"));
            Assert.AreEqual(string.Empty, ScriptReviewInput.NormalizeNewLines(null));
            Assert.AreEqual(string.Empty, ScriptReviewInput.NormalizeNewLines(string.Empty));
        }

        [TestCase("", 0)]
        [TestCase(null, 0)]
        [TestCase("a", 1)]
        [TestCase("a\n", 1)]
        [TestCase("a\nb", 2)]
        [TestCase("a\nb\n", 2)]
        [TestCase("a\n\nb", 3)]
        [TestCase("\n", 1)]
        [TestCase("\r\n\r\n", 2)]
        public void CountLines_UsesNormalizedNewLines(string source, int expectedLines)
        {
            Assert.AreEqual(expectedLines, ScriptReviewInput.CountLines(source));
        }

        [Test]
        public void BuildNumberedContent_PrefixesEachLineWithLineNumber()
        {
            string numbered = ScriptReviewInput.BuildNumberedContent("using System;\nclass A {}\n");

            Assert.AreEqual("1 | using System;\n2 | class A {}", numbered);
        }

        [Test]
        public void BuildNumberedContent_PadsLineNumbersWhenLineCountReachesTwoDigits()
        {
            string source = "l1\nl2\nl3\nl4\nl5\nl6\nl7\nl8\nl9\nl10";

            string numbered = ScriptReviewInput.BuildNumberedContent(source);
            string[] lines = numbered.Split('\n');

            Assert.AreEqual(10, lines.Length);
            Assert.AreEqual(" 1 | l1", lines[0]);
            Assert.AreEqual(" 9 | l9", lines[8]);
            Assert.AreEqual("10 | l10", lines[9]);
        }

        [Test]
        public void BuildNumberedContent_EmptyLineKeepsNumberWithoutTrailingSpace()
        {
            string numbered = ScriptReviewInput.BuildNumberedContent("a\n\nb");

            Assert.AreEqual("1 | a\n2 |\n3 | b", numbered);
        }

        [Test]
        public void BuildNumberedContent_PreservesIndentationAndTabs()
        {
            string numbered = ScriptReviewInput.BuildNumberedContent("class A\n{\n\tvoid F() { }\n}");

            Assert.AreEqual("1 | class A\n2 | {\n3 | \tvoid F() { }\n4 | }", numbered);
        }

        [Test]
        public void BuildNumberedContent_EmptyOrNull_ReturnsEmpty()
        {
            Assert.AreEqual(string.Empty, ScriptReviewInput.BuildNumberedContent(string.Empty));
            Assert.AreEqual(string.Empty, ScriptReviewInput.BuildNumberedContent(null));
        }

        [Test]
        public void Prepare_FillsPathFileNameAndUsageStats()
        {
            ScriptReviewInput.ReviewInput input = ScriptReviewInput.Prepare(
                "Assets/Scripts/Test/BadExample.cs",
                "a\nb\n");

            Assert.AreEqual("Assets/Scripts/Test/BadExample.cs", input.AssetPath);
            Assert.AreEqual("BadExample.cs", input.FileName);
            Assert.AreEqual("a\nb\n", input.Content);
            Assert.AreEqual(2, input.LineCount);
            Assert.AreEqual(4, input.CharCount);
            Assert.AreEqual("1 | a\n2 | b", input.NumberedContent);
            Assert.AreEqual(11, input.NumberedCharCount);
            Assert.AreEqual(ContextPacker.EstimateTokens(11), input.EstimatedTokens);
            Assert.IsFalse(input.ExceedsBudget);
        }

        [Test]
        public void Prepare_NormalizesBackslashPathAndCrLfContent()
        {
            ScriptReviewInput.ReviewInput input = ScriptReviewInput.Prepare(
                "Assets\\Scripts\\Demo.cs",
                "a\r\nb\r\n");

            Assert.AreEqual("Assets/Scripts/Demo.cs", input.AssetPath);
            Assert.AreEqual("Demo.cs", input.FileName);
            Assert.AreEqual("a\nb\n", input.Content);
            Assert.AreEqual(2, input.LineCount);
        }

        [Test]
        public void Prepare_EmptySource_IsZeroLines()
        {
            ScriptReviewInput.ReviewInput input = ScriptReviewInput.Prepare("Assets/Empty.cs", string.Empty);

            Assert.AreEqual(0, input.LineCount);
            Assert.AreEqual(0, input.CharCount);
            Assert.AreEqual(string.Empty, input.NumberedContent);
            Assert.AreEqual(0, input.NumberedCharCount);
            Assert.AreEqual(0, input.EstimatedTokens);
            Assert.IsFalse(input.ExceedsBudget);
        }

        [TestCase("")]
        [TestCase("   ")]
        [TestCase(null)]
        public void Prepare_BlankAssetPath_ThrowsArgumentException(string assetPath)
        {
            Assert.Throws<ArgumentException>(() => ScriptReviewInput.Prepare(assetPath, "class A {}"));
        }

        [Test]
        public void ExceedsBudget_ChecksNumberedTextAgainstContextPackerBudget()
        {
            // 单行 N 个字符时带行号文本长度 = 4（"1 | "）+ N；预算 8,000 字符即 N = 7,996 为边界。
            int budgetBoundary = ContextPacker.MaxScriptChars - 4;

            ScriptReviewInput.ReviewInput atLimit = ScriptReviewInput.Prepare("Assets/A.cs", new string('a', budgetBoundary));
            ScriptReviewInput.ReviewInput overLimit = ScriptReviewInput.Prepare("Assets/B.cs", new string('a', budgetBoundary + 1));

            Assert.AreEqual(ContextPacker.MaxScriptChars, atLimit.NumberedCharCount);
            Assert.IsFalse(atLimit.ExceedsBudget);
            Assert.AreEqual(ContextPacker.MaxScriptChars + 1, overLimit.NumberedCharCount);
            Assert.IsTrue(overLimit.ExceedsBudget);
        }

        [Test]
        public void FormatSummary_ContainsPathFileNameLineCountAndCharCount()
        {
            ScriptReviewInput.ReviewInput input = ScriptReviewInput.Prepare("Assets/Scripts/Test/BadExample.cs", "a\nb");

            string summary = ScriptReviewInput.FormatSummary(input);

            StringAssert.Contains("审查输入：Assets/Scripts/Test/BadExample.cs", summary);
            StringAssert.Contains("文件名：BadExample.cs", summary);
            StringAssert.Contains("总行数：2 行", summary);
            StringAssert.Contains("字符数：3 字符", summary);
            StringAssert.Contains("带行号后：11 字符", summary);
            StringAssert.Contains("约 6 tokens", summary);
            StringAssert.DoesNotContain("提示：", summary);
        }

        [Test]
        public void FormatSummary_WhenExceedsBudget_AddsBudgetNotice()
        {
            ScriptReviewInput.ReviewInput input = ScriptReviewInput.Prepare("Assets/Big.cs", new string('a', ContextPacker.MaxScriptChars));

            string summary = ScriptReviewInput.FormatSummary(input);

            StringAssert.Contains("提示：带行号后已超过上下文打包预算（8,000 字符）", summary);
            StringAssert.Contains("W4-01 不截断", summary);
        }

        [Test]
        public void FormatLog_ReportsPathFileNameLinesCharsAndTokens()
        {
            ScriptReviewInput.ReviewInput input = ScriptReviewInput.Prepare("Assets/Scripts/Test/BadExample.cs", "a\nb");

            string log = ScriptReviewInput.FormatLog(input);

            Assert.AreEqual(
                "[AI 助手] 审查输入：Assets/Scripts/Test/BadExample.cs；文件名 BadExample.cs；总行数 2 行；字符数 3 字符；带行号后 11 字符（约 6 tokens）。",
                log);
        }

        [Test]
        public void FormatLog_WhenExceedsBudget_AppendsUntruncatedNotice()
        {
            ScriptReviewInput.ReviewInput input = ScriptReviewInput.Prepare("Assets/Big.cs", new string('a', ContextPacker.MaxScriptChars));

            string log = ScriptReviewInput.FormatLog(input);

            StringAssert.Contains("已超过上下文打包预算（8,000 字符），未截断。", log);
        }

        [Test]
        public void FormatLog_NullInput_ReturnsPlaceholder()
        {
            Assert.AreEqual("[AI 助手] 审查输入：未准备。", ScriptReviewInput.FormatLog(null));
            Assert.AreEqual("审查输入：未准备", ScriptReviewInput.FormatSummary(null));
        }

        [Test]
        public void BuildPreview_TruncatesToMaxLinesWithFooter()
        {
            string source = string.Join("\n", new[] { "l1", "l2", "l3", "l4", "l5", "l6", "l7", "l8", "l9", "l10", "l11", "l12" });
            ScriptReviewInput.ReviewInput input = ScriptReviewInput.Prepare("Assets/Twelve.cs", source);

            string preview = ScriptReviewInput.BuildPreview(input, 5);
            string[] lines = preview.Split('\n');

            Assert.AreEqual(6, lines.Length);
            Assert.AreEqual(" 1 | l1", lines[0]);
            Assert.AreEqual(" 5 | l5", lines[4]);
            Assert.AreEqual("…（其余 7 行未显示，共 12 行）", lines[5]);
        }

        [Test]
        public void BuildPreview_WithinLimit_ReturnsFullNumberedContent()
        {
            ScriptReviewInput.ReviewInput input = ScriptReviewInput.Prepare("Assets/Three.cs", "a\nb\nc");

            Assert.AreEqual(input.NumberedContent, ScriptReviewInput.BuildPreview(input));
        }

        [Test]
        public void BuildPreview_EmptyFile_ReturnsPlaceholder()
        {
            ScriptReviewInput.ReviewInput input = ScriptReviewInput.Prepare("Assets/Empty.cs", string.Empty);

            Assert.AreEqual("（空文件，0 行）", ScriptReviewInput.BuildPreview(input));
            Assert.AreEqual(string.Empty, ScriptReviewInput.BuildPreview(null));
        }
    }
}
