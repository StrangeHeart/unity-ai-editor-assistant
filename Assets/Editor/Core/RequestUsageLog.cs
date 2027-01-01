using System;
using System.Globalization;
using System.Text;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W6-02：请求用量记录的文案格式化与 JSON 行拼装（纯函数，不写文件、不读配置）。
    ///
    /// 约定：
    /// - 窗口底部摘要：`最近一次请求：对话 · 模型 deepseek-chat · 耗时 1.23s · 输入 1,422 / 输出 286 / 合计 1,708 tokens（服务端 usage） · 费用约 ¥0.0051`；
    ///   服务端没返回 usage 时 token 标「按字符粗估」、费用标「按粗估 token」；
    /// - 日志文件每行一条 JSON（JSON Lines，UTF-8 无 BOM，追加写入，由 <see cref="RequestUsageWriter"/> 落盘）；
    ///   **字段只有时间 / 场景 / 模型 / token / 耗时 / 尝试次数 / 成功与否 / 错误类别 / 费用，没有任何 Key 或请求头字段**；
    /// - 数字统一用不变文化格式化（避免中文系统出现逗号小数点），金额固定 4 位小数（`¥0.0051`），
    ///   这样日志与界面在不同区域设置下一致、可回归比较。
    /// </summary>
    public static class RequestUsageLog
    {
        /// <summary>窗口底部还没有任何请求时的占位说明。</summary>
        public const string EmptySummary = "最近一次请求：尚无（完成一次请求后，这里显示耗时、输入 / 输出 token 与费用估算）";

        /// <summary>请求场景的中文标签（写入摘要与日志的 scenario 字段）。</summary>
        public static string DescribeScenario(UsageScenario scenario)
        {
            switch (scenario)
            {
                case UsageScenario.Review:
                    return "审查";
                case UsageScenario.GenerateScript:
                    return "生成脚本";
                case UsageScenario.ToolSelect:
                    return "工具选择";
                case UsageScenario.ToolOperation:
                    return "AI 操作";
                default:
                    return "对话";
            }
        }

        /// <summary>
        /// 耗时文案：不足 1 分钟显示 `1.23s`（两位小数）；满 1 分钟显示 `1 分 5.00 秒`。负数按 0。
        /// </summary>
        public static string FormatDuration(long durationMilliseconds)
        {
            long ms = Math.Max(0, durationMilliseconds);
            if (ms < 60000)
            {
                return (ms / 1000.0).ToString("0.00", CultureInfo.InvariantCulture) + "s";
            }

            long minutes = ms / 60000;
            double seconds = (ms % 60000) / 1000.0;
            return $"{minutes} 分 {seconds.ToString("0.00", CultureInfo.InvariantCulture)} 秒";
        }

        /// <summary>费用文案：固定 4 位小数人民币，如 `¥0.0051`；负数按 0。</summary>
        public static string FormatCost(double costCny)
        {
            double value = double.IsNaN(costCny) || double.IsInfinity(costCny) ? 0 : Math.Max(0, costCny);
            return "¥" + value.ToString("0.0000", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// 指标片段（摘要与 Console 日志共用）：
        /// 成功：`对话 · 模型 deepseek-chat · 耗时 1.23s · 输入 1,422 / 输出 286 / 合计 1,708 tokens（服务端 usage） · 费用约 ¥0.0051`；
        /// 失败：`对话 · 模型 deepseek-chat · 耗时 0.12s · 失败（Timeout）`（失败不显示费用）。
        /// 重试过（Attempts &gt; 1）时追加 ` · 共尝试 N 次`。
        /// </summary>
        public static string FormatMetrics(RequestUsageRecord record)
        {
            if (record == null)
            {
                throw new ArgumentNullException(nameof(record));
            }

            StringBuilder builder = new StringBuilder();
            builder.Append(DescribeScenario(record.Scenario));
            builder.Append(" · 模型 ").Append(record.Model);
            builder.Append(" · 耗时 ").Append(FormatDuration(record.DurationMilliseconds));

            if (record.IsSuccess)
            {
                string tokenSource = record.TokensEstimated ? "按字符粗估" : "服务端 usage";
                builder.Append(" · 输入 ").Append(record.PromptTokens.ToString("N0", CultureInfo.InvariantCulture));
                builder.Append(" / 输出 ").Append(record.CompletionTokens.ToString("N0", CultureInfo.InvariantCulture));
                builder.Append(" / 合计 ").Append(record.TotalTokens.ToString("N0", CultureInfo.InvariantCulture));
                builder.Append(" tokens（").Append(tokenSource).Append("）");

                if (record.Attempts > 1)
                {
                    builder.Append(" · 共尝试 ").Append(record.Attempts).Append(" 次");
                }

                builder.Append(" · 费用约 ").Append(FormatCost(record.CostCny));
                if (!RequestCostEstimator.IsKnownModel(record.Model))
                {
                    builder.Append("（默认单价）");
                }

                if (record.TokensEstimated)
                {
                    builder.Append("（按粗估 token）");
                }
            }
            else
            {
                builder.Append(" · 失败（").Append(string.IsNullOrEmpty(record.ErrorKind) ? "未知错误" : record.ErrorKind).Append("）");
                if (record.Attempts > 1)
                {
                    builder.Append(" · 共尝试 ").Append(record.Attempts).Append(" 次");
                }
            }

            return builder.ToString();
        }

        /// <summary>窗口底部摘要文案；record 为 null 时返回 <see cref="EmptySummary"/>。</summary>
        public static string FormatSummary(RequestUsageRecord record)
        {
            return record == null ? EmptySummary : "最近一次请求：" + FormatMetrics(record);
        }

        /// <summary>
        /// Console 日志文案：`[AI 助手] 请求用量：{指标}`，末尾注明已追加到哪个日志文件（logPath 为空且无错误时不加后缀）；
        /// writeError 非空时写「请求日志写入失败：原因」（失败不影响请求结果，由调用方用 Warning 打印）。
        /// </summary>
        public static string FormatConsoleLog(RequestUsageRecord record, string logPath, string writeError)
        {
            if (record == null)
            {
                throw new ArgumentNullException(nameof(record));
            }

            string text = "[AI 助手] 请求用量：" + FormatMetrics(record);
            if (!string.IsNullOrEmpty(writeError))
            {
                return text + "；请求日志写入失败：" + writeError;
            }

            if (!string.IsNullOrWhiteSpace(logPath))
            {
                return text + "；已追加到请求日志 " + logPath;
            }

            return text;
        }

        /// <summary>
        /// 拼装日志文件里的一行 JSON（不含换行符；调用方负责追加 `\n`）。
        /// 字段固定：time / scenario / model / promptTokens / completionTokens / totalTokens /
        /// tokensEstimated / durationMs / attempts / success / errorKind / costCny。
        /// 字符串做 JSON 转义；数字与布尔值用不变文化的小写形式；**不包含任何密钥或请求头字段**。
        /// </summary>
        public static string BuildJsonLine(RequestUsageRecord record)
        {
            if (record == null)
            {
                throw new ArgumentNullException(nameof(record));
            }

            StringBuilder builder = new StringBuilder(256);
            builder.Append("{\"time\":\"").Append(record.Timestamp.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append("\"");
            builder.Append(",\"scenario\":\"").Append(EscapeJsonString(DescribeScenario(record.Scenario))).Append("\"");
            builder.Append(",\"model\":\"").Append(EscapeJsonString(record.Model)).Append("\"");
            builder.Append(",\"promptTokens\":").Append(record.PromptTokens);
            builder.Append(",\"completionTokens\":").Append(record.CompletionTokens);
            builder.Append(",\"totalTokens\":").Append(record.TotalTokens);
            builder.Append(",\"tokensEstimated\":").Append(record.TokensEstimated ? "true" : "false");
            builder.Append(",\"durationMs\":").Append(record.DurationMilliseconds);
            builder.Append(",\"attempts\":").Append(record.Attempts);
            builder.Append(",\"success\":").Append(record.IsSuccess ? "true" : "false");
            builder.Append(",\"errorKind\":\"").Append(EscapeJsonString(record.ErrorKind)).Append("\"");
            builder.Append(",\"costCny\":").Append(record.CostCny.ToString("0.######", CultureInfo.InvariantCulture));
            builder.Append('}');
            return builder.ToString();
        }

        /// <summary>JSON 字符串转义（引号、反斜杠、换行 / 回车 / 制表符与其余控制字符）。</summary>
        internal static string EscapeJsonString(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            StringBuilder builder = new StringBuilder(value.Length + 8);
            for (int i = 0; i < value.Length; i++)
            {
                char ch = value[i];
                switch (ch)
                {
                    case '"':
                        builder.Append("\\\"");
                        break;
                    case '\\':
                        builder.Append("\\\\");
                        break;
                    case '\n':
                        builder.Append("\\n");
                        break;
                    case '\r':
                        builder.Append("\\r");
                        break;
                    case '\t':
                        builder.Append("\\t");
                        break;
                    default:
                        if (ch < 0x20)
                        {
                            builder.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            builder.Append(ch);
                        }
                        break;
                }
            }

            return builder.ToString();
        }
    }
}
