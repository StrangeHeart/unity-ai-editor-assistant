using System.Globalization;
using UnityEditor;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W6-01：请求参数设置（温度 / 最大 token / 超时）。
    ///
    /// 存储与生效方式：
    /// - 三个参数都存 EditorPrefs（按 Unity 编辑器偏好保存，不入库、不写进项目文件），与窗口开关（System Prompt / 附上选中的脚本）同一套做法；
    /// - 窗口每次发请求前都会调用 <see cref="CreateClient"/> 重新读取一次，所以改完设置**不需要重启 Unity、不需要重新编译**，
    ///   下一次请求立即按新参数发出（已发出的请求不受影响，因为参数在创建客户端时已快照）；
    /// - 不管理 Key / baseUrl / model：它们仍在仓库外本地配置 + 环境变量里（见 <see cref="LLMConfig"/>）。
    ///
    /// 边界与钳制（防止坏值让请求体非法或永不超时）：
    /// - 温度 temperature：0 ~ 2，默认 1.0（与不传 temperature 时服务端默认一致，保证旧行为不变）；
    /// - 最大 token max_tokens：64 ~ 8192，默认 1024（<see cref="LLMClient.DefaultMaxTokens"/>）；
    ///   生成脚本请求会在窗口侧取「设置值」与 <see cref="ScriptGenerationPrompt.MaxTokens"/> 的较大值，避免长脚本被截断；
    /// - 超时 timeoutSeconds：1 ~ 300 秒，默认 30（流式请求按「多久没收到新内容」的空闲超时计，见 <see cref="LLMClient"/>）。
    ///
    /// 约定：本类只做「读 / 写 / 钳制 / 创建客户端 / 文案」，不直接发请求，便于单测。
    /// </summary>
    public static class LLMRequestSettings
    {
        public const double DefaultTemperature = 1.0;
        public const int DefaultMaxTokens = LLMClient.DefaultMaxTokens;
        public const int DefaultTimeoutSeconds = LLMClient.DefaultTimeoutSeconds;

        public const double MinTemperature = 0.0;
        public const double MaxTemperature = 2.0;
        public const int MinMaxTokens = 64;
        public const int MaxMaxTokens = 8192;
        public const int MinTimeoutSeconds = 1;
        public const int MaxTimeoutSeconds = 300;

        public const string TemperaturePrefKey = "UnityAiAssistant.Request.Temperature";
        public const string MaxTokensPrefKey = "UnityAiAssistant.Request.MaxTokens";
        public const string TimeoutSecondsPrefKey = "UnityAiAssistant.Request.TimeoutSeconds";

        /// <summary>温度（0 ~ 2，默认 1.0）。写入时自动钳制并保留两位小数。</summary>
        public static double Temperature
        {
            get { return ClampTemperature(EditorPrefs.GetFloat(TemperaturePrefKey, (float)DefaultTemperature)); }
            set { EditorPrefs.SetFloat(TemperaturePrefKey, (float)ClampTemperature(value)); }
        }

        /// <summary>单次请求默认最大 token（64 ~ 8192，默认 1024）。</summary>
        public static int MaxTokens
        {
            get { return ClampMaxTokens(EditorPrefs.GetInt(MaxTokensPrefKey, DefaultMaxTokens)); }
            set { EditorPrefs.SetInt(MaxTokensPrefKey, ClampMaxTokens(value)); }
        }

        /// <summary>单次请求超时秒数（1 ~ 300，默认 30）。</summary>
        public static int TimeoutSeconds
        {
            get { return ClampTimeoutSeconds(EditorPrefs.GetInt(TimeoutSecondsPrefKey, DefaultTimeoutSeconds)); }
            set { EditorPrefs.SetInt(TimeoutSecondsPrefKey, ClampTimeoutSeconds(value)); }
        }

        /// <summary>恢复三项请求参数的默认值（写回 EditorPrefs）。</summary>
        public static void ResetToDefaults()
        {
            Temperature = DefaultTemperature;
            MaxTokens = DefaultMaxTokens;
            TimeoutSeconds = DefaultTimeoutSeconds;
        }

        /// <summary>钳制温度到 [0, 2] 并保留两位小数；NaN 退回默认值。</summary>
        public static double ClampTemperature(double value)
        {
            if (double.IsNaN(value))
            {
                return DefaultTemperature;
            }
            if (value < MinTemperature)
            {
                return MinTemperature;
            }
            if (value > MaxTemperature)
            {
                return MaxTemperature;
            }
            return System.Math.Round(value, 2);
        }

        /// <summary>钳制 max_tokens 到 [64, 8192]。</summary>
        public static int ClampMaxTokens(int value)
        {
            if (value < MinMaxTokens)
            {
                return MinMaxTokens;
            }
            if (value > MaxMaxTokens)
            {
                return MaxMaxTokens;
            }
            return value;
        }

        /// <summary>钳制超时秒数到 [1, 300]。</summary>
        public static int ClampTimeoutSeconds(int value)
        {
            if (value < MinTimeoutSeconds)
            {
                return MinTimeoutSeconds;
            }
            if (value > MaxTimeoutSeconds)
            {
                return MaxTimeoutSeconds;
            }
            return value;
        }

        /// <summary>
        /// 用当前设置创建 <see cref="LLMClient"/>：每次请求前调用即拿到最新参数（无需重启 / 重编译）。
        /// 温度与默认 max_tokens 传给客户端；超时传给客户端作为超时秒数。
        /// </summary>
        public static LLMClient CreateClient(LLMConfig config)
        {
            return new LLMClient(
                config,
                TimeoutSeconds,
                LLMClient.DefaultMaxRetries,
                LLMClient.DefaultRetryBaseDelayMilliseconds,
                Temperature,
                MaxTokens);
        }

        /// <summary>当前设置的单行摘要（设置页状态行 / 窗口顶部参数行使用）。</summary>
        public static string FormatSummary()
        {
            return FormatSummary(Temperature, MaxTokens, TimeoutSeconds);
        }

        /// <summary>按指定值拼单行摘要（纯函数，便于单测）。</summary>
        public static string FormatSummary(double temperature, int maxTokens, int timeoutSeconds)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "温度 {0:0.0#} · 最大 {1} tokens · 超时 {2}s",
                temperature,
                maxTokens,
                timeoutSeconds);
        }
    }
}
