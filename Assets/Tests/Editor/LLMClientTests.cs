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

        // ---------- W5-03：tools 请求体与 tool_calls 响应解析 ----------

        private const string ToolCallArguments = "{\"keyword\":\"Cube\",\"prefix\":\"Prop_\"}";

        private static string BuildToolCallJson(string id, string name, string arguments)
        {
            string escaped = arguments.Replace("\\", "\\\\").Replace("\"", "\\\"");
            return "{\"id\":\"" + id + "\",\"type\":\"function\",\"function\":{\"name\":\"" + name +
                   "\",\"arguments\":\"" + escaped + "\"}}";
        }

        private static string BuildToolCallResponse(string contentJson, string toolCallsJson, string finishReason)
        {
            return "{\"id\":\"chatcmpl-test\",\"object\":\"chat.completion\",\"choices\":[{\"index\":0," +
                   "\"message\":{\"role\":\"assistant\",\"content\":" + contentJson +
                   ",\"tool_calls\":" + toolCallsJson + "},\"finish_reason\":\"" + finishReason + "\"}]," +
                   "\"usage\":{\"prompt_tokens\":120,\"completion_tokens\":24,\"total_tokens\":144}}";
        }

        [Test]
        public void BuildRequestBody_WithTools_AppendsToolsAndToolChoice()
        {
            string json = LLMClient.BuildRequestBody(
                "deepseek-chat",
                "hello",
                LLMClient.DefaultMaxTokens,
                stream: false,
                systemPrompt: null,
                toolsJson: "[{\"type\":\"function\"}]");

            Assert.AreEqual(
                "{\"model\":\"deepseek-chat\",\"messages\":[{\"role\":\"user\",\"content\":\"hello\"}],\"stream\":false,\"max_tokens\":1024,\"tools\":[{\"type\":\"function\"}],\"tool_choice\":\"auto\"}",
                json);
        }

        [Test]
        public void BuildRequestBody_WithBlankTools_MatchesLegacyBody()
        {
            string legacy = LLMClient.BuildRequestBody(
                "deepseek-chat", "hello", LLMClient.DefaultMaxTokens, stream: false, systemPrompt: "sys");
            string withBlankTools = LLMClient.BuildRequestBody(
                "deepseek-chat", "hello", LLMClient.DefaultMaxTokens, stream: false, systemPrompt: "sys", toolsJson: "   ");

            Assert.AreEqual(legacy, withBlankTools);
        }

        [Test]
        public void BuildRequestBody_WithSystemPromptAndTools_KeepsSystemFirstAndToolsAtEnd()
        {
            string tools = EditorToolDefinitions.BuildToolsJson();
            string json = LLMClient.BuildRequestBody(
                "deepseek-chat",
                "把 Cube 改名",
                LLMClient.DefaultMaxTokens,
                stream: false,
                systemPrompt: EditorToolDefinitions.SystemPrompt,
                toolsJson: tools);

            int systemIndex = json.IndexOf("{\"role\":\"system\"", System.StringComparison.Ordinal);
            int userIndex = json.IndexOf("{\"role\":\"user\"", System.StringComparison.Ordinal);
            int toolsIndex = json.IndexOf("\"tools\":[{\"type\":\"function\"", System.StringComparison.Ordinal);
            Assert.GreaterOrEqual(systemIndex, 0);
            Assert.Greater(userIndex, systemIndex);
            Assert.Greater(toolsIndex, userIndex);
            StringAssert.Contains("\"name\":\"rename_objects\"", json);
            Assert.IsTrue(json.EndsWith("\"tool_choice\":\"auto\"}", System.StringComparison.Ordinal));
        }

        [Test]
        public void BuildRequestBody_WithToolsAndStream_KeepsStreamFlagAndTools()
        {
            string json = LLMClient.BuildRequestBody(
                "deepseek-chat",
                "hello",
                LLMClient.DefaultMaxTokens,
                stream: true,
                systemPrompt: null,
                toolsJson: "[{\"type\":\"function\"}]");

            StringAssert.Contains("\"stream\":true", json);
            StringAssert.Contains("\"tools\":[{\"type\":\"function\"}]", json);
            StringAssert.Contains("\"tool_choice\":\"auto\"", json);
        }

        [Test]
        public void ParseResponse_WithToolCalls_ExtractsToolCalls()
        {
            string json = BuildToolCallResponse(
                "null",
                "[" + BuildToolCallJson("call_0_abc", "rename_objects", ToolCallArguments) + "]",
                "tool_calls");

            LLMResult result = LLMClient.ParseResponse(json);

            Assert.IsTrue(result.IsSuccess);
            Assert.AreEqual(string.Empty, result.Content);
            Assert.AreEqual("tool_calls", result.FinishReason);
            Assert.IsTrue(result.HasToolCalls);
            Assert.AreEqual(1, result.ToolCalls.Count);
            Assert.AreEqual("call_0_abc", result.ToolCalls[0].Id);
            Assert.AreEqual("rename_objects", result.ToolCalls[0].Name);
            Assert.AreEqual(ToolCallArguments, result.ToolCalls[0].ArgumentsJson);
            Assert.AreEqual(120, result.PromptTokens);
            Assert.AreEqual(24, result.CompletionTokens);
            Assert.AreEqual(144, result.TotalTokens);
        }

        [Test]
        public void ParseResponse_WithToolCallsAndContent_ExtractsBoth()
        {
            string json = BuildToolCallResponse(
                "\"我来帮你把 Cube 改名。\"",
                "[" + BuildToolCallJson("call_0_abc", "rename_objects", ToolCallArguments) + "]",
                "tool_calls");

            LLMResult result = LLMClient.ParseResponse(json);

            Assert.IsTrue(result.IsSuccess);
            Assert.AreEqual("我来帮你把 Cube 改名。", result.Content);
            Assert.AreEqual(1, result.ToolCalls.Count);
            Assert.AreEqual("rename_objects", result.ToolCalls[0].Name);
        }

        [Test]
        public void ParseResponse_WithMultipleToolCalls_ExtractsAllInOrder()
        {
            string json = BuildToolCallResponse(
                "null",
                "[" + BuildToolCallJson("call_0", "rename_objects", ToolCallArguments) + "," +
                BuildToolCallJson("call_1", "set_property", "{\"name\":\"Cube\",\"property\":\"static\",\"value\":\"true\"}") + "]",
                "tool_calls");

            LLMResult result = LLMClient.ParseResponse(json);

            Assert.IsTrue(result.HasToolCalls);
            Assert.AreEqual(2, result.ToolCalls.Count);
            Assert.AreEqual("call_0", result.ToolCalls[0].Id);
            Assert.AreEqual("rename_objects", result.ToolCalls[0].Name);
            Assert.AreEqual("call_1", result.ToolCalls[1].Id);
            Assert.AreEqual("set_property", result.ToolCalls[1].Name);
            StringAssert.Contains("\"property\":\"static\"", result.ToolCalls[1].ArgumentsJson);
        }

        [Test]
        public void ParseResponse_WithMalformedToolCalls_SkipsInvalidEntries()
        {
            string toolCalls =
                "[{\"id\":\"bad_missing_function\"}," +
                "{\"id\":\"bad_empty_name\",\"type\":\"function\",\"function\":{\"name\":\"\",\"arguments\":\"{}\"}}," +
                BuildToolCallJson("call_ok", "rename_objects", ToolCallArguments) + "]";
            string json = BuildToolCallResponse("null", toolCalls, "tool_calls");

            LLMResult result = LLMClient.ParseResponse(json);

            Assert.IsTrue(result.IsSuccess);
            Assert.AreEqual(1, result.ToolCalls.Count);
            Assert.AreEqual("call_ok", result.ToolCalls[0].Id);
            Assert.AreEqual("rename_objects", result.ToolCalls[0].Name);
        }

        [Test]
        public void ParseResponse_WithoutToolCalls_ReturnsEmptyList()
        {
            const string json = "{\"id\":\"chatcmpl-test\",\"choices\":[{\"index\":0,\"message\":{\"role\":\"assistant\",\"content\":\"你好\"},\"finish_reason\":\"stop\"}]}";

            LLMResult result = LLMClient.ParseResponse(json);

            Assert.IsTrue(result.IsSuccess);
            Assert.IsFalse(result.HasToolCalls);
            Assert.IsNotNull(result.ToolCalls);
            Assert.AreEqual(0, result.ToolCalls.Count);
        }

        [Test]
        public void Success_WithToolCalls_WithAttemptsKeepsToolCalls()
        {
            ToolCall[] calls = { new ToolCall("call_0", "rename_objects", ToolCallArguments) };
            LLMResult result = LLMResult.Success("", 1, 2, 3, "{}", finishReason: "tool_calls", toolCalls: calls);

            LLMResult retried = result.WithAttempts(2);

            Assert.AreEqual(2, retried.Attempts);
            Assert.IsTrue(retried.HasToolCalls);
            Assert.AreEqual(1, retried.ToolCalls.Count);
            Assert.AreEqual("rename_objects", retried.ToolCalls[0].Name);
        }

        // ---------- W5-04：多轮工具对话请求体 ----------

        private const string SampleMessages = "[{\"role\":\"system\",\"content\":\"sys\"},{\"role\":\"user\",\"content\":\"给所有 Cube 加 Prop_ 前缀\"}]";

        [Test]
        public void BuildMessagesRequestBody_WithoutTools_MatchesExpectedFieldOrder()
        {
            string json = LLMClient.BuildMessagesRequestBody("deepseek-chat", SampleMessages, 1024, null);

            Assert.AreEqual(
                "{\"model\":\"deepseek-chat\",\"messages\":" + SampleMessages + ",\"stream\":false,\"max_tokens\":1024}",
                json);
        }

        [Test]
        public void BuildMessagesRequestBody_WithTools_AppendsToolsAndToolChoice()
        {
            string toolsJson = "[{\"type\":\"function\"}]";

            string json = LLMClient.BuildMessagesRequestBody("deepseek-chat", SampleMessages, 1024, toolsJson);

            Assert.AreEqual(
                "{\"model\":\"deepseek-chat\",\"messages\":" + SampleMessages +
                ",\"stream\":false,\"max_tokens\":1024,\"tools\":[{\"type\":\"function\"}],\"tool_choice\":\"auto\"}",
                json);
        }

        [Test]
        public void BuildMessagesRequestBody_TrimsWhitespaceAndSkipsBlankTools()
        {
            string json = LLMClient.BuildMessagesRequestBody("deepseek-chat", "  " + SampleMessages + "\n", 2048, "   ");

            Assert.AreEqual(
                "{\"model\":\"deepseek-chat\",\"messages\":" + SampleMessages + ",\"stream\":false,\"max_tokens\":2048}",
                json);
        }

        [Test]
        public void BuildMessagesRequestBody_EscapesModelName()
        {
            string json = LLMClient.BuildMessagesRequestBody("model\"x", SampleMessages, 512, null);

            StringAssert.StartsWith("{\"model\":\"model\\\"x\",\"messages\":", json);
        }

        [Test]
        public void BuildMessagesRequestBody_KeepsToolMessagesVerbatim()
        {
            const string messages =
                "[{\"role\":\"system\",\"content\":\"sys\"},{\"role\":\"user\",\"content\":\"改名\"}," +
                "{\"role\":\"assistant\",\"content\":\"\",\"tool_calls\":[{\"id\":\"call_0\",\"type\":\"function\",\"function\":{\"name\":\"rename_objects\",\"arguments\":\"{\\\"keyword\\\":\\\"Cube\\\",\\\"prefix\\\":\\\"Prop_\\\"}\"}}]}," +
                "{\"role\":\"tool\",\"tool_call_id\":\"call_0\",\"content\":\"{\\\"ok\\\":true}\"}]";

            string json = LLMClient.BuildMessagesRequestBody("deepseek-chat", messages, 1024, "[{\"type\":\"function\"}]");

            StringAssert.Contains("\"messages\":" + messages + ",\"stream\":false", json);
            StringAssert.EndsWith(",\"tools\":[{\"type\":\"function\"}],\"tool_choice\":\"auto\"}", json);
        }

        // ---------- W6-01：temperature 与默认 max_tokens ----------

        [Test]
        public void BuildRequestBody_WithTemperature_AppendsTemperatureField()
        {
            string json = LLMClient.BuildRequestBody(
                "deepseek-chat", "hello", 1024, stream: false, systemPrompt: null, toolsJson: null, temperature: 0.7);

            Assert.AreEqual(
                "{\"model\":\"deepseek-chat\",\"messages\":[{\"role\":\"user\",\"content\":\"hello\"}],\"stream\":false,\"max_tokens\":1024,\"temperature\":0.7}",
                json);
        }

        [Test]
        public void BuildRequestBody_WithNullTemperature_MatchesLegacyBody()
        {
            string json = LLMClient.BuildRequestBody(
                "deepseek-chat", "hello", 1024, stream: false, systemPrompt: null, toolsJson: null, temperature: null);

            Assert.AreEqual(
                "{\"model\":\"deepseek-chat\",\"messages\":[{\"role\":\"user\",\"content\":\"hello\"}],\"stream\":false,\"max_tokens\":1024}",
                json);
        }

        [Test]
        public void BuildRequestBody_WithTemperatureAndTools_AppendsBothOnce()
        {
            string json = LLMClient.BuildRequestBody(
                "deepseek-chat", "hello", 1024, stream: true, systemPrompt: "sys", toolsJson: "[{\"type\":\"function\"}]", temperature: 0.3);

            StringAssert.EndsWith(
                ",\"stream\":true,\"max_tokens\":1024,\"temperature\":0.3,\"tools\":[{\"type\":\"function\"}],\"tool_choice\":\"auto\"}",
                json);
        }

        [Test]
        public void BuildRequestBody_TemperatureWholeNumber_OmitsTrailingZero()
        {
            string json = LLMClient.BuildRequestBody(
                "deepseek-chat", "hello", 1024, false, null, null, temperature: 1.0);

            StringAssert.EndsWith(",\"max_tokens\":1024,\"temperature\":1}", json);
        }

        [Test]
        public void FormatTemperature_UsesInvariantCultureAndTwoDecimals()
        {
            Assert.AreEqual("0.7", LLMClient.FormatTemperature(0.7));
            Assert.AreEqual("1", LLMClient.FormatTemperature(1.0));
            Assert.AreEqual("0.35", LLMClient.FormatTemperature(0.35));
            Assert.AreEqual("2", LLMClient.FormatTemperature(2.0));
        }

        [Test]
        public void BuildMessagesRequestBody_WithTemperature_PlacesAfterMaxTokens()
        {
            string json = LLMClient.BuildMessagesRequestBody("deepseek-chat", SampleMessages, 1024, null, 0.5);

            Assert.AreEqual(
                "{\"model\":\"deepseek-chat\",\"messages\":" + SampleMessages + ",\"stream\":false,\"max_tokens\":1024,\"temperature\":0.5}",
                json);
        }

        [Test]
        public void BuildMessagesRequestBody_WithTemperatureAndTools_PlacesTemperatureBeforeTools()
        {
            string json = LLMClient.BuildMessagesRequestBody("deepseek-chat", SampleMessages, 2048, "[{\"type\":\"function\"}]", 0.2);

            Assert.AreEqual(
                "{\"model\":\"deepseek-chat\",\"messages\":" + SampleMessages +
                ",\"stream\":false,\"max_tokens\":2048,\"temperature\":0.2,\"tools\":[{\"type\":\"function\"}],\"tool_choice\":\"auto\"}",
                json);
        }

        [Test]
        public void BuildMessagesRequestBody_WithNullTemperature_MatchesLegacyBody()
        {
            string json = LLMClient.BuildMessagesRequestBody("deepseek-chat", SampleMessages, 1024, null, null);

            Assert.AreEqual(
                "{\"model\":\"deepseek-chat\",\"messages\":" + SampleMessages + ",\"stream\":false,\"max_tokens\":1024}",
                json);
        }

        [Test]
        public void Constructor_WithTemperatureAndDefaultMaxTokens_StoresValues()
        {
            string missing = "Z:/not-exist-ai-assistant/w6-01-client-test.json";
            LLMConfig config = LLMConfig.LoadFrom(missing, "test-key", null, missing);

            LLMClient client = new LLMClient(config, timeoutSeconds: 60, temperature: 0.7, defaultMaxTokens: 2048);

            Assert.AreEqual(60, client.TimeoutSeconds);
            Assert.AreEqual(0.7, client.Temperature.Value, 0.0001);
            Assert.AreEqual(2048, client.DefaultRequestMaxTokens);
        }

        [Test]
        public void Constructor_WithoutTemperature_LeavesTemperatureNullAndDefaultMaxTokens()
        {
            string missing = "Z:/not-exist-ai-assistant/w6-01-client-test.json";
            LLMConfig config = LLMConfig.LoadFrom(missing, "test-key", null, missing);

            LLMClient client = new LLMClient(config);

            Assert.IsNull(client.Temperature);
            Assert.AreEqual(LLMClient.DefaultMaxTokens, client.DefaultRequestMaxTokens);
            Assert.AreEqual(LLMClient.DefaultTimeoutSeconds, client.TimeoutSeconds);
        }

        [Test]
        public void Constructor_InvalidTemperature_Throws()
        {
            string missing = "Z:/not-exist-ai-assistant/w6-01-client-test.json";
            LLMConfig config = LLMConfig.LoadFrom(missing, "test-key", null, missing);

            Assert.Throws<System.ArgumentOutOfRangeException>(() => new LLMClient(config, temperature: -0.1));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => new LLMClient(config, temperature: 2.1));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => new LLMClient(config, temperature: double.NaN));
        }

        [Test]
        public void Constructor_NonPositiveDefaultMaxTokens_Throws()
        {
            string missing = "Z:/not-exist-ai-assistant/w6-01-client-test.json";
            LLMConfig config = LLMConfig.LoadFrom(missing, "test-key", null, missing);

            Assert.Throws<System.ArgumentOutOfRangeException>(() => new LLMClient(config, defaultMaxTokens: 0));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => new LLMClient(config, defaultMaxTokens: -5));
        }

        [Test]
        public void FormatRequestParamsLog_WithTemperature_ShowsTemperatureMaxTokensAndTimeout()
        {
            // 验收要求：请求日志第一行要能直接看到生效参数，不依赖展开长请求体。
            Assert.AreEqual(
                "temperature=0.5，max_tokens=2048，超时=60s",
                LLMClient.FormatRequestParamsLog(0.5, 2048, 60));
            Assert.AreEqual(
                "temperature=1，max_tokens=1024，超时=30s",
                LLMClient.FormatRequestParamsLog(1.0, 1024, 30));
        }

        [Test]
        public void FormatRequestParamsLog_WithoutTemperature_ShowsUnset()
        {
            Assert.AreEqual(
                "temperature=未设置，max_tokens=1024，超时=30s",
                LLMClient.FormatRequestParamsLog(null, 1024, 30));
        }

        // ---------- W6-02：请求耗时（DurationMilliseconds） ----------

        [Test]
        public void WithDuration_SetsDurationAndClampsNegativeToZero()
        {
            LLMResult result = LLMResult.Success("ok", 10, 20, 30, "{}");
            Assert.AreEqual(0, result.DurationMilliseconds);

            LLMResult timed = result.WithDuration(1234);
            Assert.AreEqual(1234, timed.DurationMilliseconds);
            Assert.IsTrue(timed.IsSuccess);
            Assert.AreEqual(10, timed.PromptTokens);
            Assert.AreEqual(20, timed.CompletionTokens);
            Assert.AreEqual(30, timed.TotalTokens);

            Assert.AreEqual(0, result.WithDuration(-5).DurationMilliseconds);
        }

        [Test]
        public void WithAttempts_KeepsDurationMilliseconds()
        {
            LLMResult timed = LLMResult.Success("ok", 10, 20, 30, "{}").WithDuration(450);

            LLMResult retried = timed.WithAttempts(2);

            Assert.AreEqual(2, retried.Attempts);
            Assert.AreEqual(450, retried.DurationMilliseconds);
        }
    }
}
