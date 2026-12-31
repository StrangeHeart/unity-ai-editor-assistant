using NUnit.Framework;
using UnityAiAssistant.Editor.Core;
using UnityEditor;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>
    /// W6-01：请求参数设置（温度 / 最大 token / 超时）的钳制、默认值、EditorPrefs 存取与创建客户端测试。
    /// 存取 EditorPrefs 的用例都会在 finally 里恢复原值，避免污染本机设置。
    /// </summary>
    public class LLMRequestSettingsTests
    {
        [Test]
        public void ClampTemperature_OutOfRange_ClampsToBounds()
        {
            Assert.AreEqual(LLMRequestSettings.MinTemperature, LLMRequestSettings.ClampTemperature(-0.5), 0.0001);
            Assert.AreEqual(LLMRequestSettings.MaxTemperature, LLMRequestSettings.ClampTemperature(3.5), 0.0001);
        }

        [Test]
        public void ClampTemperature_RoundsToTwoDecimals()
        {
            Assert.AreEqual(0.57, LLMRequestSettings.ClampTemperature(0.567), 0.0001);
        }

        [Test]
        public void ClampTemperature_NaN_ReturnsDefault()
        {
            Assert.AreEqual(LLMRequestSettings.DefaultTemperature, LLMRequestSettings.ClampTemperature(double.NaN), 0.0001);
        }

        [Test]
        public void ClampMaxTokens_OutOfRange_ClampsToBounds()
        {
            Assert.AreEqual(LLMRequestSettings.MinMaxTokens, LLMRequestSettings.ClampMaxTokens(0));
            Assert.AreEqual(LLMRequestSettings.MinMaxTokens, LLMRequestSettings.ClampMaxTokens(-10));
            Assert.AreEqual(LLMRequestSettings.MaxMaxTokens, LLMRequestSettings.ClampMaxTokens(99999));
            Assert.AreEqual(2048, LLMRequestSettings.ClampMaxTokens(2048));
        }

        [Test]
        public void ClampTimeoutSeconds_OutOfRange_ClampsToBounds()
        {
            Assert.AreEqual(LLMRequestSettings.MinTimeoutSeconds, LLMRequestSettings.ClampTimeoutSeconds(0));
            Assert.AreEqual(LLMRequestSettings.MaxTimeoutSeconds, LLMRequestSettings.ClampTimeoutSeconds(9999));
            Assert.AreEqual(60, LLMRequestSettings.ClampTimeoutSeconds(60));
        }

        [Test]
        public void FormatSummary_FormatsTemperatureMaxTokensAndTimeout()
        {
            Assert.AreEqual("温度 0.7 · 最大 2048 tokens · 超时 60s", LLMRequestSettings.FormatSummary(0.7, 2048, 60));
            Assert.AreEqual("温度 1.0 · 最大 1024 tokens · 超时 30s", LLMRequestSettings.FormatSummary(1.0, 1024, 30));
        }

        [Test]
        public void Defaults_MatchClientConstants()
        {
            Assert.AreEqual(LLMClient.DefaultMaxTokens, LLMRequestSettings.DefaultMaxTokens);
            Assert.AreEqual(LLMClient.DefaultTimeoutSeconds, LLMRequestSettings.DefaultTimeoutSeconds);
            Assert.AreEqual(1.0, LLMRequestSettings.DefaultTemperature, 0.0001);
        }

        [Test]
        public void EditorPrefs_RoundTripsClampedValues()
        {
            double oldTemperature = EditorPrefs.GetFloat(LLMRequestSettings.TemperaturePrefKey, (float)LLMRequestSettings.DefaultTemperature);
            int oldMaxTokens = EditorPrefs.GetInt(LLMRequestSettings.MaxTokensPrefKey, LLMRequestSettings.DefaultMaxTokens);
            int oldTimeout = EditorPrefs.GetInt(LLMRequestSettings.TimeoutSecondsPrefKey, LLMRequestSettings.DefaultTimeoutSeconds);
            try
            {
                LLMRequestSettings.Temperature = 0.35;
                LLMRequestSettings.MaxTokens = 2048;
                LLMRequestSettings.TimeoutSeconds = 60;

                Assert.AreEqual(0.35, LLMRequestSettings.Temperature, 0.0001);
                Assert.AreEqual(2048, LLMRequestSettings.MaxTokens);
                Assert.AreEqual(60, LLMRequestSettings.TimeoutSeconds);

                // 越界写入自动钳制，不会把坏值存进 EditorPrefs。
                LLMRequestSettings.Temperature = 9.0;
                LLMRequestSettings.MaxTokens = 1;
                LLMRequestSettings.TimeoutSeconds = -5;

                Assert.AreEqual(LLMRequestSettings.MaxTemperature, LLMRequestSettings.Temperature, 0.0001);
                Assert.AreEqual(LLMRequestSettings.MinMaxTokens, LLMRequestSettings.MaxTokens);
                Assert.AreEqual(LLMRequestSettings.MinTimeoutSeconds, LLMRequestSettings.TimeoutSeconds);
            }
            finally
            {
                EditorPrefs.SetFloat(LLMRequestSettings.TemperaturePrefKey, (float)oldTemperature);
                EditorPrefs.SetInt(LLMRequestSettings.MaxTokensPrefKey, oldMaxTokens);
                EditorPrefs.SetInt(LLMRequestSettings.TimeoutSecondsPrefKey, oldTimeout);
            }
        }

        [Test]
        public void ResetToDefaults_RestoresAllThreeValues()
        {
            double oldTemperature = EditorPrefs.GetFloat(LLMRequestSettings.TemperaturePrefKey, (float)LLMRequestSettings.DefaultTemperature);
            int oldMaxTokens = EditorPrefs.GetInt(LLMRequestSettings.MaxTokensPrefKey, LLMRequestSettings.DefaultMaxTokens);
            int oldTimeout = EditorPrefs.GetInt(LLMRequestSettings.TimeoutSecondsPrefKey, LLMRequestSettings.DefaultTimeoutSeconds);
            try
            {
                LLMRequestSettings.Temperature = 0.2;
                LLMRequestSettings.MaxTokens = 4096;
                LLMRequestSettings.TimeoutSeconds = 120;

                LLMRequestSettings.ResetToDefaults();

                Assert.AreEqual(LLMRequestSettings.DefaultTemperature, LLMRequestSettings.Temperature, 0.0001);
                Assert.AreEqual(LLMRequestSettings.DefaultMaxTokens, LLMRequestSettings.MaxTokens);
                Assert.AreEqual(LLMRequestSettings.DefaultTimeoutSeconds, LLMRequestSettings.TimeoutSeconds);
            }
            finally
            {
                EditorPrefs.SetFloat(LLMRequestSettings.TemperaturePrefKey, (float)oldTemperature);
                EditorPrefs.SetInt(LLMRequestSettings.MaxTokensPrefKey, oldMaxTokens);
                EditorPrefs.SetInt(LLMRequestSettings.TimeoutSecondsPrefKey, oldTimeout);
            }
        }

        [Test]
        public void CreateClient_UsesStoredRequestSettings()
        {
            double oldTemperature = EditorPrefs.GetFloat(LLMRequestSettings.TemperaturePrefKey, (float)LLMRequestSettings.DefaultTemperature);
            int oldMaxTokens = EditorPrefs.GetInt(LLMRequestSettings.MaxTokensPrefKey, LLMRequestSettings.DefaultMaxTokens);
            int oldTimeout = EditorPrefs.GetInt(LLMRequestSettings.TimeoutSecondsPrefKey, LLMRequestSettings.DefaultTimeoutSeconds);
            try
            {
                LLMRequestSettings.Temperature = 0.4;
                LLMRequestSettings.MaxTokens = 2048;
                LLMRequestSettings.TimeoutSeconds = 75;

                string missing = "Z:/not-exist-ai-assistant/w6-01-test.json";
                LLMConfig config = LLMConfig.LoadFrom(missing, "test-key", null, missing);
                LLMClient client = LLMRequestSettings.CreateClient(config);

                Assert.AreEqual(75, client.TimeoutSeconds);
                Assert.AreEqual(0.4, client.Temperature.Value, 0.0001);
                Assert.AreEqual(2048, client.DefaultRequestMaxTokens);
                Assert.AreEqual(LLMClient.DefaultMaxRetries, client.MaxRetries);
            }
            finally
            {
                EditorPrefs.SetFloat(LLMRequestSettings.TemperaturePrefKey, (float)oldTemperature);
                EditorPrefs.SetInt(LLMRequestSettings.MaxTokensPrefKey, oldMaxTokens);
                EditorPrefs.SetInt(LLMRequestSettings.TimeoutSecondsPrefKey, oldTimeout);
            }
        }
        [Test]
        public void CreateClient_ThenBuildBodies_ContainConfiguredTemperatureAndMaxTokens()
        {
            // W6-01 验收链路（无网络）：设置页写入 0.5 / 2048 / 60 → CreateClient → 用客户端上的参数拼请求体，
            // 两条发送路径（流式 / 多轮消息）的请求体都必须含 "max_tokens":2048 与 "temperature":0.5。
            double oldTemperature = EditorPrefs.GetFloat(LLMRequestSettings.TemperaturePrefKey, (float)LLMRequestSettings.DefaultTemperature);
            int oldMaxTokens = EditorPrefs.GetInt(LLMRequestSettings.MaxTokensPrefKey, LLMRequestSettings.DefaultMaxTokens);
            int oldTimeout = EditorPrefs.GetInt(LLMRequestSettings.TimeoutSecondsPrefKey, LLMRequestSettings.DefaultTimeoutSeconds);
            try
            {
                LLMRequestSettings.Temperature = 0.5;
                LLMRequestSettings.MaxTokens = 2048;
                LLMRequestSettings.TimeoutSeconds = 60;

                string missing = "Z:/not-exist-ai-assistant/w6-01-test.json";
                LLMConfig config = LLMConfig.LoadFrom(missing, "test-key", null, missing);
                LLMClient client = LLMRequestSettings.CreateClient(config);

                string streamBody = LLMClient.BuildRequestBody(
                    config.Model,
                    "hello",
                    client.DefaultRequestMaxTokens,
                    stream: true,
                    systemPrompt: null,
                    toolsJson: null,
                    temperature: client.Temperature);
                StringAssert.Contains("\"max_tokens\":2048", streamBody);
                StringAssert.Contains("\"temperature\":0.5", streamBody);
                StringAssert.Contains("\"max_tokens\":2048,\"temperature\":0.5}", streamBody);

                string messagesBody = LLMClient.BuildMessagesRequestBody(
                    config.Model,
                    "[{\"role\":\"user\",\"content\":\"hi\"}]",
                    client.DefaultRequestMaxTokens,
                    null,
                    client.Temperature);
                StringAssert.Contains("\"max_tokens\":2048,\"temperature\":0.5}", messagesBody);

                // 日志第一行的生效参数摘要（Console 不展开请求体也能核对）。
                Assert.AreEqual(
                    "temperature=0.5，max_tokens=2048，超时=60s",
                    LLMClient.FormatRequestParamsLog(client.Temperature, client.DefaultRequestMaxTokens, client.TimeoutSeconds));
            }
            finally
            {
                EditorPrefs.SetFloat(LLMRequestSettings.TemperaturePrefKey, (float)oldTemperature);
                EditorPrefs.SetInt(LLMRequestSettings.MaxTokensPrefKey, oldMaxTokens);
                EditorPrefs.SetInt(LLMRequestSettings.TimeoutSecondsPrefKey, oldTimeout);
            }
        }
    }
}
