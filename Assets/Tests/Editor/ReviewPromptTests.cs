using System;
using NUnit.Framework;
using UnityAiAssistant.Editor.Core;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>
    /// W4-02：审查 Prompt（ReviewPrompt）的纯逻辑测试——
    /// 固定审查项、Schema 字段与规则、示例可解析、user message 拼接（带行号全文与行号引用说明）。
    /// 真实模型输出质量（是否稳定返回 JSON 数组）需在 Unity 窗口对选中脚本发起审查验收，见 docs/practice/W4-02-review-schema-notes.md。
    /// </summary>
    public class ReviewPromptTests
    {
        [Test]
        public void System_ContainsRoleAndAllSixReviewCategories()
        {
            string prompt = ReviewPrompt.System;

            StringAssert.Contains("资深 Unity 客户端工程师", prompt);
            StringAssert.Contains("Unity 2022.3", prompt);
            StringAssert.Contains("【审查项】", prompt);
            foreach (string category in ReviewPrompt.ReviewCategories)
            {
                StringAssert.Contains(category, prompt, "审查 Prompt 缺少审查项：" + category);
            }
        }

        [Test]
        public void ReviewCategories_AreFixedSixItemsInOrder()
        {
            CollectionAssert.AreEqual(
                new[] { "GC/内存", "空引用", "性能", "命名与可读性", "Unity 生命周期", "热更边界" },
                ReviewPrompt.ReviewCategories);
        }

        [Test]
        public void System_ContainsRequiredSchemaFieldsAndJsonArrayRules()
        {
            string prompt = ReviewPrompt.System;

            StringAssert.Contains("\"" + ReviewPrompt.FieldLine + "\"", prompt);
            StringAssert.Contains("\"" + ReviewPrompt.FieldSeverity + "\"", prompt);
            StringAssert.Contains("\"" + ReviewPrompt.FieldIssue + "\"", prompt);
            StringAssert.Contains("\"" + ReviewPrompt.FieldSuggestion + "\"", prompt);
            StringAssert.Contains("只输出一个 JSON 数组", prompt);
            StringAssert.Contains("不要输出 ``` 代码围栏", prompt);
            StringAssert.Contains("没有问题时只输出：[]", prompt);
            StringAssert.Contains("最多 " + ReviewPrompt.MaxIssues + " 条", prompt);
        }

        [Test]
        public void System_RequiresConfidenceLineNumbersAndSeverityValues()
        {
            string prompt = ReviewPrompt.System;

            StringAssert.Contains("只报告有把握的问题", prompt);
            StringAssert.Contains("不得编造不存在的行号", prompt);
            StringAssert.Contains("从高到低排序", prompt);
            StringAssert.Contains("\"高\"、\"中\"、\"低\"", prompt);
            StringAssert.Contains("热更程序集", prompt);
        }

        [Test]
        public void SampleOutput_ParsesAsSingleCompleteIssue()
        {
            CodeReviewResult result = ReviewResultParser.Parse(ReviewPrompt.SampleOutput);

            Assert.IsTrue(result.IsSuccess, "示例输出应能被解析器解析成功，失败原因：" + result.Error);
            Assert.AreEqual(1, result.Count);
            Assert.AreEqual(0, result.InvalidItemCount);
            ReviewIssue issue = result.Issues[0];
            Assert.AreEqual(8, issue.Line);
            Assert.AreEqual(ReviewSeverity.Low, issue.Severity);
            Assert.IsNotEmpty(issue.Issue);
            Assert.IsNotEmpty(issue.Suggestion);
        }

        [Test]
        public void BuildUserMessage_ContainsPathLineCountAndNumberedContent()
        {
            ScriptReviewInput.ReviewInput input =
                ScriptReviewInput.Prepare("Assets/Scripts/Test/Demo.cs", "using UnityEngine;\nclass Demo {}\n");

            string message = ReviewPrompt.BuildUserMessage(input);

            StringAssert.Contains("共 2 行", message);
            StringAssert.Contains("行号", message);
            StringAssert.Contains("Assets/Scripts/Test/Demo.cs", message);
            StringAssert.Contains("1 | using UnityEngine;", message);
            StringAssert.Contains("2 | class Demo {}", message);
        }

        [Test]
        public void BuildUserMessage_DoesNotTruncateLongScript()
        {
            // W4-01 约定审查输入不截断：带行号全文都要进入 user message。
            string source = new string('a', ContextPacker.MaxScriptChars + 500);
            ScriptReviewInput.ReviewInput input = ScriptReviewInput.Prepare("Assets/Editor/Long.cs", source);

            string message = ReviewPrompt.BuildUserMessage(input);

            StringAssert.Contains(input.NumberedContent, message);
            Assert.Greater(message.Length, ContextPacker.MaxScriptChars);
        }

        [Test]
        public void BuildUserMessage_NullInput_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => ReviewPrompt.BuildUserMessage(null));
        }
    }
}
