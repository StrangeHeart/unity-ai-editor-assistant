using NUnit.Framework;
using UnityAiAssistant.Editor.Core;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>
    /// W3-03：System Prompt 常量内容与输出结构校验的纯逻辑测试。
    /// 真实效果（同一问题「有 / 无 System Prompt」各跑一次，输出结构是否更稳定）需在 Unity 窗口中手工对比，
    /// 见 docs/practice/ 的 W3-03 对比记录。
    /// </summary>
    public class SystemPromptTests
    {
        [Test]
        public void Default_ContainsRoleScopeConstraintsAndLanguage()
        {
            string prompt = SystemPrompt.Default;

            StringAssert.Contains("资深 Unity 工具工程师", prompt);
            StringAssert.Contains("Unity 2022.3", prompt);
            StringAssert.Contains("【回答范围】", prompt);
            StringAssert.Contains("【硬约束】", prompt);
            StringAssert.Contains("【输出格式】", prompt);
            StringAssert.Contains("不臆造 API", prompt);
            StringAssert.Contains("可直接编译", prompt);
            StringAssert.Contains("依赖", prompt);
            StringAssert.Contains("简体中文", prompt);
        }

        [Test]
        public void Default_ContainsFixedHeadingsInRequiredOrder()
        {
            string prompt = SystemPrompt.Default;

            int conclusionIndex = prompt.IndexOf(SystemPrompt.ConclusionHeading);
            int codeIndex = prompt.IndexOf(SystemPrompt.CodeHeading);
            int notesIndex = prompt.IndexOf(SystemPrompt.NotesHeading);

            Assert.GreaterOrEqual(conclusionIndex, 0, "缺少「## 结论」标题");
            Assert.Greater(codeIndex, conclusionIndex, "「## 代码」应排在「## 结论」之后");
            Assert.Greater(notesIndex, codeIndex, "「## 注意事项」应排在「## 代码」之后");
            StringAssert.Contains(SystemPrompt.CodeFence, prompt);
        }

        [Test]
        public void FindMissingSections_CompleteReply_ReturnsEmpty()
        {
            const string reply =
                "## 结论\n用 FindFirstObjectByType。\n## 代码\n```csharp\nvar x = 1;\n```\n## 注意事项\n仅限 Unity 2022.3。";

            Assert.IsTrue(SystemPrompt.HasExpectedStructure(reply));
            Assert.IsEmpty(SystemPrompt.FindMissingSections(reply));
        }

        [Test]
        public void FindMissingSections_MissingNotes_ReportsNotes()
        {
            const string reply = "## 结论\n可以。\n## 代码\n```csharp\nvar x = 1;\n```";

            Assert.IsFalse(SystemPrompt.HasExpectedStructure(reply));
            CollectionAssert.AreEqual(new[] { "注意事项" }, SystemPrompt.FindMissingSections(reply));
        }

        [Test]
        public void FindMissingSections_WrongOrder_ReportsOutOfOrderSection()
        {
            // 「## 代码」出现在「## 结论」前面：代码节顺序不对，应报告「代码」。
            const string reply = "## 代码\n```csharp\nvar x = 1;\n```\n## 结论\n可以。\n## 注意事项\n无。";

            CollectionAssert.AreEqual(new[] { "代码" }, SystemPrompt.FindMissingSections(reply));
        }

        [Test]
        public void FindMissingSections_NullOrEmpty_ReportsAllThreeSections()
        {
            CollectionAssert.AreEqual(new[] { "结论", "代码", "注意事项" }, SystemPrompt.FindMissingSections(null));
            CollectionAssert.AreEqual(new[] { "结论", "代码", "注意事项" }, SystemPrompt.FindMissingSections(string.Empty));
        }
    }
}
