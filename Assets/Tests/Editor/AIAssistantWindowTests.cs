using NUnit.Framework;
using UnityAiAssistant.Editor.Core;
using UnityEditor;
using UnityAiAssistant.Editor.UI;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>
    /// W3-02：AI 助手主按钮状态机（发送 / 停止 / 正在停止…）与停止提示文案的纯逻辑测试。
    /// 真实链路（点击停止 → 下一帧 Abort UnityWebRequest → 1 秒内结束 → 保留已输出内容 → 可再次发送）
    /// 依赖 UnityWebRequest 与编辑器帧循环，需在 Unity 窗口中手工验收，耗时见 Console 的 [AI 助手] 日志。
    /// </summary>
    public class AIAssistantWindowTests
    {
        [Test]
        public void GetPrimaryButtonState_IdleWithInput_ShowsEnabledSend()
        {
            AIAssistantWindow.PrimaryButtonState state = AIAssistantWindow.GetPrimaryButtonState(isSending: false, stopRequested: false, hasInput: true);

            Assert.AreEqual("发送", state.Label);
            Assert.IsTrue(state.Enabled);
            Assert.AreEqual(AIAssistantWindow.PrimaryButtonAction.Send, state.Action);
        }

        [Test]
        public void GetPrimaryButtonState_IdleWithoutInput_DisablesSend()
        {
            AIAssistantWindow.PrimaryButtonState state = AIAssistantWindow.GetPrimaryButtonState(isSending: false, stopRequested: false, hasInput: false);

            Assert.AreEqual("发送", state.Label);
            Assert.IsFalse(state.Enabled);
            Assert.AreEqual(AIAssistantWindow.PrimaryButtonAction.Send, state.Action);
        }

        [Test]
        public void GetPrimaryButtonState_Sending_ShowsEnabledStop()
        {
            AIAssistantWindow.PrimaryButtonState state = AIAssistantWindow.GetPrimaryButtonState(isSending: true, stopRequested: false, hasInput: true);

            Assert.AreEqual("停止", state.Label);
            Assert.IsTrue(state.Enabled);
            Assert.AreEqual(AIAssistantWindow.PrimaryButtonAction.Stop, state.Action);
        }

        [Test]
        public void GetPrimaryButtonState_SendingWithEmptyInput_StillShowsEnabledStop()
        {
            // 请求中即使输入框已空，也必须能点「停止」。
            AIAssistantWindow.PrimaryButtonState state = AIAssistantWindow.GetPrimaryButtonState(isSending: true, stopRequested: false, hasInput: false);

            Assert.AreEqual("停止", state.Label);
            Assert.IsTrue(state.Enabled);
            Assert.AreEqual(AIAssistantWindow.PrimaryButtonAction.Stop, state.Action);
        }

        [Test]
        public void GetPrimaryButtonState_StopAlreadyRequested_ShowsDisabledStopping()
        {
            AIAssistantWindow.PrimaryButtonState state = AIAssistantWindow.GetPrimaryButtonState(isSending: true, stopRequested: true, hasInput: true);

            Assert.AreEqual("正在停止…", state.Label);
            Assert.IsFalse(state.Enabled);
            Assert.AreEqual(AIAssistantWindow.PrimaryButtonAction.None, state.Action);
        }

        [Test]
        public void FormatStoppedMessage_WithContent_ReportsKeptCharacterCount()
        {
            string message = AIAssistantWindow.FormatStoppedMessage(42);

            StringAssert.Contains("已保留已输出内容（42 字符）", message);
        }

        [Test]
        public void FormatStoppedMessage_WithoutContent_SaysNoContentReceived()
        {
            string message = AIAssistantWindow.FormatStoppedMessage(0);

            StringAssert.Contains("尚未收到回复内容", message);
        }

        [Test]
        public void FormatContextLog_UntruncatedScript_ReportsFullSendAndPromptTokens()
        {
            ContextPacker.PackedScript script = ContextPacker.Pack("Assets/Editor/Demo.cs", new string('a', 100));

            string log = AIAssistantWindow.FormatContextLog("你是助手", script, "问题", null, 321);

            StringAssert.Contains("Assets/Editor/Demo.cs", log);
            StringAssert.Contains("未截断（原文 100 字符全部发送）", log);
            StringAssert.Contains("System Prompt 4 字符", log);
            StringAssert.Contains("服务端 usage.prompt_tokens=321", log);
        }

        [Test]
        public void FormatContextLog_TruncatedScript_ReportsOmittedChars()
        {
            ContextPacker.PackedScript script = ContextPacker.Pack("Assets/Editor/Big.cs", new string('a', 9000));

            string log = AIAssistantWindow.FormatContextLog(null, script, "问题", null, 4000);

            StringAssert.Contains("已截断", log);
            StringAssert.Contains("9,000 字符", log);
            StringAssert.Contains("8,000 字符", log);
            StringAssert.Contains("1,000 字符未发送", log);
            StringAssert.Contains("System Prompt 未启用", log);
        }

        [Test]
        public void FormatContextLog_WithoutScript_ReportsReasonAndPromptTokens()
        {
            string log = AIAssistantWindow.FormatContextLog("你是助手", null, "问题", "当前没有选中任何资源", 12);

            StringAssert.Contains("未附带脚本（当前没有选中任何资源）", log);
            StringAssert.Contains("服务端 usage.prompt_tokens=12", log);
        }

        [Test]
        public void FormatCopyLog_CsharpBlock_ReportsIndexLanguageAndChars()
        {
            System.Collections.Generic.List<CodeBlockParser.OutputSegment> blocks =
                CodeBlockParser.ExtractCodeBlocks("```csharp\npublic class A { }\n```");

            string log = AIAssistantWindow.FormatCopyLog(1, blocks[0]);

            Assert.AreEqual("[AI 助手] 已复制代码块 #1（C#，18 字符）到剪贴板。", log);
        }

        [Test]
        public void FormatCopyLog_NoLanguageBlock_UsesCodeDisplayName()
        {
            System.Collections.Generic.List<CodeBlockParser.OutputSegment> blocks =
                CodeBlockParser.ExtractCodeBlocks("```\nx = 1\n```");

            string log = AIAssistantWindow.FormatCopyLog(2, blocks[0]);

            Assert.AreEqual("[AI 助手] 已复制代码块 #2（代码，5 字符）到剪贴板。", log);
        }

        [Test]
        public void FormatReviewRequestLog_ReportsCharsAndTokenEstimate()
        {
            ScriptReviewInput.ReviewInput input =
                ScriptReviewInput.Prepare("Assets/Scripts/Test/BadExample.cs", "a\nb");

            string log = AIAssistantWindow.FormatReviewRequestLog(input, "请审查");

            StringAssert.Contains("Assets/Scripts/Test/BadExample.cs", log);
            StringAssert.Contains("带行号脚本 11 字符", log); // "1 | a\n2 | b" 共 11 字符
            StringAssert.Contains("审查 System Prompt", log);
            StringAssert.Contains("user message 3 字符", log);
            StringAssert.Contains("tokens", log);
        }

        [Test]
        public void FormatReviewRequestLog_NullInput_ReturnsNotPrepared()
        {
            Assert.AreEqual("[AI 助手] 审查请求：未准备审查输入。", AIAssistantWindow.FormatReviewRequestLog(null, null));
        }

        [Test]
        public void FormatReviewResultLog_Success_ReportsCountsAndRawChars()
        {
            CodeReviewResult result = ReviewResultParser.Parse(
                "[{\"line\": 1, \"severity\": \"高\", \"issue\": \"a\", \"suggestion\": \"s\"}," +
                "{\"line\": 2, \"severity\": \"中\", \"issue\": \"a\", \"suggestion\": \"s\"}," +
                "{\"line\": 3, \"severity\": \"低\", \"issue\": \"a\", \"suggestion\": \"s\"}]");

            string log = AIAssistantWindow.FormatReviewResultLog(result);

            StringAssert.Contains("[AI 助手] 审查结果：解析成功，共 3 条问题（高 1 / 中 1 / 低 1）", log);
            StringAssert.Contains("原始回复", log);
            StringAssert.Contains("字符", log);
        }

        [Test]
        public void FormatReviewResultLog_WithSkippedAndOutOfRange_ReportsNotes()
        {
            CodeReviewResult result = ReviewResultParser.Parse(
                "[{\"line\": 12, \"severity\": \"高\", \"issue\": \"a\", \"suggestion\": \"s\"}," +
                "{\"line\": 2, \"severity\": \"低\", \"issue\": \"a\"}]",
                maxLine: 10);

            string log = AIAssistantWindow.FormatReviewResultLog(result);

            StringAssert.Contains("共 1 条问题（高 1 / 中 0 / 低 0）", log);
            StringAssert.Contains("字段不全已跳过 1 条", log);
            StringAssert.Contains("行号超出范围 1 条（共 10 行）", log);
        }

        [Test]
        public void FormatReviewResultLog_Fallback_ReportsReasonAndRawChars()
        {
            CodeReviewResult result = ReviewResultParser.Parse("不是 JSON 的回复");

            string log = AIAssistantWindow.FormatReviewResultLog(result);

            StringAssert.Contains("[AI 助手] 审查结果：结构化解析失败（", log);
            StringAssert.Contains("已降级为纯文本显示", log);
            StringAssert.Contains("原始回复 11 字符", log);
        }

        [Test]
        public void FormatReviewResultLog_Null_ReturnsNotParsed()
        {
            Assert.AreEqual("[AI 助手] 审查结果：未解析。", AIAssistantWindow.FormatReviewResultLog(null));
        }

        [Test]
        public void FormatReviewOutputNotice_SuccessZero_ReportsNoIssues()
        {
            string notice = AIAssistantWindow.FormatReviewOutputNotice(ReviewResultParser.Parse("[]"));

            Assert.AreEqual("[审查结果] 解析成功：未发现问题（模型返回空数组 []）。", notice);
        }

        [Test]
        public void FormatReviewOutputNotice_SuccessWithIssues_ReportsCountsAndResultListHint()
        {
            CodeReviewResult result = ReviewResultParser.Parse(
                "[{\"line\": 1, \"severity\": \"高\", \"issue\": \"a\", \"suggestion\": \"s\"}," +
                "{\"line\": 2, \"severity\": \"低\", \"issue\": \"a\", \"suggestion\": \"s\"}]");

            string notice = AIAssistantWindow.FormatReviewOutputNotice(result);

            StringAssert.Contains("[审查结果] 解析成功：共 2 条问题（高 1 / 中 0 / 低 1）", notice);
            StringAssert.Contains("结果已显示在「审查结果」列表（按严重度排序）", notice);
            StringAssert.Contains("点击条目可定位到脚本行", notice);
        }

        [Test]
        public void FormatReviewOutputNotice_Fallback_ReportsFallback()
        {
            CodeReviewResult result = ReviewResultParser.Parse("模型拒绝回答");

            string notice = AIAssistantWindow.FormatReviewOutputNotice(result);

            StringAssert.Contains("[降级显示] 结构化解析失败（", notice);
            StringAssert.Contains("请查看原文或重试", notice);
        }

        // ---------- W5-02：输出区底部提示 ----------

        [Test]
        public void FormatOutputBottomMarker_EmptyOrBlank_ReturnsEmpty()
        {
            Assert.AreEqual(string.Empty, AIAssistantWindow.FormatOutputBottomMarker(null));
            Assert.AreEqual(string.Empty, AIAssistantWindow.FormatOutputBottomMarker(string.Empty));
            Assert.AreEqual(string.Empty, AIAssistantWindow.FormatOutputBottomMarker("\n\n"));
        }

        [Test]
        public void FormatOutputBottomMarker_WithLines_ReportsNormalizedLineCountAndChars()
        {
            string output = "line1\r\nline2\n\n";

            string marker = AIAssistantWindow.FormatOutputBottomMarker(output);

            StringAssert.Contains("已到最底部", marker);
            StringAssert.Contains("输出共 2 行", marker);
            StringAssert.Contains("14 字符", marker);
        }

        [Test]
        public void FormatOutputBottomMarker_SingleLine_ReportsOneLine()
        {
            string marker = AIAssistantWindow.FormatOutputBottomMarker("only one line");

            StringAssert.Contains("已到最底部", marker);
            StringAssert.Contains("输出共 1 行", marker);
            StringAssert.Contains("13 字符", marker);
        }

        // ---------- W6-01：窗口顶部状态条（就绪 / 请求中 / 出错） ----------

        [Test]
        public void FormatHeaderStatus_Ready_ShowsReady()
        {
            Assert.AreEqual("就绪", AIAssistantWindow.FormatHeaderStatus(AIAssistantWindow.HeaderStatusKind.Ready, null));
            Assert.AreEqual("就绪", AIAssistantWindow.FormatHeaderStatus(AIAssistantWindow.HeaderStatusKind.Ready, "多余的说明"));
            Assert.AreEqual(MessageType.None, AIAssistantWindow.GetHeaderStatusMessageType(AIAssistantWindow.HeaderStatusKind.Ready));
        }

        [Test]
        public void FormatHeaderStatus_BusyWithoutDetail_ShowsRequesting()
        {
            Assert.AreEqual("请求中…", AIAssistantWindow.FormatHeaderStatus(AIAssistantWindow.HeaderStatusKind.Busy, null));
            Assert.AreEqual("请求中…", AIAssistantWindow.FormatHeaderStatus(AIAssistantWindow.HeaderStatusKind.Busy, "   "));
            Assert.AreEqual(MessageType.Info, AIAssistantWindow.GetHeaderStatusMessageType(AIAssistantWindow.HeaderStatusKind.Busy));
        }

        [Test]
        public void FormatHeaderStatus_BusyWithDetail_ShowsOperationName()
        {
            Assert.AreEqual("请求中…（生成脚本）", AIAssistantWindow.FormatHeaderStatus(AIAssistantWindow.HeaderStatusKind.Busy, " 生成脚本 "));
            Assert.AreEqual("请求中…（AI 操作）", AIAssistantWindow.FormatHeaderStatus(AIAssistantWindow.HeaderStatusKind.Busy, "AI 操作"));
        }

        [Test]
        public void FormatHeaderStatus_ErrorWithDetail_ShowsReason()
        {
            Assert.AreEqual("出错：未配置 API Key", AIAssistantWindow.FormatHeaderStatus(AIAssistantWindow.HeaderStatusKind.Error, " 未配置 API Key "));
            Assert.AreEqual(MessageType.Error, AIAssistantWindow.GetHeaderStatusMessageType(AIAssistantWindow.HeaderStatusKind.Error));
        }

        [Test]
        public void FormatHeaderStatus_ErrorWithoutDetail_ShowsUnknownError()
        {
            Assert.AreEqual("出错：未知错误", AIAssistantWindow.FormatHeaderStatus(AIAssistantWindow.HeaderStatusKind.Error, null));
            Assert.AreEqual("出错：未知错误", AIAssistantWindow.FormatHeaderStatus(AIAssistantWindow.HeaderStatusKind.Error, "  "));
        }
    }
}
