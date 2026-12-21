using System;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// 一次聊天请求的结果。
    /// 成功：<see cref="IsSuccess"/> 为 true，<see cref="Content"/> 是模型回复，token 用量见三个 Tokens 属性。
    /// 失败：<see cref="Kind"/> 区分错误类别（配置 / 网络 / HTTP / JSON 解析 / 取消），<see cref="ErrorMessage"/> 可直接展示给用户。
    /// W2-03 会在 Kind 基础上细化 401/429/5xx 的提示与重试。
    /// </summary>
    public sealed class LLMResult
    {
        /// <summary>失败类别。</summary>
        public enum ErrorKind
        {
            None = 0,
            ConfigError,
            NetworkError,
            HttpError,
            ParseError,
            Cancelled
        }

        public bool IsSuccess { get; private set; }
        public ErrorKind Kind { get; private set; }
        public string Content { get; private set; }
        public string ErrorMessage { get; private set; }
        public long StatusCode { get; private set; }
        public string RawBody { get; private set; }
        public int PromptTokens { get; private set; }
        public int CompletionTokens { get; private set; }
        public int TotalTokens { get; private set; }

        private LLMResult()
        {
        }

        /// <summary>构造成功结果。</summary>
        public static LLMResult Success(string content, int promptTokens, int completionTokens, int totalTokens, string rawBody)
        {
            return new LLMResult
            {
                IsSuccess = true,
                Kind = ErrorKind.None,
                Content = content ?? string.Empty,
                ErrorMessage = string.Empty,
                RawBody = rawBody ?? string.Empty,
                PromptTokens = promptTokens,
                CompletionTokens = completionTokens,
                TotalTokens = totalTokens
            };
        }

        /// <summary>构造失败结果。</summary>
        public static LLMResult Failure(ErrorKind kind, string errorMessage, long statusCode = 0, string rawBody = null)
        {
            return new LLMResult
            {
                IsSuccess = false,
                Kind = kind,
                Content = string.Empty,
                ErrorMessage = errorMessage ?? "未知错误",
                StatusCode = statusCode,
                RawBody = rawBody ?? string.Empty
            };
        }
    }
}
