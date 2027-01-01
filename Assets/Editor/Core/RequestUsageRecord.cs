using System;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W6-02：请求场景（只用于日志 / 窗口摘要里的中文标签，不参与请求逻辑）。
    /// </summary>
    public enum UsageScenario
    {
        /// <summary>普通对话（输入框「发送」）。</summary>
        Chat = 0,

        /// <summary>代码审查（「审查选中脚本」）。</summary>
        Review,

        /// <summary>生成 Editor 脚本（「生成脚本」）。</summary>
        GenerateScript,

        /// <summary>工具选择（「仅测试选择」，只让模型选工具不执行）。</summary>
        ToolSelect,

        /// <summary>AI 操作（「执行 AI 操作」的每一轮请求与最后的总结轮）。</summary>
        ToolOperation
    }

    /// <summary>
    /// W6-02：一次 LLM 请求的用量记录（模型、输入 / 输出 token、耗时、费用估算、成功与否）。
    ///
    /// 约定：
    /// - **只保存统计字段，不含 API Key / 请求头 / 鉴权信息**——写入日志文件与摘要的字段全部来自本类，
    ///   调用方也不会把 Key 传进来，从结构上保证「日志文件中无密钥」；
    /// - token 优先用服务端返回的 usage；服务端未返回（成功但 prompt / completion 都为 0）时按请求 / 回复字符数粗估，
    ///   并置 <see cref="TokensEstimated"/> = true（2 字符 / token，与 <see cref="ContextPacker.EstimateTokens(int)"/> 一致）；
    /// - 失败与取消不产生有效 token（记 0、费用 0），只保留错误类别与耗时；
    /// - 费用按 <see cref="RequestCostEstimator"/> 估算，仅供参考（不是账单）。
    /// </summary>
    public sealed class RequestUsageRecord
    {
        /// <summary>请求发生时间（本地时间，写日志用）。</summary>
        public DateTime Timestamp { get; }

        /// <summary>请求场景（对话 / 审查 / 生成脚本 / 工具选择 / AI 操作）。</summary>
        public UsageScenario Scenario { get; }

        /// <summary>请求使用的模型名（来自请求配置；为空时记「未配置」）。</summary>
        public string Model { get; }

        /// <summary>输入 token（服务端 usage 或按字符粗估）。</summary>
        public int PromptTokens { get; }

        /// <summary>输出 token（服务端 usage 或按字符粗估）。</summary>
        public int CompletionTokens { get; }

        /// <summary>合计 token（服务端 usage，缺失时按输入 + 输出）。</summary>
        public int TotalTokens { get; }

        /// <summary>token 是否来自字符粗估（true = 服务端没有返回 usage）。</summary>
        public bool TokensEstimated { get; }

        /// <summary>本次请求耗时（毫秒，含重试与退避等待）。</summary>
        public long DurationMilliseconds { get; }

        /// <summary>请求是否成功（失败含取消）。</summary>
        public bool IsSuccess { get; }

        /// <summary>失败类别（<see cref="LLMResult.ErrorKind"/> 名称）；成功时为空字符串。</summary>
        public string ErrorKind { get; }

        /// <summary>共尝试了几次（1 = 首次即成功或未重试）。</summary>
        public int Attempts { get; }

        /// <summary>费用估算（元，仅供参考）。</summary>
        public double CostCny { get; }

        public RequestUsageRecord(
            DateTime timestamp,
            UsageScenario scenario,
            string model,
            int promptTokens,
            int completionTokens,
            int totalTokens,
            bool tokensEstimated,
            long durationMilliseconds,
            bool isSuccess,
            string errorKind,
            int attempts,
            double costCny)
        {
            Timestamp = timestamp;
            Scenario = scenario;
            Model = string.IsNullOrWhiteSpace(model) ? "未配置" : model.Trim();
            PromptTokens = Math.Max(0, promptTokens);
            CompletionTokens = Math.Max(0, completionTokens);
            TotalTokens = Math.Max(0, totalTokens);
            TokensEstimated = tokensEstimated;
            DurationMilliseconds = Math.Max(0, durationMilliseconds);
            IsSuccess = isSuccess;
            ErrorKind = isSuccess ? string.Empty : (errorKind ?? string.Empty);
            Attempts = Math.Max(1, attempts);
            CostCny = Math.Max(0, costCny);
        }

        /// <summary>
        /// 从一次请求结果构造用量记录（纯函数，不读配置、不写文件）：
        /// - 失败 / 取消：token 与费用记 0，保留 <see cref="LLMResult.Kind"/> 与耗时；
        /// - 成功且服务端返回了 usage：直接用 prompt / completion / total；
        /// - 成功但没有 usage（都 0）：按 requestText / completionText 的字符数粗估（2 字符 / token）并标记为粗估。
        /// </summary>
        /// <param name="requestText">本次实际发送给模型的文本（用于没有 usage 时粗估输入 token；不落日志）。</param>
        /// <param name="completionText">本次模型返回的文本（用于没有 usage 时粗估输出 token；不落日志）。</param>
        public static RequestUsageRecord Create(
            UsageScenario scenario,
            string model,
            LLMResult result,
            string requestText,
            string completionText,
            DateTime timestamp)
        {
            if (result == null)
            {
                throw new ArgumentNullException(nameof(result));
            }

            string safeModel = string.IsNullOrWhiteSpace(model) ? "未配置" : model.Trim();
            long duration = Math.Max(0, result.DurationMilliseconds);
            int attempts = Math.Max(1, result.Attempts);

            if (!result.IsSuccess)
            {
                return new RequestUsageRecord(
                    timestamp,
                    scenario,
                    safeModel,
                    0,
                    0,
                    0,
                    false,
                    duration,
                    false,
                    result.Kind.ToString(),
                    attempts,
                    0);
            }

            int prompt = Math.Max(0, result.PromptTokens);
            int completion = Math.Max(0, result.CompletionTokens);
            int total = Math.Max(0, result.TotalTokens);
            bool estimated = false;

            if (prompt == 0 && completion == 0)
            {
                estimated = true;
                prompt = ContextPacker.EstimateTokens(requestText != null ? requestText.Length : 0);
                completion = ContextPacker.EstimateTokens(completionText != null ? completionText.Length : 0);
                total = prompt + completion;
            }
            else if (total == 0)
            {
                total = prompt + completion;
            }

            double cost = RequestCostEstimator.Estimate(safeModel, prompt, completion);
            return new RequestUsageRecord(
                timestamp,
                scenario,
                safeModel,
                prompt,
                completion,
                total,
                estimated,
                duration,
                true,
                string.Empty,
                attempts,
                cost);
        }
    }
}
