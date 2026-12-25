using NUnit.Framework;
using UnityAiAssistant.Editor.Core;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>W2-02：LLMClient 的请求体拼装与响应解析（纯逻辑，不发真实网络请求）。</summary>
    public class LLMClientTests
    {
        [Test]
        public void BuildRequestBody_ProducesOpenAiCompatibleJson()
        {
            string json = LLMClient.BuildRequestBody("deepseek-chat", "hello", LLMClient.DefaultMaxTokens);

            Assert.AreEqual(
                "{\"model\":\"deepseek-chat\",\"messages\":[{\"role\":\"user\",\"content\":\"hello\"}],\"stream\":false,\"max_tokens\":1024}",
                json);
        }

        [Test]
        public void BuildRequestBody_StreamTrue_ProducesStreamFlag()
        {
            string json = LLMClient.BuildRequestBody("deepseek-chat", "hello", LLMClient.DefaultMaxTokens, stream: true);

            Assert.AreEqual(
                "{\"model\":\"deepseek-chat\",\"messages\":[{\"role\":\"user\",\"content\":\"hello\"}],\"stream\":true,\"max_tokens\":1024}",
                json);
        }

        [Test]
        public void BuildRequestBody_WithSystemPrompt_PutsSystemMessageFirst()
        {
            string json = LLMClient.BuildRequestBody(
                "deepseek-chat", "hello", LLMClient.DefaultMaxTokens, stream: false, systemPrompt: "sys");

            Assert.AreEqual(
                "{\"model\":\"deepseek-chat\",\"messages\":[{\"role\":\"system\",\"content\":\"sys\"},{\"role\":\"user\",\"content\":\"hello\"}],\"stream\":false,\"max_tokens\":1024}",
                json);
        }

        [Test]
        public void BuildRequestBody_WithBlankSystemPrompt_OmitsSystemMessage()
        {
            // 开关关闭或传入空白时，请求体与 W3-03 之前完全一致（只有 user 消息），保证对比公平。
            string json = LLMClient.BuildRequestBody(
                "deepseek-chat", "hello", LLMClient.DefaultMaxTokens, stream: false, systemPrompt: "   ");

            Assert.AreEqual(
                "{\"model\":\"deepseek-chat\",\"messages\":[{\"role\":\"user\",\"content\":\"hello\"}],\"stream\":false,\"max_tokens\":1024}",
                json);
        }

        [Test]
        public void BuildRequestBody_WithSystemPromptAndStream_IncludesSystemThenUser()
        {
            string json = LLMClient.BuildRequestBody(
                "deepseek-chat", "hello", LLMClient.DefaultMaxTokens, stream: true, systemPrompt: SystemPrompt.Default);

            int systemIndex = json.IndexOf("{\"role\":\"system\"");
            int userIndex = json.IndexOf("{\"role\":\"user\"");
            Assert.GreaterOrEqual(systemIndex, 0);
            Assert.Greater(userIndex, systemIndex);
            StringAssert.Contains("\"stream\":true", json);
        }

        [Test]
        public void ParseResponse_ExtractsContentAndUsage()
        {
            const string json = "{\"id\":\"chatcmpl-test\",\"object\":\"chat.completion\",\"choices\":[{\"index\":0,\"message\":{\"role\":\"assistant\",\"content\":\"你好，我是 AI 助手。\"},\"finish_reason\":\"stop\"}],\"usage\":{\"prompt_tokens\":4,\"completion_tokens\":18,\"total_tokens\":22}}";

            LLMResult result = LLMClient.ParseResponse(json);

            Assert.IsTrue(result.IsSuccess);
            Assert.AreEqual(LLMResult.ErrorKind.None, result.Kind);
            Assert.AreEqual("你好，我是 AI 助手。", result.Content);
            Assert.AreEqual(4, result.PromptTokens);
            Assert.AreEqual(18, result.CompletionTokens);
            Assert.AreEqual(22, result.TotalTokens);
        }

        [Test]
        public void ParseResponse_InvalidJson_ReturnsParseError()
        {
            LLMResult result = LLMClient.ParseResponse("not a json");

            Assert.IsFalse(result.IsSuccess);
            Assert.AreEqual(LLMResult.ErrorKind.ParseError, result.Kind);
            Assert.IsNotEmpty(result.ErrorMessage);
        }

        [Test]
        public void ParseResponse_MissingChoices_ReturnsParseError()
        {
            LLMResult result = LLMClient.ParseResponse("{\"id\":\"chatcmpl-test\"}");

            Assert.IsFalse(result.IsSuccess);
            Assert.AreEqual(LLMResult.ErrorKind.ParseError, result.Kind);
        }

        [Test]
        public void ParseResponse_EmptyBody_ReturnsParseError()
        {
            LLMResult result = LLMClient.ParseResponse(string.Empty);

            Assert.IsFalse(result.IsSuccess);
            Assert.AreEqual(LLMResult.ErrorKind.ParseError, result.Kind);
        }

        [Test]
        public void TryExtractErrorMessage_ReadsOpenAiErrorBody()
        {
            string message = LLMClient.TryExtractErrorMessage("{\"error\":{\"message\":\"Authentication Fails\",\"type\":\"authentication_error\",\"code\":\"invalid_api_key\"}}");

            Assert.AreEqual("Authentication Fails", message);
        }

        [Test]
        public void TryExtractErrorMessage_NonJsonBody_ReturnsNull()
        {
            Assert.IsNull(LLMClient.TryExtractErrorMessage("<html>502 Bad Gateway</html>"));
        }
    }
}
