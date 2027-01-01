using System;
using System.Globalization;
using NUnit.Framework;
using UnityAiAssistant.Editor.Core;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>
    /// W6-02：请求用量记录（RequestUsageRecord / RequestUsageLog / RequestCostEstimator）测试——
    /// 覆盖服务端 usage 与字符粗估两条路径、失败记录、耗时 / 费用 / 摘要 / 日志 JSON 行文案，
    /// 并锁定「日志行不含任何密钥字段」。
    /// </summary>
    public class RequestUsageLogTests
    {
        private static readonly DateTime FixedTime = new DateTime(2027, 1, 1, 17, 30, 0);

        private static RequestUsageRecord CreateSuccess(
            UsageScenario scenario = UsageScenario.Chat,
            string model = "deepseek-chat",
            int promptTokens = 1200,
            int completionTokens = 300,
            int totalTokens = 1500,
            long durationMilliseconds = 1234,
            string requestText = null,
            string completionText = null)
        {
            LLMResult result = LLMResult.Success("回复", promptTokens, completionTokens, totalTokens, "{}").WithDuration(durationMilliseconds);
            return RequestUsageRecord.Create(scenario, model, result, requestText, completionText, FixedTime);
        }

        // ---------- 场景标签 ----------

        [Test]
        public void DescribeScenario_ReturnsChineseLabels()
        {
            Assert.AreEqual("对话", RequestUsageLog.DescribeScenario(UsageScenario.Chat));
            Assert.AreEqual("审查", RequestUsageLog.DescribeScenario(UsageScenario.Review));
            Assert.AreEqual("生成脚本", RequestUsageLog.DescribeScenario(UsageScenario.GenerateScript));
            Assert.AreEqual("工具选择", RequestUsageLog.DescribeScenario(UsageScenario.ToolSelect));
            Assert.AreEqual("AI 操作", RequestUsageLog.DescribeScenario(UsageScenario.ToolOperation));
        }

        // ---------- Create：服务端 usage 优先，缺失才粗估 ----------

        [Test]
        public void Create_SuccessWithServerUsage_UsesUsageAndComputesCost()
        {
            RequestUsageRecord record = CreateSuccess();

            Assert.AreEqual(FixedTime, record.Timestamp);
            Assert.AreEqual(UsageScenario.Chat, record.Scenario);
            Assert.AreEqual("deepseek-chat", record.Model);
            Assert.AreEqual(1200, record.PromptTokens);
            Assert.AreEqual(300, record.CompletionTokens);
            Assert.AreEqual(1500, record.TotalTokens);
            Assert.IsFalse(record.TokensEstimated);
            Assert.AreEqual(1234, record.DurationMilliseconds);
            Assert.IsTrue(record.IsSuccess);
            Assert.AreEqual(string.Empty, record.ErrorKind);
            Assert.AreEqual(1, record.Attempts);
            // 1200 / 1e6 * 2 + 300 / 1e6 * 8 = 0.0024 + 0.0024 = 0.0048
            Assert.AreEqual(0.0048, record.CostCny, 1e-9);
        }

        [Test]
        public void Create_SuccessWithoutUsage_EstimatesFromChars()
        {
            LLMResult result = LLMResult.Success("x", 0, 0, 0, "{}").WithDuration(500);
            string requestText = new string('a', 200);   // 200 / 2 = 100 tokens
            string completionText = new string('b', 60); // 60 / 2 = 30 tokens

            RequestUsageRecord record = RequestUsageRecord.Create(UsageScenario.Review, "deepseek-chat", result, requestText, completionText, FixedTime);

            Assert.IsTrue(record.TokensEstimated);
            Assert.AreEqual(100, record.PromptTokens);
            Assert.AreEqual(30, record.CompletionTokens);
            Assert.AreEqual(130, record.TotalTokens);
            // 100 / 1e6 * 2 + 30 / 1e6 * 8 = 0.0002 + 0.00024 = 0.00044
            Assert.AreEqual(0.00044, record.CostCny, 1e-9);
            Assert.IsTrue(record.IsSuccess);
        }

        [Test]
        public void Create_SuccessWithUsageButZeroTotal_FillsTotalFromPromptAndCompletion()
        {
            LLMResult result = LLMResult.Success("x", 100, 50, 0, "{}");

            RequestUsageRecord record = RequestUsageRecord.Create(UsageScenario.Chat, "deepseek-chat", result, "req", "resp", FixedTime);

            Assert.IsFalse(record.TokensEstimated);
            Assert.AreEqual(150, record.TotalTokens);
        }

        [Test]
        public void Create_Failure_RecordsErrorKindAndZeroTokensAndCost()
        {
            LLMResult result = LLMResult.Failure(LLMResult.ErrorKind.Timeout, "请求超时", attempts: 2).WithDuration(3200);

            RequestUsageRecord record = RequestUsageRecord.Create(UsageScenario.Chat, "deepseek-chat", result, "很长的请求文本", "很长的回复", FixedTime);

            Assert.IsFalse(record.IsSuccess);
            Assert.AreEqual("Timeout", record.ErrorKind);
            Assert.AreEqual(2, record.Attempts);
            Assert.AreEqual(0, record.PromptTokens);
            Assert.AreEqual(0, record.CompletionTokens);
            Assert.AreEqual(0, record.TotalTokens);
            Assert.IsFalse(record.TokensEstimated);
            Assert.AreEqual(0, record.CostCny, 1e-9);
            Assert.AreEqual(3200, record.DurationMilliseconds);
        }

        [Test]
        public void Create_NullOrBlankModel_UsesPlaceholder()
        {
            LLMResult result = LLMResult.Success("x", 1, 1, 2, "{}");

            Assert.AreEqual("未配置", RequestUsageRecord.Create(UsageScenario.Chat, null, result, null, null, FixedTime).Model);
            Assert.AreEqual("未配置", RequestUsageRecord.Create(UsageScenario.Chat, "   ", result, null, null, FixedTime).Model);
            Assert.AreEqual("deepseek-chat", RequestUsageRecord.Create(UsageScenario.Chat, " deepseek-chat ", result, null, null, FixedTime).Model);
        }

        [Test]
        public void Create_NullResult_Throws()
        {
            Assert.Throws<ArgumentNullException>(() =>
                RequestUsageRecord.Create(UsageScenario.Chat, "deepseek-chat", null, "req", "resp", FixedTime));
        }

        // ---------- 费用估算 ----------

        [Test]
        public void CostEstimator_Estimate_MatchesPriceTable()
        {
            // deepseek-chat：输入 2 元 / 输出 8 元每百万 token
            Assert.AreEqual(10.0, RequestCostEstimator.Estimate("deepseek-chat", 1000000, 1000000), 1e-9);
            // deepseek-reasoner：输入 4 元 / 输出 16 元每百万 token
            Assert.AreEqual(20.0, RequestCostEstimator.Estimate("deepseek-reasoner", 1000000, 1000000), 1e-9);
            // 未知模型按默认单价（2 / 8）
            Assert.AreEqual(10.0, RequestCostEstimator.Estimate("my-proxy-model", 1000000, 1000000), 1e-9);
        }

        [Test]
        public void CostEstimator_ResolvePrice_MatchesModels()
        {
            double input;
            double output;

            RequestCostEstimator.ResolvePrice("deepseek-chat", out input, out output);
            Assert.AreEqual(2.0, input, 1e-9);
            Assert.AreEqual(8.0, output, 1e-9);

            RequestCostEstimator.ResolvePrice("proxy/DeepSeek-Reasoner-v2", out input, out output);
            Assert.AreEqual(4.0, input, 1e-9);
            Assert.AreEqual(16.0, output, 1e-9);

            RequestCostEstimator.ResolvePrice("gpt-4o", out input, out output);
            Assert.AreEqual(RequestCostEstimator.DefaultInputPricePerMillion, input, 1e-9);
            Assert.AreEqual(RequestCostEstimator.DefaultOutputPricePerMillion, output, 1e-9);

            RequestCostEstimator.ResolvePrice(null, out input, out output);
            Assert.AreEqual(RequestCostEstimator.DefaultInputPricePerMillion, input, 1e-9);
            Assert.AreEqual(RequestCostEstimator.DefaultOutputPricePerMillion, output, 1e-9);
        }

        [Test]
        public void CostEstimator_NegativeTokens_TreatedAsZero()
        {
            Assert.AreEqual(0.0, RequestCostEstimator.Estimate("deepseek-chat", -100, -50), 1e-9);
        }

        [Test]
        public void CostEstimator_IsKnownModel_OnlyMatchesTableModels()
        {
            Assert.IsTrue(RequestCostEstimator.IsKnownModel("deepseek-chat"));
            Assert.IsTrue(RequestCostEstimator.IsKnownModel("deepseek"));
            Assert.IsTrue(RequestCostEstimator.IsKnownModel("proxy/deepseek-reasoner"));
            Assert.IsFalse(RequestCostEstimator.IsKnownModel("gpt-4o"));
            Assert.IsFalse(RequestCostEstimator.IsKnownModel(null));
        }

        // ---------- 耗时 / 费用格式化 ----------

        [Test]
        public void FormatDuration_FormatsSecondsAndMinutes()
        {
            Assert.AreEqual("0.00s", RequestUsageLog.FormatDuration(-1));
            Assert.AreEqual("0.00s", RequestUsageLog.FormatDuration(0));
            Assert.AreEqual("1.23s", RequestUsageLog.FormatDuration(1234));
            Assert.AreEqual("59.99s", RequestUsageLog.FormatDuration(59994));
            Assert.AreEqual("1 分 0.00 秒", RequestUsageLog.FormatDuration(60000));
            Assert.AreEqual("1 分 5.43 秒", RequestUsageLog.FormatDuration(65432));
        }

        [Test]
        public void FormatCost_UsesInvariantFourDecimals()
        {
            // 显式用 InvariantCulture 格式化，避免中文系统出现逗号小数点。
            CultureInfo original = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                Assert.AreEqual("¥0.0000", RequestUsageLog.FormatCost(0));
                Assert.AreEqual("¥0.0048", RequestUsageLog.FormatCost(0.0048));
                Assert.AreEqual("¥1.2346", RequestUsageLog.FormatCost(1.23456));
                Assert.AreEqual("¥0.0000", RequestUsageLog.FormatCost(-3));
            }
            finally
            {
                CultureInfo.CurrentCulture = original;
            }
        }

        // ---------- 摘要文案（窗口底部） ----------

        [Test]
        public void FormatSummary_ServerUsage_ShowsDurationTokensAndCost()
        {
            RequestUsageRecord record = CreateSuccess();

            Assert.AreEqual(
                "最近一次请求：对话 · 模型 deepseek-chat · 耗时 1.23s · 输入 1,200 / 输出 300 / 合计 1,500 tokens（服务端 usage） · 费用约 ¥0.0048",
                RequestUsageLog.FormatSummary(record));
        }

        [Test]
        public void FormatSummary_EstimatedTokens_MarksEstimatedTokensAndCost()
        {
            LLMResult result = LLMResult.Success("x", 0, 0, 0, "{}").WithDuration(500);
            RequestUsageRecord record = RequestUsageRecord.Create(
                UsageScenario.Review,
                "deepseek-chat",
                result,
                new string('a', 200),
                new string('b', 60),
                FixedTime);

            Assert.AreEqual(
                "最近一次请求：审查 · 模型 deepseek-chat · 耗时 0.50s · 输入 100 / 输出 30 / 合计 130 tokens（按字符粗估） · 费用约 ¥0.0004（按粗估 token）",
                RequestUsageLog.FormatSummary(record));
        }

        [Test]
        public void FormatSummary_UnknownModel_MarksDefaultPrice()
        {
            RequestUsageRecord record = CreateSuccess(model: "my-proxy-model", promptTokens: 1000000, completionTokens: 0, totalTokens: 1000000);

            string summary = RequestUsageLog.FormatSummary(record);

            StringAssert.Contains("费用约 ¥2.0000（默认单价）", summary);
            StringAssert.Contains("模型 my-proxy-model", summary);
        }

        [Test]
        public void FormatSummary_Failure_ShowsErrorKindAndAttempts()
        {
            LLMResult result = LLMResult.Failure(LLMResult.ErrorKind.ServerError, "服务端错误", attempts: 3).WithDuration(2100);
            RequestUsageRecord record = RequestUsageRecord.Create(UsageScenario.ToolOperation, "deepseek-chat", result, "req", "resp", FixedTime);

            Assert.AreEqual(
                "最近一次请求：AI 操作 · 模型 deepseek-chat · 耗时 2.10s · 失败（ServerError） · 共尝试 3 次",
                RequestUsageLog.FormatSummary(record));
        }

        [Test]
        public void FormatSummary_RetriedSuccess_ShowsAttempts()
        {
            LLMResult result = LLMResult.Success("ok", 10, 5, 15, "{}", attempts: 3).WithDuration(450);
            RequestUsageRecord record = RequestUsageRecord.Create(UsageScenario.Chat, "deepseek-chat", result, "req", "resp", FixedTime);

            StringAssert.Contains("共尝试 3 次", RequestUsageLog.FormatSummary(record));
        }

        [Test]
        public void FormatSummary_Null_ReturnsEmptySummary()
        {
            Assert.AreEqual(RequestUsageLog.EmptySummary, RequestUsageLog.FormatSummary(null));
            StringAssert.Contains("尚无", RequestUsageLog.EmptySummary);
        }

        // ---------- Console 日志文案 ----------

        [Test]
        public void FormatConsoleLog_WithLogPath_AppendsPath()
        {
            RequestUsageRecord record = CreateSuccess();

            string text = RequestUsageLog.FormatConsoleLog(record, "F:/proj/Logs/ai-assistant-requests.jsonl", string.Empty);

            StringAssert.StartsWith("[AI 助手] 请求用量：对话 · 模型 deepseek-chat", text);
            StringAssert.Contains("已追加到请求日志 F:/proj/Logs/ai-assistant-requests.jsonl", text);
        }

        [Test]
        public void FormatConsoleLog_WithWriteError_ShowsError()
        {
            RequestUsageRecord record = CreateSuccess();

            string text = RequestUsageLog.FormatConsoleLog(record, "F:/proj/Logs/ai-assistant-requests.jsonl", "磁盘只读");

            StringAssert.Contains("请求日志写入失败：磁盘只读", text);
            Assert.IsFalse(text.Contains("已追加到请求日志"));
        }

        [Test]
        public void FormatConsoleLog_WithoutPathOrError_NoSuffix()
        {
            RequestUsageRecord record = CreateSuccess();

            string text = RequestUsageLog.FormatConsoleLog(record, null, null);

            Assert.AreEqual("[AI 助手] 请求用量：" + RequestUsageLog.FormatMetrics(record), text);
        }

        // ---------- 日志 JSON 行 ----------

        [Test]
        public void BuildJsonLine_Success_MatchesExpectedFields()
        {
            RequestUsageRecord record = CreateSuccess();

            string line = RequestUsageLog.BuildJsonLine(record);

            Assert.AreEqual(
                "{\"time\":\"2027-01-01 17:30:00\",\"scenario\":\"对话\",\"model\":\"deepseek-chat\",\"promptTokens\":1200," +
                "\"completionTokens\":300,\"totalTokens\":1500,\"tokensEstimated\":false,\"durationMs\":1234,\"attempts\":1," +
                "\"success\":true,\"errorKind\":\"\",\"costCny\":0.0048}",
                line);
        }

        [Test]
        public void BuildJsonLine_Failure_ShowsErrorKindAndFlags()
        {
            LLMResult result = LLMResult.Failure(LLMResult.ErrorKind.AuthError, "认证失败", attempts: 1).WithDuration(88);
            RequestUsageRecord record = RequestUsageRecord.Create(UsageScenario.GenerateScript, "deepseek-chat", result, "req", "resp", FixedTime);

            string line = RequestUsageLog.BuildJsonLine(record);

            StringAssert.Contains("\"scenario\":\"生成脚本\"", line);
            StringAssert.Contains("\"success\":false", line);
            StringAssert.Contains("\"errorKind\":\"AuthError\"", line);
            StringAssert.Contains("\"durationMs\":88", line);
            StringAssert.Contains("\"costCny\":0}", line);
        }

        [Test]
        public void BuildJsonLine_EscapesQuotesBackslashesAndNewlines()
        {
            LLMResult result = LLMResult.Success("ok", 1, 1, 2, "{}");
            RequestUsageRecord record = RequestUsageRecord.Create(UsageScenario.Chat, "a\"b\\c\nd", result, null, null, FixedTime);

            string line = RequestUsageLog.BuildJsonLine(record);

            StringAssert.Contains("\"model\":\"a\\\"b\\\\c\\nd\"", line);
        }

        [Test]
        public void BuildJsonLine_ContainsNoSecretFields()
        {
            RequestUsageRecord record = CreateSuccess();

            string line = RequestUsageLog.BuildJsonLine(record);

            Assert.IsFalse(line.IndexOf("sk-", StringComparison.OrdinalIgnoreCase) >= 0);
            Assert.IsFalse(line.IndexOf("Bearer", StringComparison.OrdinalIgnoreCase) >= 0);
            Assert.IsFalse(line.IndexOf("Authorization", StringComparison.OrdinalIgnoreCase) >= 0);
            Assert.IsFalse(line.IndexOf("apiKey", StringComparison.OrdinalIgnoreCase) >= 0);
            Assert.IsFalse(line.IndexOf("api_key", StringComparison.OrdinalIgnoreCase) >= 0);
            Assert.IsFalse(line.IndexOf("\"key\"", StringComparison.OrdinalIgnoreCase) >= 0);
            Assert.IsFalse(line.IndexOf("header", StringComparison.OrdinalIgnoreCase) >= 0);
        }
    }
}
