using System.Collections.Generic;
using NUnit.Framework;
using UnityAiAssistant.Editor.Core;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>
    /// W5-03：模型返回的 tool call 模型与展示文案（ToolCall）测试——
    /// 单条 / 多条拼接、空列表、空参数、以及窗口状态行 / Console 日志 / 输出区摘要文案。
    /// </summary>
    public class ToolCallTests
    {
        private static ToolCall RenameCall()
        {
            return new ToolCall("call_0_abc", "rename_objects", "{\"keyword\":\"Cube\",\"prefix\":\"Prop_\"}");
        }

        [Test]
        public void Constructor_NormalizesNullsToEmpty()
        {
            ToolCall call = new ToolCall(null, null, null);

            Assert.AreEqual(string.Empty, call.Id);
            Assert.AreEqual(string.Empty, call.Name);
            Assert.AreEqual(string.Empty, call.ArgumentsJson);
            Assert.AreEqual("()", call.FormatInline());
        }

        [Test]
        public void FormatInline_ProducesNameAndArguments()
        {
            ToolCall call = RenameCall();

            Assert.AreEqual("rename_objects({\"keyword\":\"Cube\",\"prefix\":\"Prop_\"})", call.FormatInline());
        }

        [Test]
        public void FormatCallsInline_JoinsMultipleCallsWithSemicolon()
        {
            List<ToolCall> calls = new List<ToolCall>
            {
                RenameCall(),
                new ToolCall("call_1_def", "set_property", "{\"name\":\"Cube\",\"property\":\"static\",\"value\":\"true\"}")
            };

            Assert.AreEqual(
                "rename_objects({\"keyword\":\"Cube\",\"prefix\":\"Prop_\"})；" +
                "set_property({\"name\":\"Cube\",\"property\":\"static\",\"value\":\"true\"})",
                ToolCall.FormatCallsInline(calls));
        }

        [Test]
        public void FormatCallsInline_NullOrEmpty_ReturnsNone()
        {
            Assert.AreEqual("（无）", ToolCall.FormatCallsInline(null));
            Assert.AreEqual("（无）", ToolCall.FormatCallsInline(new List<ToolCall>()));
        }

        [Test]
        public void FormatCallsInline_NullEntry_ShowsPlaceholder()
        {
            List<ToolCall> calls = new List<ToolCall> { null, RenameCall() };

            Assert.AreEqual("（空）；rename_objects({\"keyword\":\"Cube\",\"prefix\":\"Prop_\"})", ToolCall.FormatCallsInline(calls));
        }

        [Test]
        public void FormatNames_JoinsNamesWithDunhao()
        {
            List<ToolCall> calls = new List<ToolCall>
            {
                RenameCall(),
                new ToolCall("call_1_def", "set_property", "{}")
            };

            Assert.AreEqual("rename_objects、set_property", ToolCall.FormatNames(calls));
            Assert.AreEqual("（无）", ToolCall.FormatNames(null));
            Assert.AreEqual("（无）", ToolCall.FormatNames(new List<ToolCall>()));
        }

        [Test]
        public void FormatSelectionStatus_SingleCall()
        {
            string status = ToolCall.FormatSelectionStatus(new List<ToolCall> { RenameCall() });

            Assert.AreEqual(
                "模型选择了 1 个工具调用（W5-03 仅展示，不执行）：rename_objects({\"keyword\":\"Cube\",\"prefix\":\"Prop_\"})",
                status);
        }

        [Test]
        public void FormatSelectionStatus_Empty_ReturnsNoToolCall()
        {
            Assert.AreEqual("模型没有返回 tool call。", ToolCall.FormatSelectionStatus(null));
            Assert.AreEqual("模型没有返回 tool call。", ToolCall.FormatSelectionStatus(new List<ToolCall>()));
        }

        [Test]
        public void FormatSelectionLog_ContainsCountAndCall()
        {
            string log = ToolCall.FormatSelectionLog(new List<ToolCall> { RenameCall() });

            Assert.AreEqual(
                "[工具选择] 模型返回 1 个 tool call：rename_objects({\"keyword\":\"Cube\",\"prefix\":\"Prop_\"})",
                log);
            Assert.AreEqual("[工具选择] 模型没有返回 tool call。", ToolCall.FormatSelectionLog(new List<ToolCall>()));
        }

        [Test]
        public void FormatSelectionOutputNotice_ContainsCountAndCall()
        {
            string notice = ToolCall.FormatSelectionOutputNotice(new List<ToolCall> { RenameCall() });

            Assert.AreEqual(
                "[工具选择] 模型选择了 1 个工具调用（W5-03 只展示，不执行）：rename_objects({\"keyword\":\"Cube\",\"prefix\":\"Prop_\"})",
                notice);
            Assert.AreEqual("[工具选择] 模型没有返回 tool call。", ToolCall.FormatSelectionOutputNotice(null));
        }

        [Test]
        public void FormatSelectionRequestLog_ContainsInstructionAndCounts()
        {
            string log = ToolCall.FormatSelectionRequestLog("把 Cube 改名", 4, 4823);

            StringAssert.Contains("[工具选择] 请求：附带 4 个工具定义（tools JSON 4823 字符）", log);
            StringAssert.Contains("指令：把 Cube 改名", log);
        }

        [Test]
        public void FormatNoToolCallStatus_UsesFinishReason()
        {
            string status = ToolCall.FormatNoToolCallStatus("stop");

            StringAssert.Contains("模型没有返回 tool call（finish_reason=stop）", status);
            StringAssert.Contains("原始回复见输出区", status);
        }

        [Test]
        public void FormatNoToolCallStatus_BlankFinishReason_UsesUnknown()
        {
            StringAssert.Contains("finish_reason=未知", ToolCall.FormatNoToolCallStatus(null));
            StringAssert.Contains("finish_reason=未知", ToolCall.FormatNoToolCallStatus("  "));
        }

        [Test]
        public void FormatNoToolCallLog_ContainsFinishReason()
        {
            Assert.AreEqual("[工具选择] 模型没有返回 tool call（finish_reason=stop）。", ToolCall.FormatNoToolCallLog("stop"));
        }

        [Test]
        public void FormatNoToolCallOutputNotice_ContainsFinishReason()
        {
            string notice = ToolCall.FormatNoToolCallOutputNotice("length");

            StringAssert.Contains("模型没有返回 tool call（finish_reason=length）", notice);
            StringAssert.Contains("以下为模型原始回复", notice);
        }

        [Test]
        public void FormatEmptyInstructionStatus_AsksForInstruction()
        {
            string status = ToolCall.FormatEmptyInstructionStatus();

            StringAssert.Contains("请先在上方输入框写下指令", status);
            StringAssert.Contains("把 Cube 改名", status);
        }

        [Test]
        public void FormatEmptyInstructionLog_AsksForInstruction()
        {
            Assert.AreEqual("[AI 助手] 工具选择：输入框为空，未发起请求。", ToolCall.FormatEmptyInstructionLog());
        }
    }
}
