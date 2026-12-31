using System.Collections.Generic;
using NUnit.Framework;
using UnityAiAssistant.Editor.Core;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>
    /// W5-04：工具调用多轮对话消息（ToolConversation）与 AI 操作文案（ToolAgentPrompt）测试——
    /// messages JSON 结构（system / user / assistant(tool_calls) / tool）、arguments 字符串转义、
    /// id 兜底、system 覆盖（强制总结轮）、确认框文案与状态 / 日志文案。
    /// </summary>
    public class ToolConversationTests
    {
        private const string RenameArguments = "{\"keyword\":\"Cube\",\"prefix\":\"Prop_\"}";

        private static ToolCall RenameCall(string id = "call_0_abc")
        {
            return new ToolCall(id, "rename_objects", RenameArguments);
        }

        // ---------- 消息拼装 ----------

        [Test]
        public void Constructor_WithSystemAndInstruction_BuildsSystemThenUser()
        {
            ToolConversation conversation = new ToolConversation("你是助手", "把 Cube 改名");

            Assert.AreEqual(2, conversation.MessageCount);
            Assert.AreEqual(
                "[{\"role\":\"system\",\"content\":\"你是助手\"},{\"role\":\"user\",\"content\":\"把 Cube 改名\"}]",
                conversation.ToMessagesJson());
        }

        [Test]
        public void Constructor_BlankSystem_OmitsSystemMessage()
        {
            ToolConversation conversation = new ToolConversation("   ", "把 Cube 改名");

            Assert.AreEqual(1, conversation.MessageCount);
            Assert.AreEqual("[{\"role\":\"user\",\"content\":\"把 Cube 改名\"}]", conversation.ToMessagesJson());
        }

        [Test]
        public void AddAssistantToolCalls_BuildsAssistantMessageWithToolCallsArray()
        {
            ToolConversation conversation = new ToolConversation("sys", "给 Cube 加前缀");
            conversation.AddAssistantToolCalls(string.Empty, new[] { RenameCall() });

            Assert.AreEqual(3, conversation.MessageCount);
            Assert.AreEqual(
                "[{\"role\":\"system\",\"content\":\"sys\"},{\"role\":\"user\",\"content\":\"给 Cube 加前缀\"}," +
                "{\"role\":\"assistant\",\"content\":\"\",\"tool_calls\":[{\"id\":\"call_0_abc\",\"type\":\"function\"," +
                "\"function\":{\"name\":\"rename_objects\",\"arguments\":\"{\\\"keyword\\\":\\\"Cube\\\",\\\"prefix\\\":\\\"Prop_\\\"}\"}}]}]",
                conversation.ToMessagesJson());
        }

        [Test]
        public void AddAssistantToolCalls_KeepsNonEmptyContentAndMultipleCallsInOrder()
        {
            ToolConversation conversation = new ToolConversation("sys", "改名并设 static");
            conversation.AddAssistantToolCalls("好的，我来处理。", new[]
            {
                RenameCall("call_a"),
                new ToolCall("call_b", "set_property", "{\"name\":\"Cube\",\"property\":\"static\",\"value\":\"true\"}")
            });

            string json = conversation.ToMessagesJson();

            StringAssert.Contains("\"role\":\"assistant\",\"content\":\"好的，我来处理。\",\"tool_calls\":[", json);
            StringAssert.Contains("\"id\":\"call_a\"", json);
            StringAssert.Contains("\"id\":\"call_b\"", json);
            Assert.IsTrue(json.IndexOf("call_a", System.StringComparison.Ordinal) < json.IndexOf("call_b", System.StringComparison.Ordinal));
        }

        [Test]
        public void AddAssistantToolCalls_EmptyArguments_BecomesEmptyObject()
        {
            ToolConversation conversation = new ToolConversation("sys", "指令");
            conversation.AddAssistantToolCalls(string.Empty, new[] { new ToolCall("call_0", "rename_objects", string.Empty) });

            StringAssert.Contains("\"arguments\":\"{}\"", conversation.ToMessagesJson());
        }

        [Test]
        public void AddToolResult_BuildsToolMessageWithCallIdAndEscapedContent()
        {
            ToolConversation conversation = new ToolConversation("sys", "改名");
            conversation.AddToolResult("call_0_abc", "{\"ok\":true,\"tool\":\"rename_objects\"}");

            StringAssert.EndsWith(
                ",{\"role\":\"tool\",\"tool_call_id\":\"call_0_abc\",\"content\":\"{\\\"ok\\\":true,\\\"tool\\\":\\\"rename_objects\\\"}\"}]",
                conversation.ToMessagesJson());
        }

        [Test]
        public void EffectiveCallId_UsesIdOrFallbackIndex()
        {
            Assert.AreEqual("call_xyz", ToolConversation.EffectiveCallId(new ToolCall("call_xyz", "rename_objects", "{}"), 0));
            Assert.AreEqual("call_xyz", ToolConversation.EffectiveCallId(new ToolCall("  call_xyz  ", "rename_objects", "{}"), 0));
            Assert.AreEqual("call_1", ToolConversation.EffectiveCallId(new ToolCall(string.Empty, "rename_objects", "{}"), 0));
            Assert.AreEqual("call_3", ToolConversation.EffectiveCallId(null, 2));
        }

        [Test]
        public void BuildAssistantToolCallsMessage_NullCalls_ProducesEmptyArray()
        {
            string message = ToolConversation.BuildAssistantToolCallsMessage(null, null);

            Assert.AreEqual("{\"role\":\"assistant\",\"content\":\"\",\"tool_calls\":[]}", message);
        }

        [Test]
        public void BuildAssistantToolCallsMessage_NullCallEntry_ProducesPlaceholderWithFallbackId()
        {
            string message = ToolConversation.BuildAssistantToolCallsMessage("", new ToolCall[] { null });

            StringAssert.Contains("\"id\":\"call_1\"", message);
            StringAssert.Contains("\"name\":\"\"", message);
            StringAssert.Contains("\"arguments\":\"{}\"", message);
        }

        [Test]
        public void ToMessagesJson_WithSystemOverride_ReplacesSystemMessage()
        {
            ToolConversation conversation = new ToolConversation("旧 system", "改名");
            conversation.AddAssistantToolCalls(string.Empty, new[] { RenameCall() });

            string json = conversation.ToMessagesJson("新 system");

            StringAssert.StartsWith("[{\"role\":\"system\",\"content\":\"新 system\"},{\"role\":\"user\",\"content\":\"改名\"}", json);
            Assert.IsFalse(json.Contains("旧 system"));
        }

        [Test]
        public void ToMessagesJson_SystemOverrideOnBlankSystem_AddsSystemAtFront()
        {
            ToolConversation conversation = new ToolConversation(string.Empty, "改名");

            string json = conversation.ToMessagesJson("新 system");

            Assert.AreEqual("[{\"role\":\"system\",\"content\":\"新 system\"},{\"role\":\"user\",\"content\":\"改名\"}]", json);
        }

        [Test]
        public void FullTwoRoundConversation_HasExpectedMessageRolesInOrder()
        {
            ToolConversation conversation = new ToolConversation(ToolAgentPrompt.SystemPrompt, "给所有 Cube 加 Prop_ 前缀");
            conversation.AddAssistantToolCalls(string.Empty, new[] { RenameCall("call_0") });
            conversation.AddToolResult("call_0", ToolExecutionResult.Ok("call_0", "rename_objects", "已改名。", new[] { "Prop_Cube" }).ToToolMessageContent());

            string json = conversation.ToMessagesJson();

            int systemIndex = json.IndexOf("\"role\":\"system\"", System.StringComparison.Ordinal);
            int userIndex = json.IndexOf("\"role\":\"user\"", System.StringComparison.Ordinal);
            int assistantIndex = json.IndexOf("\"role\":\"assistant\"", System.StringComparison.Ordinal);
            int toolIndex = json.IndexOf("\"role\":\"tool\"", System.StringComparison.Ordinal);
            Assert.IsTrue(systemIndex >= 0 && systemIndex < userIndex && userIndex < assistantIndex && assistantIndex < toolIndex);
            Assert.AreEqual(4, conversation.MessageCount);
        }

        [Test]
        public void Quote_EscapesSpecialCharacters()
        {
            Assert.AreEqual("\"a\\\"b\\\\c\\nd\"", ToolConversation.Quote("a\"b\\c\nd"));
            Assert.AreEqual("\"\"", ToolConversation.Quote(null));
        }

        // ---------- ToolAgentPrompt 文案 ----------

        [Test]
        public void SystemPrompt_MentionsContinueAndSummarize()
        {
            StringAssert.Contains("继续调用工具", ToolAgentPrompt.SystemPrompt);
            StringAssert.Contains("不要编造工具名或参数", ToolAgentPrompt.SystemPrompt);
            StringAssert.Contains("总结", ToolAgentPrompt.SystemPrompt);
            StringAssert.Contains("不要再调用任何工具", ToolAgentPrompt.SummaryInstruction);
            Assert.AreEqual(3, ToolAgentPrompt.MaxToolRounds);
        }

        [Test]
        public void SystemPrompt_GuardsAmbiguousInstructions()
        {
            // W5-05：模糊 / 错误指令护栏——没有明确对象或工具做不了时不要猜、不要调工具，直接请用户补充。
            StringAssert.Contains("如果指令模糊", ToolAgentPrompt.SystemPrompt);
            StringAssert.Contains("不要猜测", ToolAgentPrompt.SystemPrompt);
            StringAssert.Contains("不要调用工具", ToolAgentPrompt.SystemPrompt);
            StringAssert.Contains("请用户补充明确信息", ToolAgentPrompt.SystemPrompt);
        }

        [Test]
        public void CompletedStatus_WithFailures_ReportsSuccessAndFailedCounts()
        {
            // 没有失败调用时保持 W5-04 的原文案。
            Assert.AreEqual(
                "AI 操作完成：共 2 轮模型请求，执行 1 个工具调用（可 Ctrl+Z 撤销）。",
                ToolAgentPrompt.FormatCompletedStatus(2, 1));
            Assert.AreEqual("[AI 操作] 完成：共 3 轮模型请求，执行 2 个工具调用。", ToolAgentPrompt.FormatCompletedLog(3, 2));

            // W5-05：有失败调用时明确写成功 / 失败个数与「失败调用未修改场景」。
            string status = ToolAgentPrompt.FormatCompletedStatus(2, 1, 1);
            StringAssert.Contains("成功 0 个", status);
            StringAssert.Contains("失败 1 个", status);
            StringAssert.Contains("失败调用未修改场景", status);
            StringAssert.Contains("成功的改动可 Ctrl+Z 撤销", status);
            StringAssert.Contains("成功 2 个，失败 1 个", ToolAgentPrompt.FormatCompletedStatus(4, 3, 1));
            StringAssert.Contains("成功 1 个，失败 2 个", ToolAgentPrompt.FormatCompletedLog(3, 3, 2));
        }

        [Test]
        public void FormatConfirmMessage_ListsCallsAndUndoHint()
        {
            List<ToolCall> calls = new List<ToolCall>
            {
                RenameCall(),
                new ToolCall("call_1", "set_property", "{\"name\":\"Cube\",\"property\":\"static\",\"value\":\"true\"}")
            };

            string message = ToolAgentPrompt.FormatConfirmMessage(calls, 2);

            StringAssert.Contains("AI 准备执行 2 个工具调用（第 2 轮）", message);
            StringAssert.Contains("1. rename_objects", message);
            StringAssert.Contains("参数：{\"keyword\":\"Cube\",\"prefix\":\"Prop_\"}", message);
            StringAssert.Contains("2. set_property", message);
            StringAssert.Contains("Ctrl+Z 撤销", message);
        }

        [Test]
        public void FormatConfirmMessage_EmptyArguments_ShowsEmptyObject()
        {
            string message = ToolAgentPrompt.FormatConfirmMessage(new[] { new ToolCall("call_0", "rename_objects", string.Empty) }, 1);

            StringAssert.Contains("参数：{}", message);
        }

        [Test]
        public void FormatConfirmMessage_NullList_ShowsZeroCount()
        {
            string message = ToolAgentPrompt.FormatConfirmMessage(null, 1);

            StringAssert.Contains("AI 准备执行 0 个工具调用（第 1 轮）", message);
        }

        [Test]
        public void StatusAndLogTexts_AreConsistent()
        {
            Assert.AreEqual("已取消执行：未对场景做任何修改。", ToolAgentPrompt.FormatConfirmCancelledStatus());
            Assert.AreEqual("[AI 操作] 用户取消执行（第 2 轮），场景未修改。", ToolAgentPrompt.FormatConfirmCancelledLog(2));
            Assert.AreEqual("AI 操作已停止。", ToolAgentPrompt.FormatStoppedStatus());
            StringAssert.Contains("未执行任何工具调用", ToolAgentPrompt.FormatStoppedOutputNotice(0));
            StringAssert.Contains("保留在场景中", ToolAgentPrompt.FormatStoppedOutputNotice(2));
            StringAssert.Contains("共 3 轮模型请求", ToolAgentPrompt.FormatCompletedStatus(3, 2));
            StringAssert.Contains("执行 2 个工具调用", ToolAgentPrompt.FormatCompletedStatus(3, 2));
            StringAssert.Contains("3 轮", ToolAgentPrompt.FormatRoundLimitStatus());
            StringAssert.Contains("finish_reason=stop", ToolAgentPrompt.FormatNoToolCallStatus("stop"));
            StringAssert.Contains("finish_reason=未知", ToolAgentPrompt.FormatNoToolCallLog(null));
            StringAssert.Contains("最多 3 轮", ToolAgentPrompt.FormatRequestLog("指令", 4, 4026));
            StringAssert.Contains("messages 4 条", ToolAgentPrompt.FormatRoundRequestLog(2, 4));
            StringAssert.Contains("等待确认", ToolAgentPrompt.FormatPendingConfirmStatus(new[] { RenameCall() }, 1));
            StringAssert.Contains("1 个工具", ToolAgentPrompt.FormatPendingConfirmStatus(new[] { RenameCall() }, 1));
        }
    }
}
