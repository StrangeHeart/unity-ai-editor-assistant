using System;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W6-02：按 token 估算单次请求费用（人民币，仅供参考）。
    ///
    /// 约定：
    /// - 单价按「每百万 token」计，只用于窗口底部的费用估算与请求日志，**不是账单**：
    ///   真实扣费以服务商账单为准，缓存命中 / 错峰折扣 / 阶梯价都不在这里体现；
    /// - 默认按 DeepSeek 公开价目估算：deepseek-chat 输入 2 元 / 输出 8 元（每百万 token），
    ///   deepseek-reasoner 输入 4 元 / 输出 16 元；其他模型（含代理改名）按默认单价估算；
    /// - token 数优先用服务端返回的 usage；没有 usage 时由调用方按字符数粗估后再传进来；
    /// - 纯函数、不读配置、不写文件，方便单测。
    /// </summary>
    public static class RequestCostEstimator
    {
        /// <summary>未知模型、或没有单价表时使用的默认输入单价（元 / 百万 token）。</summary>
        public const double DefaultInputPricePerMillion = 2.0;

        /// <summary>未知模型、或没有单价表时使用的默认输出单价（元 / 百万 token）。</summary>
        public const double DefaultOutputPricePerMillion = 8.0;

        /// <summary>DeepSeek 对话模型输入单价（元 / 百万 token，按公开价目估算）。</summary>
        public const double DeepSeekChatInputPricePerMillion = 2.0;

        /// <summary>DeepSeek 对话模型输出单价（元 / 百万 token，按公开价目估算）。</summary>
        public const double DeepSeekChatOutputPricePerMillion = 8.0;

        /// <summary>DeepSeek 推理模型输入单价（元 / 百万 token，按公开价目估算）。</summary>
        public const double DeepSeekReasonerInputPricePerMillion = 4.0;

        /// <summary>DeepSeek 推理模型输出单价（元 / 百万 token，按公开价目估算）。</summary>
        public const double DeepSeekReasonerOutputPricePerMillion = 16.0;

        /// <summary>
        /// 估算本次请求费用（元）：输入 token × 输入单价 + 输出 token × 输出单价（单价按每百万 token 计）。
        /// token 传负数按 0 处理；模型名为空 / 未知时按默认单价估算。
        /// </summary>
        public static double Estimate(string model, int promptTokens, int completionTokens)
        {
            double inputPrice;
            double outputPrice;
            ResolvePrice(model, out inputPrice, out outputPrice);

            int prompt = Math.Max(0, promptTokens);
            int completion = Math.Max(0, completionTokens);
            return prompt / 1000000.0 * inputPrice + completion / 1000000.0 * outputPrice;
        }

        /// <summary>
        /// 按模型名取每百万 token 的输入 / 输出单价（元）：
        /// 名字里含 "reasoner" → 推理模型价；含 "deepseek-chat" 或就是 "deepseek" → 对话模型价；其余 → 默认价。
        /// 用包含匹配是为了兼容代理在模型名后加前缀 / 后缀的情况。
        /// </summary>
        public static void ResolvePrice(string model, out double inputPricePerMillion, out double outputPricePerMillion)
        {
            string normalized = (model ?? string.Empty).Trim().ToLowerInvariant();
            if (normalized.Contains("reasoner"))
            {
                inputPricePerMillion = DeepSeekReasonerInputPricePerMillion;
                outputPricePerMillion = DeepSeekReasonerOutputPricePerMillion;
                return;
            }

            if (normalized.Contains("deepseek-chat") || normalized == "deepseek")
            {
                inputPricePerMillion = DeepSeekChatInputPricePerMillion;
                outputPricePerMillion = DeepSeekChatOutputPricePerMillion;
                return;
            }

            inputPricePerMillion = DefaultInputPricePerMillion;
            outputPricePerMillion = DefaultOutputPricePerMillion;
        }

        /// <summary>是否命中了单价表里的模型（用于在摘要 / 日志里标注「按默认价估算」）。</summary>
        public static bool IsKnownModel(string model)
        {
            string normalized = (model ?? string.Empty).Trim().ToLowerInvariant();
            return normalized.Contains("reasoner") || normalized.Contains("deepseek-chat") || normalized == "deepseek";
        }
    }
}
