using System.Collections.Generic;
using NUnit.Framework;
using UnityAiAssistant.Editor.Core;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>
    /// W5-04：工具执行结果（ToolExecutionResult）测试——
    /// 回传给模型的 tool 消息 JSON（ok / tool / message / affected、转义、失败不带 affected）、
    /// 窗口结果行、Console 日志与成功 / 失败统计。
    /// </summary>
    public class ToolExecutionResultTests
    {
        [Test]
        public void Ok_ToToolMessageContent_IncludesAffectedList()
        {
            ToolExecutionResult result = ToolExecutionResult.Ok(
                "call_0",
                "rename_objects",
                "已将 1 个物体改名：Cube → Prop_Cube。",
                new[] { "Prop_Cube" });

            Assert.AreEqual(
                "{\"ok\":true,\"tool\":\"rename_objects\",\"message\":\"已将 1 个物体改名：Cube → Prop_Cube。\",\"affected\":[\"Prop_Cube\"]}",
                result.ToToolMessageContent());
        }

        [Test]
        public void Ok_WithoutAffected_OmitsAffectedField()
        {
            ToolExecutionResult result = ToolExecutionResult.Ok("call_1", "set_property", "已把「Cube」的 static 设为 true。");

            Assert.AreEqual(
                "{\"ok\":true,\"tool\":\"set_property\",\"message\":\"已把「Cube」的 static 设为 true。\"}",
                result.ToToolMessageContent());
            Assert.IsNotNull(result.Affected);
            Assert.AreEqual(0, result.Affected.Count);
        }

        [Test]
        public void Fail_ToToolMessageContent_HasOkFalseAndNoAffected()
        {
            ToolExecutionResult result = ToolExecutionResult.Fail(
                "call_2",
                "rename_objects",
                "当前场景中没有名称包含「Cube」的物体（未做任何修改）。");

            Assert.IsFalse(result.Success);
            Assert.AreEqual(
                "{\"ok\":false,\"tool\":\"rename_objects\",\"message\":\"当前场景中没有名称包含「Cube」的物体（未做任何修改）。\"}",
                result.ToToolMessageContent());
            Assert.AreEqual(0, result.Affected.Count);
        }

        [Test]
        public void ToToolMessageContent_EscapesQuotesBackslashesAndNewlines()
        {
            ToolExecutionResult result = ToolExecutionResult.Ok(
                "call_0",
                "rename_objects",
                "第一行\n第二行 \"引号\" \\ 反斜杠",
                new[] { "A\"B", "C\\D" });

            string content = result.ToToolMessageContent();

            Assert.AreEqual(
                "{\"ok\":true,\"tool\":\"rename_objects\",\"message\":\"第一行\\n第二行 \\\"引号\\\" \\\\ 反斜杠\"," +
                "\"affected\":[\"A\\\"B\",\"C\\\\D\"]}",
                content);
        }

        [Test]
        public void Constructor_NullValues_NormalizeToEmpty()
        {
            ToolExecutionResult ok = ToolExecutionResult.Ok(null, null, null);
            ToolExecutionResult fail = ToolExecutionResult.Fail(null, null, null);

            Assert.AreEqual(string.Empty, ok.CallId);
            Assert.AreEqual(string.Empty, ok.ToolName);
            Assert.AreEqual(string.Empty, ok.Message);
            Assert.IsTrue(ok.Success);
            Assert.IsFalse(fail.Success);
            Assert.AreEqual("{\"ok\":true,\"tool\":\"\",\"message\":\"\"}", ok.ToToolMessageContent());
        }

        [Test]
        public void FormatLine_UsesCheckOrCrossPrefix()
        {
            ToolExecutionResult ok = ToolExecutionResult.Ok("call_0", "rename_objects", "已改名。");
            ToolExecutionResult fail = ToolExecutionResult.Fail("call_0", "rename_objects", "找不到物体（未做任何修改）。");

            Assert.AreEqual("✓ 已改名。", ok.FormatLine());
            Assert.AreEqual("✗ 找不到物体（未做任何修改）。", fail.FormatLine());
        }

        [Test]
        public void FormatLog_IncludesIndexToolNameAndMark()
        {
            ToolExecutionResult ok = ToolExecutionResult.Ok("call_0", "set_property", "已设置。");
            ToolExecutionResult fail = ToolExecutionResult.Fail("call_1", "add_component", "找不到组件。");

            Assert.AreEqual("[AI 操作] 执行 #1 set_property ✓：已设置。", ok.FormatLog(1));
            Assert.AreEqual("[AI 操作] 执行 #2 add_component ✗：找不到组件。", fail.FormatLog(2));
        }

        [Test]
        public void FormatSummary_CountsSuccessAndFailure()
        {
            List<ToolExecutionResult> results = new List<ToolExecutionResult>
            {
                ToolExecutionResult.Ok("call_0", "rename_objects", "ok"),
                ToolExecutionResult.Fail("call_1", "set_property", "fail"),
                ToolExecutionResult.Ok("call_2", "add_component", "ok")
            };

            Assert.AreEqual("成功 2 个，失败 1 个", ToolExecutionResult.FormatSummary(results));
        }

        [Test]
        public void FormatSummary_EmptyOrNull_ReturnsNotExecuted()
        {
            Assert.AreEqual("未执行", ToolExecutionResult.FormatSummary(null));
            Assert.AreEqual("未执行", ToolExecutionResult.FormatSummary(new List<ToolExecutionResult>()));
        }

        [Test]
        public void FormatSummary_SkipsNullEntries()
        {
            List<ToolExecutionResult> results = new List<ToolExecutionResult>
            {
                null,
                ToolExecutionResult.Fail("call_1", "set_property", "fail")
            };

            Assert.AreEqual("成功 0 个，失败 1 个", ToolExecutionResult.FormatSummary(results));
        }
    }
}
