using System;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// 一次聊天请求的结果。
    /// 成功：<see cref="IsSuccess"/> 为 true，<see cref="Content"/> 是模型回复，token 用量见三个 Tokens 属性。
    /// 失败：<see cref="Kind"/> 区分错误类别，<see cref="ErrorMessage"/> 可直接展示给用户，
    /// <see cref="Attempts"/> 记录共尝试了几次（W2-03 起网络抖动 / 限流 / 5xx 会自动重试）。
    /// </summary>
    public sealed class LLMResult
    {
        /// <summary>失败类别。</summary>
        public enum ErrorKind
        {
            None = 0,
            ConfigError,
            NetworkError,
            Timeout,
            HttpError,
            AuthError,
            InsufficientBalance,
            RateLimited,
            ServerError,
            ParseError,
            Cancelled
        }

        public bool IsSuccess { get; private set; }
        public ErrorKind Kind { get; private set; }
        public string Content { get; private set; }
        public string ErrorMessage { get; private set; }
        public long StatusCode { get; private set; }
        public string RawBody { get; private set; }

        /// <summary>
        /// 模型返回的 finish_reason（如 "stop"、"length"）；未收到或未知时为空字符串。
        /// W5-01 修正：生成脚本请求用它判断是否因 max_tokens 被截断（"length"）。
        /// </summary>
        public string FinishReason { get; private set; }

        public int PromptTokens { get; private set; }
        public int CompletionTokens { get; private set; }
        public int TotalTokens { get; private set; }

        /// <summary>本次调用共尝试了几次（1 表示首次即成功或未重试）。</summary>
        public int Attempts { get; private set; }

        private LLMResult()
        {
        }

        /// <summary>构造成功结果。</summary>
        public static LLMResult Success(string content, int promptTokens, int completionTokens, int totalTokens, string rawBody, int attempts = 1, string finishReason = null)
        {
            return new LLMResult
            {
                IsSuccess = true,
                Kind = ErrorKind.None,
                Content = content ?? string.Empty,
                ErrorMessage = string.Empty,
                RawBody = rawBody ?? string.Empty,
                FinishReason = finishReason ?? string.Empty,
                PromptTokens = promptTokens,
                CompletionTokens = completionTokens,
                TotalTokens = totalTokens,
                Attempts = attempts
            };
        }

        /// <summary>构造失败结果。</summary>
        public static LLMResult Failure(ErrorKind kind, string errorMessage, long statusCode = 0, string rawBody = null, int attempts = 1)
        {
            return new LLMResult
            {
                IsSuccess = false,
                Kind = kind,
                Content = string.Empty,
                ErrorMessage = errorMessage ?? "未知错误",
                StatusCode = statusCode,
                RawBody = rawBody ?? string.Empty,
                FinishReason = string.Empty,
                Attempts = attempts
            };
        }

        /// <summary>只有临时性错误才值得重试：超时、网络失败、限流（429）、服务端错误（5xx）。</summary>
        public static bool IsRetryable(ErrorKind kind)
        {
            switch (kind)
            {
                case ErrorKind.Timeout:
                case ErrorKind.NetworkError:
                case ErrorKind.RateLimited:
                case ErrorKind.ServerError:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>返回一份仅更新尝试次数的副本（结果对象本身对外只读）。</summary>
        internal LLMResult WithAttempts(int attempts)
        {
            return new LLMResult
            {
                IsSuccess = IsSuccess,
                Kind = Kind,
                Content = Content,
                ErrorMessage = ErrorMessage,
                StatusCode = StatusCode,
                RawBody = RawBody,
                FinishReason = FinishReason,
                PromptTokens = PromptTokens,
                CompletionTokens = CompletionTokens,
                TotalTokens = TotalTokens,
                Attempts = attempts
            };
        }
    }
}
