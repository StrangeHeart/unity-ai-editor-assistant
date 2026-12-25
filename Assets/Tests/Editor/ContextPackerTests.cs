using System;
using NUnit.Framework;
using UnityAiAssistant.Editor.Core;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>
    /// W3-04：上下文打包（ContextPacker）的纯逻辑测试——路径判断、预算截断、token 粗估、user message 拼接与用量文案。
    /// 真实链路（Project 窗口选中 .cs → TryReadSelectedScript 读盘 → 模型回答引用真实类名 / 方法）依赖编辑器状态与网络，
    /// 需在 Unity 窗口中手工验收，见 Console 的 [AI 助手] 上下文打包日志。
    /// </summary>
    public class ContextPackerTests
    {
        [TestCase("Assets/Editor/Core/LLMClient.cs", true)]
        [TestCase("Assets/Editor/Tools/MyTool.CS", true)]
        [TestCase("Assets/Editor/Core/LLMClient.txt", false)]
        [TestCase("Assets/Editor/Core", false)]
        [TestCase("", false)]
        [TestCase(null, false)]
        public void IsCSharpScriptPath_MatchesOnlyCsExtension(string path, bool expected)
        {
            Assert.AreEqual(expected, ContextPacker.IsCSharpScriptPath(path));
        }

        [TestCase(0, 0)]
        [TestCase(1, 1)]
        [TestCase(2, 1)]
        [TestCase(3, 2)]
        [TestCase(8000, 4000)]
        public void EstimateTokens_ConvertsCharsWithCeiling(int chars, int expectedTokens)
        {
            Assert.AreEqual(expectedTokens, ContextPacker.EstimateTokens(chars));
        }

        [Test]
        public void Pack_UnderLimit_KeepsFullContentWithoutTruncation()
        {
            const string source = "public class Demo { }";

            ContextPacker.PackedScript script = ContextPacker.Pack("Assets/Demo.cs", source);

            Assert.AreEqual(source, script.Content);
            Assert.AreEqual(source.Length, script.OriginalChars);
            Assert.AreEqual(source.Length, script.UsedChars);
            Assert.AreEqual(ContextPacker.MaxScriptChars, script.MaxChars);
            Assert.AreEqual(0, script.OmittedChars);
            Assert.IsFalse(script.Truncated);
            Assert.AreEqual(ContextPacker.EstimateTokens(source.Length), script.EstimatedTokens);
        }

        [Test]
        public void Pack_ExactlyAtLimit_IsNotTruncated()
        {
            string source = new string('a', ContextPacker.MaxScriptChars);

            ContextPacker.PackedScript script = ContextPacker.Pack("Assets/Exact.cs", source);

            Assert.AreEqual(ContextPacker.MaxScriptChars, script.UsedChars);
            Assert.AreEqual(0, script.OmittedChars);
            Assert.IsFalse(script.Truncated);
        }

        [Test]
        public void Pack_OverLimit_TruncatesToBudgetAndCountsOmittedChars()
        {
            // 无换行的 9,000 字符：找不到换行可回退，直接截到上限 8,000。
            string source = new string('a', ContextPacker.MaxScriptChars + 1000);

            ContextPacker.PackedScript script = ContextPacker.Pack("Assets/Big.cs", source);

            Assert.IsTrue(script.Truncated);
            Assert.AreEqual(ContextPacker.MaxScriptChars, script.UsedChars);
            Assert.AreEqual(source.Length, script.OriginalChars);
            Assert.AreEqual(1000, script.OmittedChars);
            Assert.AreEqual(source.Substring(0, ContextPacker.MaxScriptChars), script.Content);
        }

        [Test]
        public void Pack_OverLimit_PrefersLineBoundary()
        {
            // 每行 11 字符（含换行），900 行共 9,900 字符：截断后应保留完整行，以换行结尾。
            const string line = "0123456789\n";
            string source = string.Concat(System.Linq.Enumerable.Repeat(line, 900));

            ContextPacker.PackedScript script = ContextPacker.Pack("Assets/Lines.cs", source, maxChars: ContextPacker.MaxScriptChars);

            Assert.IsTrue(script.Truncated);
            Assert.LessOrEqual(script.UsedChars, ContextPacker.MaxScriptChars);
            Assert.GreaterOrEqual(script.UsedChars, ContextPacker.MaxScriptChars / 2);
            StringAssert.EndsWith("\n", script.Content);
            Assert.AreEqual(source.Substring(0, script.UsedChars), script.Content);
            Assert.AreEqual(source.Length - script.UsedChars, script.OmittedChars);
            Assert.AreEqual(script.UsedChars % line.Length, 0);
        }

        [Test]
        public void Pack_NewLineTooEarly_DoesNotCutContentTooShort()
        {
            // 换行出现在预算的 1/4 之前：不允许回退到换行，否则只保留了很少内容，应仍截到上限。
            string source = "a\n" + new string('b', 98);

            ContextPacker.PackedScript script = ContextPacker.Pack("Assets/EarlyNewLine.cs", source, maxChars: 50);

            Assert.IsTrue(script.Truncated);
            Assert.AreEqual(50, script.UsedChars);
            Assert.AreEqual(50, script.OmittedChars);
            Assert.AreEqual(source.Substring(0, 50), script.Content);
        }

        [Test]
        public void Pack_EmptySource_ReturnsEmptyWithoutTruncation()
        {
            ContextPacker.PackedScript script = ContextPacker.Pack("Assets/Empty.cs", null);

            Assert.AreEqual(string.Empty, script.Content);
            Assert.AreEqual(0, script.UsedChars);
            Assert.IsFalse(script.Truncated);
            Assert.AreEqual(0, script.EstimatedTokens);
        }

        [Test]
        public void Pack_InvalidArguments_Throw()
        {
            Assert.Throws<ArgumentException>(() => ContextPacker.Pack("", "class A { }"));
            Assert.Throws<ArgumentOutOfRangeException>(() => ContextPacker.Pack("Assets/A.cs", "class A { }", maxChars: 0));
        }

        [Test]
        public void BuildUserMessage_PutsScriptBeforeQuestionAndUsesCSharpFence()
        {
            const string source = "public class Demo { public void Run() { } }";
            ContextPacker.PackedScript script = ContextPacker.Pack("Assets/Editor/Demo.cs", source);

            string message = ContextPacker.BuildUserMessage(script, "这个类有哪些方法？");

            StringAssert.Contains(ContextPacker.SelectedScriptHeader + "Assets/Editor/Demo.cs", message);
            StringAssert.Contains("```csharp\n" + source + "\n```", message);
            StringAssert.Contains(ContextPacker.QuestionHeader + "\n这个类有哪些方法？", message);
            StringAssert.Contains("真实存在的类名、方法名与字段名", message);
            Assert.Less(message.IndexOf(source, StringComparison.Ordinal), message.IndexOf("这个类有哪些方法？", StringComparison.Ordinal));
            StringAssert.DoesNotContain("已截断", message);
        }

        [Test]
        public void BuildUserMessage_Truncated_AddsTruncationNoticeInHeaderAndCodeBlock()
        {
            string source = new string('x', 9000);
            ContextPacker.PackedScript script = ContextPacker.Pack("Assets/Editor/Big.cs", source);

            string message = ContextPacker.BuildUserMessage(script, "帮我看看有没有问题");

            StringAssert.Contains("已截断 1,000 字符", message);
            StringAssert.Contains("后续内容未提供", message);
            StringAssert.Contains(ContextPacker.TruncatedCodeCommentPrefix, message);
            StringAssert.Contains("剩余 1,000 字符未发送", message);
            StringAssert.Contains("【问题】\n帮我看看有没有问题", message);
        }

        [Test]
        public void BuildUserMessage_TrimsQuestionAndHandlesNullQuestion()
        {
            ContextPacker.PackedScript script = ContextPacker.Pack("Assets/Editor/Demo.cs", "class A { }");

            StringAssert.EndsWith("【问题】\n解释一下", ContextPacker.BuildUserMessage(script, "  解释一下  "));
            StringAssert.EndsWith("【问题】\n", ContextPacker.BuildUserMessage(script, null));
        }

        [Test]
        public void FormatUsage_Untruncated_ShowsUsedAndMaxCharsWithTokenEstimate()
        {
            ContextPacker.PackedScript script = ContextPacker.Pack("Assets/Editor/Demo.cs", new string('a', 1000));

            string usage = ContextPacker.FormatUsage(script);

            Assert.AreEqual("1,000 / 8,000 字符（约 500 tokens）", usage);
        }

        [Test]
        public void FormatUsage_Truncated_AlsoReportsOriginalAndOmittedChars()
        {
            ContextPacker.PackedScript script = ContextPacker.Pack("Assets/Editor/Big.cs", new string('a', 9000));

            string usage = ContextPacker.FormatUsage(script);

            StringAssert.Contains("8,000 / 8,000 字符（约 4,000 tokens）", usage);
            StringAssert.Contains("原文 9,000 字符，已截断 1,000 字符", usage);
        }

        [Test]
        public void EstimateInputTokens_SumsSystemPromptScriptAndQuestion()
        {
            ContextPacker.PackedScript script = ContextPacker.Pack("Assets/Editor/Demo.cs", new string('a', 100));

            // 643 + 100 + 7 = 750 字符 → 向上取整 375 tokens。
            Assert.AreEqual(375, ContextPacker.EstimateInputTokens(643, script, "问题七个字符？"));
            Assert.AreEqual(0, ContextPacker.EstimateInputTokens(0, null, null));
        }
    }
}
