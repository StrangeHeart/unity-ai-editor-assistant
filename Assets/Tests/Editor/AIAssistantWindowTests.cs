using NUnit.Framework;
using UnityAiAssistant.Editor.Core;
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
    }
}
