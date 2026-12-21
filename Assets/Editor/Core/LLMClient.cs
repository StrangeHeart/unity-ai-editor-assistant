using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// LLM 客户端（W2-02）：用 UnityWebRequest 异步 POST 到 OpenAI 兼容接口的 /chat/completions，
    /// 再用 JsonUtility 解析 choices[0].message.content。
    ///
    /// 约定：
    /// - 不阻塞编辑器主线程：请求发出后通过 await 让出主线程，不卡 OnGUI。
    /// - 不打印 Key：日志只打印地址、模型名与请求体（请求体里不含 Key）。
    /// - 错误分三类：网络失败（NetworkError）、HTTP 4xx/5xx（HttpError）、JSON 解析失败（ParseError）；另支持取消（Cancelled）。
    /// - 超时、按状态码细化提示与重试属于 W2-03，本类暂不实现。
    /// </summary>
    public sealed class LLMClient
    {
        public const int DefaultMaxTokens = 1024;
        private const string LogPrefix = "[LLMClient]";

        private readonly LLMConfig _config;

        public LLMClient(LLMConfig config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
        }

        /// <summary>
        /// 发送一条用户消息并等待模型回复。网络/解析问题不会抛异常，统一转成 <see cref="LLMResult"/> 返回。
        /// </summary>
        /// <param name="prompt">用户输入的问题（非空）。</param>
        /// <param name="cancellationToken">用于取消请求；取消后返回 Kind = Cancelled 的结果。</param>
        public async Task<LLMResult> SendChatAsync(string prompt, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(prompt))
            {
                throw new ArgumentException("prompt 不能为空。", nameof(prompt));
            }

            if (!_config.IsValid)
            {
                return LLMResult.Failure(LLMResult.ErrorKind.ConfigError, _config.ValidationError);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                return LLMResult.Failure(LLMResult.ErrorKind.Cancelled, "请求已取消。");
            }

            string requestJson = BuildRequestBody(_config.Model, prompt, DefaultMaxTokens);
            string url = _config.ChatCompletionsUrl;

            // 验收要求：请求体打印到 Console，且与 curl / Postman 验证过的一致（请求体不含 Key）。
            Debug.Log($"{LogPrefix} POST {url}\n请求体: {requestJson}");

            // 取消回调可能在任意线程触发；先记下主线程的同步上下文，Abort 时再 Post 回主线程。
            SynchronizationContext mainThreadContext = SynchronizationContext.Current;
            bool isFinished = false;

            using (UnityWebRequest request = BuildRequest(url, _config.ApiKey, requestJson))
            using (cancellationToken.Register(() => AbortRequest(request, mainThreadContext, () => isFinished)))
            {
                UnityWebRequestAsyncOperation operation = request.SendWebRequest();

                // UnityWebRequest 是异步操作：每帧让出主线程，等编辑器下一次更新时再检查是否完成。
                // Task.Yield 会把续体排回 Unity 主线程，因此后面的代码仍在主线程执行，可以安全操作 UI。
                while (!operation.isDone)
                {
                    await Task.Yield();
                }

                isFinished = true;

                if (cancellationToken.IsCancellationRequested)
                {
                    Debug.Log($"{LogPrefix} 请求已取消。");
                    return LLMResult.Failure(LLMResult.ErrorKind.Cancelled, "请求已取消。");
                }

                return HandleResponse(request);
            }
        }

        /// <summary>把取消请求转成主线程上的 Abort；请求已结束则忽略。</summary>
        private static void AbortRequest(UnityWebRequest request, SynchronizationContext mainThreadContext, Func<bool> isFinished)
        {
            if (isFinished())
            {
                return;
            }

            if (mainThreadContext != null)
            {
                mainThreadContext.Post(_ =>
                {
                    if (!isFinished() && request != null && !request.isDone)
                    {
                        request.Abort();
                    }
                }, null);
            }
            else if (request != null && !request.isDone)
            {
                request.Abort();
            }
        }

        /// <summary>按 UnityWebRequest 的结果分类：成功 → 解析 JSON；HTTP 4xx/5xx → HttpError；其余 → NetworkError。</summary>
        private static LLMResult HandleResponse(UnityWebRequest request)
        {
            string responseBody = request.downloadHandler != null ? request.downloadHandler.text : string.Empty;

            if (request.result == UnityWebRequest.Result.Success)
            {
                LLMResult result = ParseResponse(responseBody);
                if (result.IsSuccess)
                {
                    Debug.Log($"{LogPrefix} 请求成功：prompt_tokens={result.PromptTokens}，completion_tokens={result.CompletionTokens}，total_tokens={result.TotalTokens}");
                }
                else
                {
                    Debug.LogWarning($"{LogPrefix} 响应解析失败：{result.ErrorMessage}");
                }

                return result;
            }

            if (request.result == UnityWebRequest.Result.ProtocolError)
            {
                // HTTP 4xx/5xx：优先展示接口返回的 error.message，没有则回退到状态码与 request.error。
                string apiMessage = TryExtractErrorMessage(responseBody);
                string message = string.IsNullOrEmpty(apiMessage)
                    ? $"HTTP {request.responseCode}：{request.error}"
                    : $"HTTP {request.responseCode}：{apiMessage}";
                Debug.LogWarning($"{LogPrefix} {message}");
                return LLMResult.Failure(LLMResult.ErrorKind.HttpError, message, request.responseCode, responseBody);
            }

            // ConnectionError / DataProcessingError：DNS 解析失败、无法连接、连接被断开等网络层问题。
            string networkMessage = $"网络请求失败：{request.error}";
            Debug.LogWarning($"{LogPrefix} {networkMessage}");
            return LLMResult.Failure(LLMResult.ErrorKind.NetworkError, networkMessage, request.responseCode, responseBody);
        }

        /// <summary>拼装请求体 JSON：model / messages / stream / max_tokens（与 W1-05 验证过的接口格式一致）。</summary>
        internal static string BuildRequestBody(string model, string prompt, int maxTokens)
        {
            ChatRequestBody body = new ChatRequestBody
            {
                model = model,
                messages = new[] { new ChatMessage { role = "user", content = prompt } },
                stream = false,
                max_tokens = maxTokens
            };
            return JsonUtility.ToJson(body);
        }

        /// <summary>构造 UnityWebRequest：UTF-8 JSON 请求体 + Bearer 鉴权头（Key 只在请求头里，不写日志）。</summary>
        private static UnityWebRequest BuildRequest(string url, string apiKey, string requestJson)
        {
            UnityWebRequest request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST);
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(requestJson));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
            request.SetRequestHeader("Authorization", $"Bearer {apiKey}");
            return request;
        }

        /// <summary>解析成功响应：取 choices[0].message.content 与 usage；结构不对归为 ParseError。</summary>
        internal static LLMResult ParseResponse(string responseBody)
        {
            if (string.IsNullOrWhiteSpace(responseBody))
            {
                return LLMResult.Failure(LLMResult.ErrorKind.ParseError, "响应体为空，无法解析 JSON。");
            }

            ChatResponse response;
            try
            {
                response = JsonUtility.FromJson<ChatResponse>(responseBody);
            }
            catch (ArgumentException ex)
            {
                return LLMResult.Failure(LLMResult.ErrorKind.ParseError, $"响应不是合法 JSON：{ex.Message}", 0, responseBody);
            }

            if (response == null
                || response.choices == null
                || response.choices.Length == 0
                || response.choices[0] == null
                || response.choices[0].message == null)
            {
                return LLMResult.Failure(LLMResult.ErrorKind.ParseError, "响应 JSON 缺少 choices[0].message。", 0, responseBody);
            }

            string content = response.choices[0].message.content ?? string.Empty;
            Usage usage = response.usage;
            int promptTokens = usage != null ? usage.prompt_tokens : 0;
            int completionTokens = usage != null ? usage.completion_tokens : 0;
            int totalTokens = usage != null ? usage.total_tokens : 0;
            return LLMResult.Success(content, promptTokens, completionTokens, totalTokens, responseBody);
        }

        /// <summary>从错误响应体里取 error.message（如 401 的 "Authentication Fails"）；不是 JSON 时返回 null。</summary>
        internal static string TryExtractErrorMessage(string responseBody)
        {
            if (string.IsNullOrWhiteSpace(responseBody))
            {
                return null;
            }

            try
            {
                ErrorResponse error = JsonUtility.FromJson<ErrorResponse>(responseBody);
                if (error != null && error.error != null)
                {
                    return error.error.message;
                }
            }
            catch (ArgumentException)
            {
                // 错误响应体不是 JSON（例如网关返回的 HTML），忽略并回退到 HTTP 状态码提示。
            }

            return null;
        }

        // ---------- 以下为 OpenAI 兼容接口的 JSON DTO ----------
        // 字段名必须与接口 JSON 键名一致（JsonUtility 按字段名序列化/反序列化），因此不按 _camelCase 命名。

        [Serializable]
        private sealed class ChatMessage
        {
            public string role = string.Empty;
            public string content = string.Empty;
        }

        [Serializable]
        private sealed class ChatRequestBody
        {
            public string model = string.Empty;
            public ChatMessage[] messages = Array.Empty<ChatMessage>();
            public bool stream = false;
            public int max_tokens = 0;
        }

        [Serializable]
        private sealed class ChatResponse
        {
            public Choice[] choices = null;
            public Usage usage = null;
        }

        [Serializable]
        private sealed class Choice
        {
            public ChatMessage message = null;
        }

        [Serializable]
        private sealed class Usage
        {
            public int prompt_tokens = 0;
            public int completion_tokens = 0;
            public int total_tokens = 0;
        }

        [Serializable]
        private sealed class ErrorResponse
        {
            public ErrorDetail error = null;
        }

        [Serializable]
        private sealed class ErrorDetail
        {
            public string message = string.Empty;
            public string type = string.Empty;
            public string code = string.Empty;
        }
    }
}
