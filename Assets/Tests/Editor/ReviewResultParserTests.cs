using NUnit.Framework;
using UnityAiAssistant.Editor.Core;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>
    /// W4-02：审查结果解析（ReviewResultParser / CodeReviewResult / ReviewSeverity）的纯逻辑测试——
    /// 合法数组、围栏与前后说明文字、字段校验与跳过、严重度归一、行号越界、降级纯文本、排序与统计。
    /// 不依赖 JsonUtility / 网络 / 编辑器状态，可在任何环境直接运行。
    /// </summary>
    public class ReviewResultParserTests
    {
        private const string TwoIssuesJson =
            "[{\"line\": 33, \"severity\": \"高\", \"issue\": \"_target 未判空\", \"suggestion\": \"访问前判空\"}," +
            "{\"line\": 12, \"severity\": \"低\", \"issue\": \"public 字段\", \"suggestion\": \"改为 private\"}]";

        [Test]
        public void Parse_ValidArray_ParsesAllFieldsInOriginalOrder()
        {
            CodeReviewResult result = ReviewResultParser.Parse(TwoIssuesJson, maxLine: 40);

            Assert.IsTrue(result.IsSuccess);
            Assert.IsFalse(result.IsFallback);
            Assert.AreEqual(2, result.Count);
            Assert.AreEqual(0, result.InvalidItemCount);
            Assert.AreEqual(0, result.LineOutOfRangeCount);

            ReviewIssue first = result.Issues[0];
            Assert.AreEqual(33, first.Line);
            Assert.AreEqual("高", first.Severity);
            Assert.AreEqual("_target 未判空", first.Issue);
            Assert.AreEqual("访问前判空", first.Suggestion);

            ReviewIssue second = result.Issues[1];
            Assert.AreEqual(12, second.Line);
            Assert.AreEqual("低", second.Severity);
            Assert.AreEqual("public 字段", second.Issue);
            Assert.AreEqual("改为 private", second.Suggestion);
        }

        [Test]
        public void Parse_JsonWrappedInCodeFence_ParsesSuccessfully()
        {
            string reply = "```json\n" + TwoIssuesJson + "\n```";

            CodeReviewResult result = ReviewResultParser.Parse(reply);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.AreEqual(2, result.Count);
        }

        [Test]
        public void Parse_ExplanationBeforeAndAfterArray_ParsesSuccessfully()
        {
            string reply = "以下是审查结果（共 2 条）：\n" + TwoIssuesJson + "\n注：行号对应原脚本。";

            CodeReviewResult result = ReviewResultParser.Parse(reply);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.AreEqual(2, result.Count);
            Assert.AreEqual(reply, result.RawText);
        }

        [Test]
        public void Parse_TrailingBracketInExplanatoryText_StillExtractsFirstCompleteArray()
        {
            // 数组后面的说明里出现 [注]，按括号配对只取第一个完整数组，不被 LastIndexOf(']') 带偏。
            string reply = "结果：" + TwoIssuesJson + "\n说明：[注] 行号以原脚本为准。";

            CodeReviewResult result = ReviewResultParser.Parse(reply);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.AreEqual(2, result.Count);
        }

        [Test]
        public void Parse_EmptyArray_ReturnsSuccessWithZeroIssues()
        {
            CodeReviewResult result = ReviewResultParser.Parse("[]", maxLine: 33);

            Assert.IsTrue(result.IsSuccess);
            Assert.AreEqual(0, result.Count);
            Assert.AreEqual(0, result.InvalidItemCount);
            Assert.AreEqual(0, result.HighCount + result.MediumCount + result.LowCount);
        }

        [Test]
        public void Parse_WhitespaceAndNewLinesAroundArray_ParsesSuccessfully()
        {
            string reply = "  \n\t [\n {\"line\": 2, \"severity\": \"medium\", \"issue\": \"问题\", \"suggestion\": \"建议\"} \n] \n ";

            CodeReviewResult result = ReviewResultParser.Parse(reply);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.AreEqual(1, result.Count);
            Assert.AreEqual("中", result.Issues[0].Severity);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   \n\t ")]
        public void Parse_EmptyReply_FallsBackAndKeepsRawText(string reply)
        {
            CodeReviewResult result = ReviewResultParser.Parse(reply);

            Assert.IsTrue(result.IsFallback);
            Assert.AreEqual(0, result.Count);
            StringAssert.Contains("回复为空", result.Error);
            Assert.AreEqual(reply ?? string.Empty, result.RawText);
        }

        [Test]
        public void Parse_PlainTextWithoutArray_FallsBackWithReadableReason()
        {
            const string reply = "这段代码整体没问题，建议注意命名。";

            CodeReviewResult result = ReviewResultParser.Parse(reply);

            Assert.IsTrue(result.IsFallback);
            StringAssert.Contains("未找到 JSON 数组", result.Error);
            Assert.AreEqual(reply, result.RawText);
        }

        [Test]
        public void Parse_ObjectInsteadOfArray_FallsBack()
        {
            const string reply = "{\"line\": 1, \"severity\": \"高\", \"issue\": \"问题\", \"suggestion\": \"建议\"}";

            CodeReviewResult result = ReviewResultParser.Parse(reply);

            Assert.IsTrue(result.IsFallback);
            StringAssert.Contains("未找到 JSON 数组", result.Error);
        }

        [Test]
        public void Parse_TruncatedArray_FallsBackWithUnclosedReason()
        {
            const string reply = "[{\"line\": 1, \"severity\": \"高\", \"issue\": \"问题\"";

            CodeReviewResult result = ReviewResultParser.Parse(reply);

            Assert.IsTrue(result.IsFallback);
            StringAssert.Contains("未闭合", result.Error);
            Assert.AreEqual(reply, result.RawText);
        }

        [Test]
        public void Parse_MalformedJson_FallsBackWithParseError()
        {
            const string reply = "[{\"line\": 1, \"severity\": \"高\", \"issue\": \"问题\", \"suggestion\": }]";

            CodeReviewResult result = ReviewResultParser.Parse(reply);

            Assert.IsTrue(result.IsFallback);
            StringAssert.Contains("JSON 解析失败", result.Error);
        }

        [Test]
        public void Parse_ArrayWithTrailingComma_Tolerated()
        {
            const string reply = "[{\"line\": 1, \"severity\": \"高\", \"issue\": \"问题\", \"suggestion\": \"建议\"},]";

            CodeReviewResult result = ReviewResultParser.Parse(reply);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.AreEqual(1, result.Count);
        }

        [Test]
        public void Parse_MissingField_DropsItemAndCountsInvalid()
        {
            string reply = "[{\"line\": 1, \"severity\": \"高\", \"issue\": \"问题\"}," +
                           "{\"line\": 2, \"severity\": \"中\", \"issue\": \"问题\", \"suggestion\": \"建议\"}]";

            CodeReviewResult result = ReviewResultParser.Parse(reply);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.AreEqual(1, result.Count);
            Assert.AreEqual(1, result.InvalidItemCount);
            Assert.AreEqual(2, result.Issues[0].Line);
        }

        [Test]
        public void Parse_AllItemsMissingFields_FallsBackInsteadOfZeroIssues()
        {
            string reply = "[{\"line\": 1, \"severity\": \"高\"},{\"line\": 2, \"issue\": \"问题\"}]";

            CodeReviewResult result = ReviewResultParser.Parse(reply);

            Assert.IsTrue(result.IsFallback);
            StringAssert.Contains("字段齐全", result.Error);
            StringAssert.Contains("line / severity / issue / suggestion", result.Error);
        }

        [TestCase("0")]
        [TestCase("-3")]
        public void Parse_NonPositiveLine_DropsItem(string lineJson)
        {
            string reply = "[{\"line\": " + lineJson + ", \"severity\": \"高\", \"issue\": \"问题\", \"suggestion\": \"建议\"}]";

            CodeReviewResult result = ReviewResultParser.Parse(reply);

            Assert.IsTrue(result.IsFallback);
            StringAssert.Contains("字段齐全", result.Error);
        }

        [Test]
        public void Parse_NonNumericLine_DropsItem()
        {
            const string reply = "[{\"line\": \"abc\", \"severity\": \"高\", \"issue\": \"问题\", \"suggestion\": \"建议\"}]";

            CodeReviewResult result = ReviewResultParser.Parse(reply);

            Assert.IsTrue(result.IsFallback);
        }

        [Test]
        public void Parse_NumericStringLine_IsAccepted()
        {
            const string reply = "[{\"line\": \"19\", \"severity\": \"高\", \"issue\": \"问题\", \"suggestion\": \"建议\"}]";

            CodeReviewResult result = ReviewResultParser.Parse(reply);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.AreEqual(19, result.Issues[0].Line);
        }

        [Test]
        public void Parse_IntegralFloatLine_IsAccepted()
        {
            const string reply = "[{\"line\": 19.0, \"severity\": \"高\", \"issue\": \"问题\", \"suggestion\": \"建议\"}]";

            CodeReviewResult result = ReviewResultParser.Parse(reply);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.AreEqual(19, result.Issues[0].Line);
        }

        [Test]
        public void Parse_FractionalLine_IsDropped()
        {
            const string reply = "[{\"line\": 19.5, \"severity\": \"高\", \"issue\": \"问题\", \"suggestion\": \"建议\"}]";

            CodeReviewResult result = ReviewResultParser.Parse(reply);

            Assert.IsTrue(result.IsFallback);
        }

        [Test]
        public void Parse_NonObjectItems_CountedAsInvalidAndValidItemsKept()
        {
            string reply = "[1, \"x\", {\"line\": 3, \"severity\": \"高\", \"issue\": \"问题\", \"suggestion\": \"建议\"}]";

            CodeReviewResult result = ReviewResultParser.Parse(reply);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.AreEqual(1, result.Count);
            Assert.AreEqual(2, result.InvalidItemCount);
            Assert.AreEqual(3, result.Issues[0].Line);
        }

        [Test]
        public void Parse_ExtraFieldsAndNestedValues_AreIgnored()
        {
            const string reply =
                "[{\"line\": 5, \"severity\": \"中\", \"category\": \"性能\", \"issue\": \"问题\", " +
                "\"meta\": {\"a\": [1, true, null, \"x\"]}, \"suggestion\": \"建议\"}]";

            CodeReviewResult result = ReviewResultParser.Parse(reply);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.AreEqual(1, result.Count);
            Assert.AreEqual(5, result.Issues[0].Line);
            Assert.AreEqual("中", result.Issues[0].Severity);
        }

        [TestCase("高", "高")]
        [TestCase("High", "高")]
        [TestCase("HIGH", "高")]
        [TestCase("严重", "高")]
        [TestCase("critical", "高")]
        [TestCase("中", "中")]
        [TestCase("medium", "中")]
        [TestCase("warning", "中")]
        [TestCase("低", "低")]
        [TestCase("low", "低")]
        [TestCase("info", "低")]
        [TestCase("建议", "低")]
        public void Parse_SeverityAliases_NormalizedToThreeLevels(string rawSeverity, string expectedSeverity)
        {
            string reply = "[{\"line\": 1, \"severity\": \"" + rawSeverity + "\", \"issue\": \"问题\", \"suggestion\": \"建议\"}]";

            CodeReviewResult result = ReviewResultParser.Parse(reply);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.AreEqual(expectedSeverity, result.Issues[0].Severity);
        }

        [Test]
        public void Parse_UnknownSeverity_KeptAndCountedAsUnknown()
        {
            const string reply = "[{\"line\": 1, \"severity\": \"很高\", \"issue\": \"问题\", \"suggestion\": \"建议\"}]";

            CodeReviewResult result = ReviewResultParser.Parse(reply);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.AreEqual("很高", result.Issues[0].Severity);
            Assert.AreEqual(1, result.UnknownSeverityCount);
            Assert.AreEqual(0, result.HighCount + result.MediumCount + result.LowCount);
        }

        [Test]
        public void Parse_LineOutOfRange_KeptAndCounted()
        {
            string reply = "[{\"line\": 12, \"severity\": \"高\", \"issue\": \"问题\", \"suggestion\": \"建议\"}]";

            CodeReviewResult result = ReviewResultParser.Parse(reply, maxLine: 10);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.AreEqual(1, result.Count);
            Assert.AreEqual(1, result.LineOutOfRangeCount);
            Assert.AreEqual(10, result.MaxLine);
        }

        [Test]
        public void Parse_LineWithinRange_NotCountedOutOfRange()
        {
            string reply = "[{\"line\": 10, \"severity\": \"高\", \"issue\": \"问题\", \"suggestion\": \"建议\"}]";

            Assert.AreEqual(0, ReviewResultParser.Parse(reply, maxLine: 10).LineOutOfRangeCount);
            Assert.AreEqual(0, ReviewResultParser.Parse(reply, maxLine: 0).LineOutOfRangeCount);
        }

        [Test]
        public void Parse_EscapedCharacters_AreDecoded()
        {
            // 原始 JSON 文本里的转义：\" \\ \n \u0041；期望解析后的字段是解码后的值。
            const string reply =
                "[{\"line\": 1, \"severity\": \"高\", \"issue\": \"引号 \\\"x\\\" 与反斜杠 \\\\ 与换行\\n第二行\", " +
                "\"suggestion\": \"\\u5efa\\u8bae\"}]";

            CodeReviewResult result = ReviewResultParser.Parse(reply);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.AreEqual("引号 \"x\" 与反斜杠 \\ 与换行\n第二行", result.Issues[0].Issue);
            Assert.AreEqual("建议", result.Issues[0].Suggestion);
        }

        [Test]
        public void Parse_FieldsWithSurroundingWhitespace_AreTrimmed()
        {
            const string reply =
                "[{\"line\": 4, \"severity\": \" 中 \", \"issue\": \"  问题  \", \"suggestion\": \"  建议  \"}]";

            CodeReviewResult result = ReviewResultParser.Parse(reply);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.AreEqual("中", result.Issues[0].Severity);
            Assert.AreEqual("问题", result.Issues[0].Issue);
            Assert.AreEqual("建议", result.Issues[0].Suggestion);
        }

        [Test]
        public void Parse_WhiteSpaceOnlyFields_DropsItem()
        {
            const string reply = "[{\"line\": 4, \"severity\": \"高\", \"issue\": \"   \", \"suggestion\": \"建议\"}]";

            CodeReviewResult result = ReviewResultParser.Parse(reply);

            Assert.IsTrue(result.IsFallback);
        }

        [Test]
        public void Parse_MaxLineZero_DisablesRangeCheck()
        {
            string reply = "[{\"line\": 9999, \"severity\": \"中\", \"issue\": \"问题\", \"suggestion\": \"建议\"}]";

            CodeReviewResult result = ReviewResultParser.Parse(reply);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.AreEqual(0, result.LineOutOfRangeCount);
            Assert.AreEqual(0, result.MaxLine);
        }

        [Test]
        public void GetSortedIssues_OrdersBySeverityThenLineAndKeepsOriginalList()
        {
            CodeReviewResult result = ReviewResultParser.Parse(
                "[{\"line\": 30, \"severity\": \"低\", \"issue\": \"a\", \"suggestion\": \"s\"}," +
                "{\"line\": 20, \"severity\": \"高\", \"issue\": \"b\", \"suggestion\": \"s\"}," +
                "{\"line\": 10, \"severity\": \"中\", \"issue\": \"c\", \"suggestion\": \"s\"}," +
                "{\"line\": 5, \"severity\": \"高\", \"issue\": \"d\", \"suggestion\": \"s\"}," +
                "{\"line\": 1, \"severity\": \"待定\", \"issue\": \"e\", \"suggestion\": \"s\"}]");

            System.Collections.Generic.List<ReviewIssue> sorted = result.GetSortedIssues();

            Assert.AreEqual("高:5", sorted[0].Severity + ":" + sorted[0].Line);
            Assert.AreEqual("高:20", sorted[1].Severity + ":" + sorted[1].Line);
            Assert.AreEqual("中:10", sorted[2].Severity + ":" + sorted[2].Line);
            Assert.AreEqual("低:30", sorted[3].Severity + ":" + sorted[3].Line);
            Assert.AreEqual("待定:1", sorted[4].Severity + ":" + sorted[4].Line);
            // 原列表顺序不变
            Assert.AreEqual(30, result.Issues[0].Line);
        }

        [Test]
        public void Counts_HighMediumLowAndUnknown()
        {
            CodeReviewResult result = ReviewResultParser.Parse(
                "[{\"line\": 1, \"severity\": \"高\", \"issue\": \"a\", \"suggestion\": \"s\"}," +
                "{\"line\": 2, \"severity\": \"high\", \"issue\": \"a\", \"suggestion\": \"s\"}," +
                "{\"line\": 3, \"severity\": \"中\", \"issue\": \"a\", \"suggestion\": \"s\"}," +
                "{\"line\": 4, \"severity\": \"低\", \"issue\": \"a\", \"suggestion\": \"s\"}," +
                "{\"line\": 5, \"severity\": \"待定\", \"issue\": \"a\", \"suggestion\": \"s\"}]");

            Assert.AreEqual(5, result.Count);
            Assert.AreEqual(2, result.HighCount);
            Assert.AreEqual(1, result.MediumCount);
            Assert.AreEqual(1, result.LowCount);
            Assert.AreEqual(1, result.UnknownSeverityCount);
        }

        [Test]
        public void ReviewSeverity_Normalize_HandlesNullEmptyAndUnknown()
        {
            Assert.AreEqual(string.Empty, ReviewSeverity.Normalize(null));
            Assert.AreEqual(string.Empty, ReviewSeverity.Normalize("   "));
            Assert.AreEqual("待定", ReviewSeverity.Normalize(" 待定 "));
            Assert.AreEqual(3, ReviewSeverity.GetRank("待定"));
        }

        [Test]
        public void TryExtractJsonArrayText_StripsFenceAndExplanation()
        {
            string reply = "说明\n```json\n" + TwoIssuesJson + "\n```\n结尾";

            bool ok = ReviewResultParser.TryExtractJsonArrayText(reply, out string arrayText, out string error);

            Assert.IsTrue(ok, error);
            Assert.AreEqual(TwoIssuesJson, arrayText);
            Assert.IsNull(error);
        }

        [Test]
        public void TryExtractJsonArrayText_NoArray_ReturnsReadableError()
        {
            bool ok = ReviewResultParser.TryExtractJsonArrayText("纯文本回复", out string arrayText, out string error);

            Assert.IsFalse(ok);
            Assert.IsNull(arrayText);
            StringAssert.Contains("未找到 JSON 数组", error);
        }
    }
}
