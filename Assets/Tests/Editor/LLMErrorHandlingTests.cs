using System;
using NUnit.Framework;
using UnityAiAssistant.Editor.Core;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>W2-03：超时 / 错误分类 / 中文提示 / 重试判定的纯逻辑测试（不发真实网络请求）。</summary>
    public class LLMErrorHandlingTests
    {
        [Test]
        public void ClassifyHttpStatus_MapsCommonCodes()
        {
            Assert.AreEqual(LLMResult.ErrorKind.AuthError, LLMClient.ClassifyHttpStatus(401));
            Assert.AreEqual(LLMResult.ErrorKind.InsufficientBalance, LLMClient.ClassifyHttpStatus(402));
            Assert.AreEqual(LLMResult.ErrorKind.RateLimited, LLMClient.ClassifyHttpStatus(429));
            Assert.AreEqual(LLMResult.ErrorKind.ServerError, LLMClient.ClassifyHttpStatus(500));
            Assert.AreEqual(LLMResult.ErrorKind.ServerError, LLMClient.ClassifyHttpStatus(503));
            Assert.AreEqual(LLMResult.ErrorKind.HttpError, LLMClient.ClassifyHttpStatus(400));
            Assert.AreEqual(LLMResult.ErrorKind.HttpError, LLMClient.ClassifyHttpStatus(404));
            Assert.AreEqual(LLMResult.ErrorKind.HttpError, LLMClient.ClassifyHttpStatus(422));
        }

        [Test]
        public void BuildHttpErrorMessage_401_PointsToApiKey()
        {
            string message = LLMClient.BuildHttpErrorMessage(401, null);

            StringAssert.Contains("401", message);
            StringAssert.Contains("API Key", message);
            // W2-04 把 401 提示从旧路径 UserSettings/ai-assistant.local.json 改指向设置页，
            // 这里原本断言 "ai-assistant.local.json" 未同步更新，导致该测试一直爆红（W2-05 验证时发现并修正）。
            StringAssert.Contains("AI 助手设置", message);
        }

        [Test]
        public void BuildHttpErrorMessage_429_MentionsRateLimit()
        {
            string message = LLMClient.BuildHttpErrorMessage(429, null);

            StringAssert.Contains("429", message);
            StringAssert.Contains("限流", message);
        }

        [Test]
        public void BuildHttpErrorMessage_503_MentionsServerError()
        {
            string message = LLMClient.BuildHttpErrorMessage(503, null);

            StringAssert.Contains("503", message);
            StringAssert.Contains("服务端", message);
        }

        [Test]
        public void BuildHttpErrorMessage_AppendsApiMessage()
        {
            string message = LLMClient.BuildHttpErrorMessage(401, "Authentication Fails");

            StringAssert.Contains("Authentication Fails", message);
        }

        [Test]
        public void BuildHttpErrorMessage_402_MentionsBalance()
        {
            string message = LLMClient.BuildHttpErrorMessage(402, null);

            StringAssert.Contains("余额", message);
        }

        [Test]
        public void ClassifyNetworkError_Timeout_ReturnsTimeout()
        {
            Assert.AreEqual(LLMResult.ErrorKind.Timeout, LLMClient.ClassifyNetworkError("Request timeout"));
            Assert.AreEqual(LLMResult.ErrorKind.Timeout, LLMClient.ClassifyNetworkError("The operation timed out"));
        }

        [Test]
        public void BuildHttpErrorMessage_Redirect_PointsToBaseUrl()
        {
            string message = LLMClient.BuildHttpErrorMessage(307, null);

            StringAssert.Contains("重定向", message);
            StringAssert.Contains("baseUrl", message);
            // 3xx 不是临时错误，不自动重试（W2-05 审查：重定向不自动跟随，避免 Key 被带到其他主机）。
            Assert.AreEqual(LLMResult.ErrorKind.HttpError, LLMClient.ClassifyHttpStatus(307));
            Assert.IsFalse(LLMResult.IsRetryable(LLMClient.ClassifyHttpStatus(307)));
        }

        [Test]
        public void BuildNetworkErrorMessage_Redirect_PointsToBaseUrl()
        {
            string message = LLMClient.BuildNetworkErrorMessage("Redirect limit exceeded", 30);

            StringAssert.Contains("重定向", message);
            StringAssert.Contains("baseUrl", message);
        }

        [Test]
        public void ClassifyNetworkError_Other_ReturnsNetworkError()
        {
            Assert.AreEqual(LLMResult.ErrorKind.NetworkError, LLMClient.ClassifyNetworkError("Cannot resolve host api.deepseek.com"));
            Assert.AreEqual(LLMResult.ErrorKind.NetworkError, LLMClient.ClassifyNetworkError(string.Empty));
        }

        [Test]
        public void BuildNetworkErrorMessage_TranslatesCommonFailures()
        {
            StringAssert.Contains("域名", LLMClient.BuildNetworkErrorMessage("Cannot resolve host api.deepseek.com", 30));
            StringAssert.Contains("证书", LLMClient.BuildNetworkErrorMessage("SSL CA certificate error", 30));
            StringAssert.Contains("无法连接", LLMClient.BuildNetworkErrorMessage("Failed to connect to server", 30));
            StringAssert.Contains("超时", LLMClient.BuildNetworkErrorMessage("Request timeout", 30));
            StringAssert.Contains("30", LLMClient.BuildNetworkErrorMessage("Request timeout", 30));
            StringAssert.Contains("网络请求失败", LLMClient.BuildNetworkErrorMessage("something weird", 30));
        }

        [Test]
        public void BuildNetworkErrorMessage_KeepsRawError()
        {
            string message = LLMClient.BuildNetworkErrorMessage("Failed to connect to server", 30);

            StringAssert.Contains("原始错误", message);
            StringAssert.Contains("Failed to connect to server", message);
        }

        [Test]
        public void IsRetryable_OnlyTransientKinds()
        {
            Assert.IsTrue(LLMResult.IsRetryable(LLMResult.ErrorKind.Timeout));
            Assert.IsTrue(LLMResult.IsRetryable(LLMResult.ErrorKind.NetworkError));
            Assert.IsTrue(LLMResult.IsRetryable(LLMResult.ErrorKind.RateLimited));
            Assert.IsTrue(LLMResult.IsRetryable(LLMResult.ErrorKind.ServerError));

            Assert.IsFalse(LLMResult.IsRetryable(LLMResult.ErrorKind.None));
            Assert.IsFalse(LLMResult.IsRetryable(LLMResult.ErrorKind.ConfigError));
            Assert.IsFalse(LLMResult.IsRetryable(LLMResult.ErrorKind.AuthError));
            Assert.IsFalse(LLMResult.IsRetryable(LLMResult.ErrorKind.InsufficientBalance));
            Assert.IsFalse(LLMResult.IsRetryable(LLMResult.ErrorKind.HttpError));
            Assert.IsFalse(LLMResult.IsRetryable(LLMResult.ErrorKind.ParseError));
            Assert.IsFalse(LLMResult.IsRetryable(LLMResult.ErrorKind.Cancelled));
        }

        [Test]
        public void Constructor_ExposesDefaults()
        {
            LLMConfig config = LLMConfig.LoadFromFile("not-exists.json");
            LLMClient client = new LLMClient(config);

            Assert.AreEqual(LLMClient.DefaultTimeoutSeconds, client.TimeoutSeconds);
            Assert.AreEqual(LLMClient.DefaultMaxRetries, client.MaxRetries);
            Assert.AreEqual(30, client.TimeoutSeconds);
            Assert.AreEqual(2, client.MaxRetries);
        }

        [Test]
        public void Constructor_RejectsInvalidArguments()
        {
            LLMConfig config = LLMConfig.LoadFromFile("not-exists.json");

            Assert.Throws<ArgumentNullException>(() => new LLMClient(null));
            Assert.Throws<ArgumentOutOfRangeException>(() => new LLMClient(config, timeoutSeconds: 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new LLMClient(config, timeoutSeconds: -5));
            Assert.Throws<ArgumentOutOfRangeException>(() => new LLMClient(config, maxRetries: -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new LLMClient(config, retryBaseDelayMilliseconds: -1));
        }

        [Test]
        public void Result_WithAttempts_UpdatesAttemptsWithoutLosingData()
        {
            LLMResult original = LLMResult.Failure(LLMResult.ErrorKind.RateLimited, "限流", 429, "body", 1);

            LLMResult updated = original.WithAttempts(3);

            Assert.IsFalse(updated.IsSuccess);
            Assert.AreEqual(LLMResult.ErrorKind.RateLimited, updated.Kind);
            Assert.AreEqual("限流", updated.ErrorMessage);
            Assert.AreEqual(429, updated.StatusCode);
            Assert.AreEqual("body", updated.RawBody);
            Assert.AreEqual(3, updated.Attempts);
            Assert.AreEqual(1, original.Attempts);
        }
    }
}
