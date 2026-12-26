using System.Collections.Generic;
using NUnit.Framework;
using UnityAiAssistant.Editor.Core;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>
    /// W3-05：输出区代码块解析（``` 围栏分段、语言标记、未闭合代码块、复制文案）的纯逻辑测试。
    /// 等宽字体渲染、复制按钮点击与剪贴板写入依赖 UnityEditor GUI，需在窗口里手工验收。
    /// </summary>
    public class CodeBlockParserTests
    {
        private const string StandardReply =
            "## 结论\n建议改用 FindFirstObjectByType。\n\n" +
            "## 代码\n\n" +
            "```csharp\n" +
            "public class Demo\n" +
            "{\n" +
            "    public void Run() { }\n" +
            "}\n" +
            "```\n\n" +
            "## 注意事项\n- Unity 2022.3 起可用。\n";

        [Test]
        public void Parse_NullOrEmpty_ReturnsEmptyList()
        {
            Assert.AreEqual(0, CodeBlockParser.Parse(null).Count);
            Assert.AreEqual(0, CodeBlockParser.Parse(string.Empty).Count);
        }

        [Test]
        public void Parse_PlainTextWithoutFence_ReturnsSingleTextSegment()
        {
            List<CodeBlockParser.OutputSegment> segments = CodeBlockParser.Parse("> 问题\n## 结论\n没有代码。\n");

            Assert.AreEqual(1, segments.Count);
            Assert.IsFalse(segments[0].IsCode);
            Assert.AreEqual("> 问题\n## 结论\n没有代码。\n", segments[0].Content);
        }

        [Test]
        public void Parse_StandardThreeSectionReply_SplitsTextAndClosedCsharpBlock()
        {
            List<CodeBlockParser.OutputSegment> segments = CodeBlockParser.Parse(StandardReply);

            Assert.AreEqual(3, segments.Count);

            Assert.IsFalse(segments[0].IsCode);
            StringAssert.Contains("## 结论", segments[0].Content);

            CodeBlockParser.OutputSegment code = segments[1];
            Assert.IsTrue(code.IsCode);
            Assert.IsTrue(code.IsClosed);
            Assert.AreEqual("csharp", code.Language);
            Assert.AreEqual("C#", CodeBlockParser.GetLanguageDisplayName(code.Language));
            Assert.AreEqual("public class Demo\n{\n    public void Run() { }\n}", code.Content);
            Assert.AreEqual(4, code.LineCount);
            Assert.IsFalse(segments[2].IsCode);
            StringAssert.Contains("## 注意事项", segments[2].Content);
        }

        [Test]
        public void Parse_CodeContent_DoesNotContainFenceOrLanguageOrCr()
        {
            List<CodeBlockParser.OutputSegment> blocks = CodeBlockParser.ExtractCodeBlocks(StandardReply);

            Assert.AreEqual(1, blocks.Count);
            StringAssert.DoesNotContain("```", blocks[0].Content);
            StringAssert.DoesNotContain("csharp", blocks[0].Content);
            StringAssert.DoesNotContain("\r", blocks[0].Content);
        }

        [Test]
        public void Parse_MultipleCodeBlocks_KeepsOrderAndCounts()
        {
            const string reply =
                "## 结论\n两段代码。\n## 代码\n```csharp\nA();\n```\n中间说明\n```json\n{\"a\":1}\n```\n## 注意事项\n- 无\n";

            List<CodeBlockParser.OutputSegment> segments = CodeBlockParser.Parse(reply);
            List<CodeBlockParser.OutputSegment> blocks = CodeBlockParser.ExtractCodeBlocks(reply);

            Assert.AreEqual(2, blocks.Count);
            Assert.AreEqual("A();", blocks[0].Content);
            Assert.AreEqual("csharp", blocks[0].Language);
            Assert.AreEqual("{\"a\":1}", blocks[1].Content);
            Assert.AreEqual("json", blocks[1].Language);
            Assert.AreEqual("JSON", CodeBlockParser.GetLanguageDisplayName(blocks[1].Language));

            // 文本-代码-文本-代码-文本：中间说明不能丢。
            Assert.AreEqual(5, segments.Count);
            Assert.IsFalse(segments[2].IsCode);
            StringAssert.Contains("中间说明", segments[2].Content);
            StringAssert.Contains("## 注意事项", segments[4].Content);
        }

        [Test]
        public void Parse_UnclosedCodeBlock_MarksOpenAndKeepsReceivedCode()
        {
            const string streaming = "## 代码\n```csharp\npublic class Demo\n{\n    public void Run()";

            List<CodeBlockParser.OutputSegment> blocks = CodeBlockParser.ExtractCodeBlocks(streaming);

            Assert.AreEqual(1, blocks.Count);
            Assert.IsFalse(blocks[0].IsClosed);
            Assert.AreEqual("public class Demo\n{\n    public void Run()", blocks[0].Content);
            Assert.AreEqual(3, blocks[0].LineCount);
        }

        [Test]
        public void Parse_OpeningFenceOnlyWithNewline_ProducesEmptyOpenBlock()
        {
            List<CodeBlockParser.OutputSegment> blocks = CodeBlockParser.ExtractCodeBlocks("## 代码\n```csharp\n");

            Assert.AreEqual(1, blocks.Count);
            Assert.AreEqual(string.Empty, blocks[0].Content);
            Assert.AreEqual(0, blocks[0].LineCount);
            Assert.IsFalse(blocks[0].IsClosed);
        }

        [Test]
        public void Parse_EmptyClosedCodeBlock_ProducesZeroLineClosedBlock()
        {
            List<CodeBlockParser.OutputSegment> blocks = CodeBlockParser.ExtractCodeBlocks("```csharp\n```\n");

            Assert.AreEqual(1, blocks.Count);
            Assert.AreEqual(string.Empty, blocks[0].Content);
            Assert.AreEqual(0, blocks[0].LineCount);
            Assert.IsTrue(blocks[0].IsClosed);
        }

        [Test]
        public void Parse_FenceWithoutLanguage_UsesEmptyLanguageAndCodeDisplayName()
        {
            List<CodeBlockParser.OutputSegment> blocks = CodeBlockParser.ExtractCodeBlocks("```\nx = 1;\n```");

            Assert.AreEqual(1, blocks.Count);
            Assert.AreEqual(string.Empty, blocks[0].Language);
            Assert.AreEqual("代码", CodeBlockParser.GetLanguageDisplayName(blocks[0].Language));
            Assert.AreEqual("x = 1;", blocks[0].Content);
            Assert.IsTrue(blocks[0].IsClosed);
        }

        [Test]
        public void Parse_CrlfInput_NormalizesCodeToLfAndParsesFence()
        {
            List<CodeBlockParser.OutputSegment> blocks = CodeBlockParser.ExtractCodeBlocks("说明\r\n```csharp\r\nline1\r\nline2\r\n```\r\n结尾\r\n");

            Assert.AreEqual(1, blocks.Count);
            Assert.AreEqual("line1\nline2", blocks[0].Content);
            StringAssert.DoesNotContain("\r", blocks[0].Content);
            Assert.IsTrue(blocks[0].IsClosed);
        }

        [Test]
        public void Parse_IndentedFenceAndLanguageCase_StillRecognized()
        {
            List<CodeBlockParser.OutputSegment> blocks = CodeBlockParser.ExtractCodeBlocks("  ```CS\n  var a = 1;\n  ```\n");

            Assert.AreEqual(1, blocks.Count);
            Assert.AreEqual("CS", blocks[0].Language);
            Assert.AreEqual("C#", CodeBlockParser.GetLanguageDisplayName(blocks[0].Language));
            Assert.AreEqual("  var a = 1;", blocks[0].Content);
            Assert.IsTrue(blocks[0].IsClosed);
        }

        [Test]
        public void Parse_InlineTripleBackticks_NotTreatedAsFence()
        {
            const string text = "把代码放在 ```csharp 代码块中，不要省略。\n这是普通说明。\n";

            List<CodeBlockParser.OutputSegment> segments = CodeBlockParser.Parse(text);

            Assert.AreEqual(1, segments.Count);
            Assert.IsFalse(segments[0].IsCode);
            Assert.AreEqual(text, segments[0].Content);
        }

        [Test]
        public void Parse_ClosingFenceWithTrailingText_DoesNotCloseBlock()
        {
            // 代码块内整行 ``` 后还有字符（如 ```csharp 说明）不算结束围栏，避免误切。
            const string text = "```csharp\na();\n```说明\n```\n";

            List<CodeBlockParser.OutputSegment> blocks = CodeBlockParser.ExtractCodeBlocks(text);

            Assert.AreEqual(1, blocks.Count);
            Assert.IsTrue(blocks[0].IsClosed);
            Assert.AreEqual("a();\n```说明", blocks[0].Content);
        }

        [Test]
        public void DescribeCodeBlocks_ReportsCountsAndClosedState()
        {
            Assert.AreEqual("未发现代码块", CodeBlockParser.DescribeCodeBlocks("只有文本"));

            Assert.AreEqual("共 1 个代码块（均已闭合），共 4 字符", CodeBlockParser.DescribeCodeBlocks("```csharp\na();\n```"));
            Assert.AreEqual("共 1 个代码块（其中 1 个未闭合），共 3 字符", CodeBlockParser.DescribeCodeBlocks("```csharp\nabc"));
            Assert.AreEqual("共 2 个代码块（其中 1 个未闭合），共 9 字符", CodeBlockParser.DescribeCodeBlocks("```csharp\nabcd\n```\n```json\n12345"));
            Assert.AreEqual("共 1 个代码块（均已闭合），共 4 字符", CodeBlockParser.DescribeCodeBlocks("前言\n```\n1234\n```\n后记"));
        }

        [Test]
        public void GetLanguageDisplayName_MapsAliasesAndFallsBackToOriginal()
        {
            Assert.AreEqual("C#", CodeBlockParser.GetLanguageDisplayName("cs"));
            Assert.AreEqual("C#", CodeBlockParser.GetLanguageDisplayName("c#"));
            Assert.AreEqual("C#", CodeBlockParser.GetLanguageDisplayName("CSharp"));
            Assert.AreEqual("代码", CodeBlockParser.GetLanguageDisplayName(null));
            Assert.AreEqual("代码", CodeBlockParser.GetLanguageDisplayName("   "));
            Assert.AreEqual("JSON", CodeBlockParser.GetLanguageDisplayName("json"));
            Assert.AreEqual("Shader", CodeBlockParser.GetLanguageDisplayName("hlsl"));
            Assert.AreEqual("python", CodeBlockParser.GetLanguageDisplayName(" python "));
        }

        [Test]
        public void FormatCodeBlockTitle_IncludesIndexLinesCharsAndClosedState()
        {
            CodeBlockParser.OutputSegment closed = new CodeBlockParser.OutputSegment
            {
                IsCode = true,
                Content = "line1\nline2",
                Language = "csharp",
                IsClosed = true,
                LineCount = 2,
            };
            CodeBlockParser.OutputSegment open = new CodeBlockParser.OutputSegment
            {
                IsCode = true,
                Content = "partial",
                Language = "",
                IsClosed = false,
                LineCount = 1,
            };

            Assert.AreEqual("C# 代码块 #2 · 2 行 · 11 字符", CodeBlockParser.FormatCodeBlockTitle(2, closed));
            Assert.AreEqual("代码 代码块 #1 · 1 行 · 7 字符 · 未闭合", CodeBlockParser.FormatCodeBlockTitle(1, open));
        }

        [Test]
        public void FormatCodeBlockTitle_InvalidArguments_Throw()
        {
            CodeBlockParser.OutputSegment text = new CodeBlockParser.OutputSegment { IsCode = false, Content = "x" };
            CodeBlockParser.OutputSegment code = new CodeBlockParser.OutputSegment { IsCode = true, Content = "x", Language = "", IsClosed = true, LineCount = 1 };

            Assert.Throws<System.ArgumentException>(() => CodeBlockParser.FormatCodeBlockTitle(1, text));
            Assert.Throws<System.ArgumentException>(() => CodeBlockParser.FormatCodeBlockTitle(1, null));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => CodeBlockParser.FormatCodeBlockTitle(0, code));
        }

        [Test]
        public void Parse_CodeContainingHeadingLikeText_StaysInsideCodeBlock()
        {
            // 代码/字符串里出现 ## 结论 不应把文本切出去；只有围栏决定分段。
            const string reply = "```csharp\nvar s = \"## 结论\";\n```\n## 注意事项\n- a\n";

            List<CodeBlockParser.OutputSegment> segments = CodeBlockParser.Parse(reply);

            Assert.AreEqual(2, segments.Count);
            Assert.IsTrue(segments[0].IsCode);
            Assert.AreEqual("var s = \"## 结论\";", segments[0].Content);
            StringAssert.Contains("## 注意事项", segments[1].Content);
        }
    }
}
