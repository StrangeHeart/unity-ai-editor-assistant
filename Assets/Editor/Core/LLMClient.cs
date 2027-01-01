using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// LLM 客户端（W2-02 / W2-03）：用 UnityWebRequest 异步 POST 到 OpenAI 兼容接口的 /chat/completions，
    /// 再用 JsonUtility 解析 choices[0].message.content。
    ///
    /// 约定：
    /// - 不阻塞编辑器主线程：请求发出后通过 await 让出主线程，不卡 OnGUI。
    /// - 不打印 Key：日志只打印地址、模型名与请求体（请求体里不含 Key）。
    /// - 错误分类：网络失败（NetworkError）/ 超时（Timeout）/ HTTP 4xx/5xx（按状态码细分 AuthError、
    ///   InsufficientBalance、RateLimited、ServerError、HttpError）/ JSON 解析失败（ParseError）/ 取消（Cancelled）。
    /// - W2-03：默认 30 秒超时；对临时性错误（超时、网络失败、429、5xx）按 1s、2s 退避自动重试最多 2 次；
    ///   401 / 402 / 400 / 422 等不可重试错误立即返回，并给出可操作的中文提示。
    /// - W2-05 Code Review 后：取消改为逐帧在主线程检查并 Abort（不再从取消回调线程调用 Abort）；
    ///   发送阶段的未预期异常统一转成 LLMResult；禁止自动跟随重定向（避免 Bearer 头被带到其他主机）；
    ///   超时关键字判断收敛到一处。
    /// - W3-01：新增流式请求 <see cref="SendChatStreamAsync"/>：请求体 stream=true，用 SseDownloadHandler 逐块接收，
    ///   每帧把新增的 delta.content 合并后回调给界面（逐字出现）。
    ///   流式的超时口径是「空闲超时」（多久没收到新字节），不是总时长超时，避免长回答被硬切；
    ///   重试只在还没向界面输出任何内容之前生效，避免重试导致半截回答重复。
    ///   非流式的 <see cref="SendChatAsync"/> 保留（接口兼容 + 单测使用）。
    /// - W3-03：请求体支持可选的 system 消息（在 messages 里排在 user 之前）；传入 null / 空白时不发 system 消息，
    ///   与旧请求体完全一致（便于同一问题在「有 / 无 System Prompt」下做对比）。System Prompt 文本见 <see cref="SystemPrompt.Default"/>。
    /// - W5-03：非流式 <see cref="SendChatAsync"/> 支持可选 toolsJson（<see cref="EditorToolDefinitions.BuildToolsJson()"/> 生成的
    ///   tools 数组）——请求体追加 "tools" 与 "tool_choice":"auto"；响应解析 choices[0].message.tool_calls 到
    ///   <see cref="LLMResult.ToolCalls"/>（模型只决定调用哪个工具与参数，不执行）。未传 toolsJson 时请求体与旧版逐字节一致。
    ///   流式请求暂不支持 tool_calls 增量。
    /// - W5-04：新增 <see cref="SendChatWithMessagesAsync"/>：用完整 messages JSON 数组发起非流式请求（工具调用多轮对话：
    ///   system / user / assistant(tool_calls) / tool），toolsJson 可继续携带或在总结轮传 null；重试 / 取消 / 解析逻辑与
    ///   <see cref="SendChatAsync"/> 共用同一个重试循环。
    /// - W6-01：支持请求参数 temperature 与默认 max_tokens：构造函数可传入可选的 temperature（0~2，传 null 时请求体不带
    ///   temperature 字段，与旧版逐字节一致）与 defaultMaxTokens；三个 Send* 方法不显式传 maxTokens（或传 0）时使用
    ///   defaultMaxTokens。窗口通过 <see cref="LLMRequestSettings.CreateClient"/> 创建客户端，改设置后下一次请求立即生效。
    /// - W6-02：三个 Send* 把从发出到返回的总耗时（毫秒，含重试与退避等待）写入
    ///   <see cref="LLMResult.DurationMilliseconds"/>，供窗口的请求用量 / 费用估算与日志使用；请求体、响应解析与错误分类不变。
    /// </summary>
    public sealed class LLMClient
    {
        public const int DefaultMaxTokens = 1024;
        public const int DefaultTimeoutSeconds = 30;
        public const int DefaultMaxRetries = 2;
        public const int DefaultRetryBaseDelayMilliseconds = 1000;
        private const string LogPrefix = "[LLMClient]";

        private readonly LLMConfig _config;
        private readonly int _timeoutSeconds;
        private readonly int _maxRetries;
        private readonly int _retryBaseDelayMilliseconds;
        private readonly double? _temperature;
        private readonly int _defaultMaxTokens;

        /// <summary>单次请求超时（秒）。</summary>
        public int TimeoutSeconds => _timeoutSeconds;

        /// <summary>失败后最多自动重试次数（总尝试次数 = MaxRetries + 1）。</summary>
        public int MaxRetries => _maxRetries;

        /// <summary>W6-01：请求体里的 temperature；为 null 表示不带该字段（保持旧请求体逐字节一致）。</summary>
        public double? Temperature => _temperature;

        /// <summary>W6-01：调用方未显式指定 maxTokens 时使用的默认值（与常量 <see cref="DefaultMaxTokens"/> 区分：这里可被设置覆盖）。</summary>
        public int DefaultRequestMaxTokens => _defaultMaxTokens;

        /// <param name="temperature">W6-01：可选温度（0 ~ 2）；为 null 时请求体不带 temperature 字段（旧行为不变）。</param>
        /// <param name="defaultMaxTokens">W6-01：未显式指定 maxTokens 时使用的默认最大 token（默认 1024）。</param>
        public LLMClient(
            LLMConfig config,
            int timeoutSeconds = DefaultTimeoutSeconds,
            int maxRetries = DefaultMaxRetries,
            int retryBaseDelayMilliseconds = DefaultRetryBaseDelayMilliseconds,
            double? temperature = null,
            int defaultMaxTokens = DefaultMaxTokens)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            if (timeoutSeconds <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(timeoutSeconds), "超时时间必须大于 0 秒。");
            }
            if (maxRetries < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxRetries), "重试次数不能为负数。");
            }
            if (retryBaseDelayMilliseconds < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(retryBaseDelayMilliseconds), "重试间隔不能为负数。");
            }
            if (temperature.HasValue && (double.IsNaN(temperature.Value) || temperature.Value < 0 || temperature.Value > 2))
            {
                throw new ArgumentOutOfRangeException(nameof(temperature), "温度必须在 0 ~ 2 之间。");
            }
            if (defaultMaxTokens <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(defaultMaxTokens), "max_tokens 必须大于 0。");
            }

            _timeoutSeconds = timeoutSeconds;
            _maxRetries = maxRetries;
            _retryBaseDelayMilliseconds = retryBaseDelayMilliseconds;
            _temperature = temperature;
            _defaultMaxTokens = defaultMaxTokens;
        }

        /// <summary>
        /// 发送一条用户消息并等待模型回复。网络/解析问题不会抛异常，统一转成 <see cref="LLMResult"/> 返回。
        /// 对临时性错误自动重试（最多 <see cref="MaxRetries"/> 次），最终结果里的 Attempts 是实际尝试次数。
        /// </summary>
        /// <param name="prompt">用户输入的问题（非空）。</param>
        /// <param name="cancellationToken">用于取消请求（含重试等待）；取消后返回 Kind = Cancelled 的结果。</param>
        /// <param name="systemPrompt">可选 System Prompt（W3-03）；为 null 或空白时请求体只有 user 消息。</param>
        /// <param name="toolsJson">
        /// 可选 tools JSON 数组（W5-03，形如 <see cref="EditorToolDefinitions.BuildToolsJson()"/> 的输出）；
        /// 为 null 或空白时不发 tools 字段，请求体与旧版完全一致。传入时请求体追加 "tools" 与 "tool_choice":"auto"。
        /// </param>
        public async Task<LLMResult> SendChatAsync(string prompt, CancellationToken cancellationToken = default, string systemPrompt = null, string toolsJson = null)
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

            string requestJson = BuildRequestBody(_config.Model, prompt, _defaultMaxTokens, stream: false, systemPrompt: systemPrompt, toolsJson: toolsJson, temperature: _temperature);
            string url = _config.ChatCompletionsUrl;

            // 验收要求：请求体打印到 Console，且与 curl / Postman 验证过的一致（请求体不含 Key）。
            string toolsLog = string.IsNullOrWhiteSpace(toolsJson) ? string.Empty : $"，已附带工具定义（{toolsJson.Trim().Length} 字符）";
            Debug.Log($"{LogPrefix} POST {url}（{FormatRequestParamsLog(_temperature, _defaultMaxTokens, _timeoutSeconds)}，{DescribeSystemPrompt(systemPrompt)}{toolsLog}）\n请求体: {requestJson}");

            System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
            LLMResult result = await SendRequestWithRetryAsync(url, requestJson, cancellationToken);
            return result.WithDuration(stopwatch.ElapsedMilliseconds);
        }

        /// <summary>
        /// W5-04：用完整的 messages JSON 数组发起非流式请求（工具调用多轮对话用）。
        /// messagesJson 由 <see cref="ToolConversation.ToMessagesJson"/> 生成（system / user / assistant(tool_calls) / tool）；
        /// toolsJson 传入时继续附带工具定义（模型可继续请求工具），为 null / 空白时不发 tools 字段（强制总结轮）。
        /// 超时、重试、取消、错误分类与响应解析都与 <see cref="SendChatAsync"/> 完全一致。
        /// </summary>
        /// <param name="messagesJson">完整的 messages JSON 数组（非空）。</param>
        /// <param name="cancellationToken">用于取消请求（含重试等待）。</param>
        /// <param name="toolsJson">可选 tools JSON 数组；为 null / 空白时不发 tools 字段。</param>
        /// <param name="maxTokens">
        /// 本次请求的 max_tokens；传 0（默认）时使用客户端的 <see cref="DefaultRequestMaxTokens"/>（W6-01 起由窗口设置决定，默认等于 <see cref="DefaultMaxTokens"/>）。
        /// </param>
        public async Task<LLMResult> SendChatWithMessagesAsync(
            string messagesJson,
            CancellationToken cancellationToken = default,
            string toolsJson = null,
            int maxTokens = 0)
        {
            if (string.IsNullOrWhiteSpace(messagesJson))
            {
                throw new ArgumentException("messagesJson 不能为空。", nameof(messagesJson));
            }

            if (maxTokens < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxTokens), "max_tokens 必须大于 0。");
            }

            int effectiveMaxTokens = maxTokens == 0 ? _defaultMaxTokens : maxTokens;

            if (!_config.IsValid)
            {
                return LLMResult.Failure(LLMResult.ErrorKind.ConfigError, _config.ValidationError);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                return LLMResult.Failure(LLMResult.ErrorKind.Cancelled, "请求已取消。");
            }

            string requestJson = BuildMessagesRequestBody(_config.Model, messagesJson, effectiveMaxTokens, toolsJson, _temperature);
            string url = _config.ChatCompletionsUrl;
            string toolsLog = string.IsNullOrWhiteSpace(toolsJson)
                ? "，不带 tools（总结轮）"
                : $"，已附带工具定义（{toolsJson.Trim().Length} 字符）";
            Debug.Log($"{LogPrefix} POST {url}（多轮消息，{FormatRequestParamsLog(_temperature, effectiveMaxTokens, _timeoutSeconds)}{toolsLog}）\n请求体: {requestJson}");

            System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
            LLMResult result = await SendRequestWithRetryAsync(url, requestJson, cancellationToken);
            return result.WithDuration(stopwatch.ElapsedMilliseconds);
        }

        /// <summary>
        /// 发送已拼好的请求体并按 <see cref="LLMResult.IsRetryable"/> 自动重试（SendChatAsync / SendChatWithMessagesAsync 共用）。
        /// 所有失败都转成 <see cref="LLMResult"/> 返回，不抛异常。
        /// </summary>
        private async Task<LLMResult> SendRequestWithRetryAsync(string url, string requestJson, CancellationToken cancellationToken)
        {
            int totalAttempts = _maxRetries + 1;
            LLMResult lastResult = null;

            for (int attempt = 1; attempt <= totalAttempts; attempt++)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return LLMResult.Failure(LLMResult.ErrorKind.Cancelled, "请求已取消。", 0, null, attempt - 1);
                }

                try
                {
                    lastResult = await SendOnceAsync(url, requestJson, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    return LLMResult.Failure(LLMResult.ErrorKind.Cancelled, "请求已取消。", 0, null, attempt);
                }
                catch (Exception ex)
                {
                    // W2-05 审查采纳：按方法注释的约定，所有失败都以 LLMResult 返回，不把异常抛给调用方。
                    // 正常路径（网络 / HTTP / 解析）已在 SendOnceAsync 内部分类；这里只兜底 BuildRequest、
                    // SendWebRequest、Abort 等环节可能冒出的未预期异常，避免编辑器窗口或调用方崩掉。
                    string unexpectedMessage = $"请求发送失败（未预期异常）：{ex.Message}";
                    Debug.LogWarning($"{LogPrefix} {unexpectedMessage}（{ex.GetType().Name}）");
                    lastResult = LLMResult.Failure(LLMResult.ErrorKind.NetworkError, unexpectedMessage);
                }

                if (lastResult.IsSuccess
                    || !LLMResult.IsRetryable(lastResult.Kind)
                    || attempt == totalAttempts)
                {
                    return lastResult.WithAttempts(attempt);
                }

                // 退避：第 1 次失败等 1s，第 2 次等 2s（可配置基准间隔）。
                int delayMilliseconds = _retryBaseDelayMilliseconds * (1 << (attempt - 1));
                Debug.LogWarning(
                    $"{LogPrefix} 第 {attempt}/{totalAttempts} 次请求失败（{lastResult.Kind}）：{lastResult.ErrorMessage}，" +
                    $"{(delayMilliseconds / 1000.0):0.#} 秒后重试。");

                if (delayMilliseconds > 0)
                {
                    try
                    {
                        await Task.Delay(delayMilliseconds, cancellationToken);
                    }
                    catch (OperationCanceledException)
                    {
                        return LLMResult.Failure(LLMResult.ErrorKind.Cancelled, "请求已取消。", 0, null, attempt);
                    }
                }
            }

            return lastResult ?? LLMResult.Failure(LLMResult.ErrorKind.NetworkError, "请求未执行。");
        }

        /// <summary>
        /// W3-01：流式发送（SSE，请求体 stream=true）。服务端每推来一块，就通过 <paramref name="onDelta"/> 回调增量文本
        /// （在主线程调用，每帧至多合并一次），全部内容同时累加到返回结果的 Content 中。
        ///
        /// 与 <see cref="SendChatAsync"/> 的差异：
        /// - 超时：这里是「空闲超时」——超过 <see cref="TimeoutSeconds"/> 秒没有收到任何新字节才算超时，
        ///   长回答不会因为总时长超过 30 秒被切断；普通请求仍是总时长超时。
        /// - 重试：只有在还没有向界面输出任何内容之前失败才自动重试（已输出内容后再重试会导致半截回答重复）。
        /// - 取消：中止请求并返回 Cancelled；已通过 onDelta 输出的文本由调用方自行保留。
        /// </summary>
        /// <param name="prompt">用户输入的问题（非空）。</param>
        /// <param name="onDelta">增量文本回调（可为 null，仅收集最终文本）。</param>
        /// <param name="cancellationToken">用于取消请求（含重试等待与空闲等待）。</param>
        /// <param name="systemPrompt">可选 System Prompt（W3-03）；为 null 或空白时请求体只有 user 消息。</param>
        /// <param name="maxTokens">
        /// 本次请求的 max_tokens；传 0（默认）时使用客户端的 <see cref="DefaultRequestMaxTokens"/>（W6-01 起由窗口设置决定，默认等于 <see cref="DefaultMaxTokens"/>）。
        /// W5-01 修正：生成完整脚本容易超过 1024 tokens，调用方可传入更大的值，避免回复在代码中间被截断（finish_reason = "length"）。
        /// </param>
        public async Task<LLMResult> SendChatStreamAsync(string prompt, Action<string> onDelta, CancellationToken cancellationToken = default, string systemPrompt = null, int maxTokens = 0)
        {
            if (string.IsNullOrWhiteSpace(prompt))
            {
                throw new ArgumentException("prompt 不能为空。", nameof(prompt));
            }

            if (maxTokens < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxTokens), "max_tokens 必须大于 0。");
            }

            int effectiveMaxTokens = maxTokens == 0 ? _defaultMaxTokens : maxTokens;

            if (!_config.IsValid)
            {
                return LLMResult.Failure(LLMResult.ErrorKind.ConfigError, _config.ValidationError);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                return LLMResult.Failure(LLMResult.ErrorKind.Cancelled, "请求已取消。");
            }

            string requestJson = BuildRequestBody(_config.Model, prompt, effectiveMaxTokens, stream: true, systemPrompt: systemPrompt, toolsJson: null, temperature: _temperature);
            string url = _config.ChatCompletionsUrl;
            Debug.Log($"{LogPrefix} POST {url}（流式，{FormatRequestParamsLog(_temperature, effectiveMaxTokens, _timeoutSeconds)}，{DescribeSystemPrompt(systemPrompt)}）\n请求体: {requestJson}");

            // W6-02：耗时覆盖整个 SendChatStreamAsync（含重试与退避等待），通过 LLMResult.DurationMilliseconds 交给窗口记用量。
            System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
            LLMResult result = await SendChatStreamWithRetryAsync(url, requestJson, onDelta, cancellationToken);
            return result.WithDuration(stopwatch.ElapsedMilliseconds);
        }

        /// <summary>
        /// W6-02：流式请求的重试循环（从 <see cref="SendChatStreamAsync"/> 抽出，让耗时统计只在公开入口做一次）。
        /// 只有在尚未向界面输出任何内容前失败才重试；已输出后直接返回失败，避免半截回答重复。
        /// </summary>
        private async Task<LLMResult> SendChatStreamWithRetryAsync(string url, string requestJson, Action<string> onDelta, CancellationToken cancellationToken)
        {
            int totalAttempts = _maxRetries + 1;
            LLMResult lastResult = null;

            // 所有增量都经过这层包装：即使调用方不关心增量，也能知道「是否已经输出过内容」，据此决定失败后能不能重试。
            bool anyDeltaDelivered = false;
            Action<string> wrappedDelta = text =>
            {
                anyDeltaDelivered = true;
                onDelta?.Invoke(text);
            };

            for (int attempt = 1; attempt <= totalAttempts; attempt++)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return LLMResult.Failure(LLMResult.ErrorKind.Cancelled, "请求已取消。", 0, null, attempt - 1);
                }

                try
                {
                    lastResult = await SendStreamOnceAsync(url, requestJson, wrappedDelta, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    return LLMResult.Failure(LLMResult.ErrorKind.Cancelled, "请求已取消。", 0, null, attempt);
                }
                catch (Exception ex)
                {
                    string unexpectedMessage = $"流式请求发送失败（未预期异常）：{ex.Message}";
                    Debug.LogWarning($"{LogPrefix} {unexpectedMessage}（{ex.GetType().Name}）");
                    lastResult = LLMResult.Failure(LLMResult.ErrorKind.NetworkError, unexpectedMessage);
                }

                if (lastResult.IsSuccess
                    || !LLMResult.IsRetryable(lastResult.Kind)
                    || attempt == totalAttempts
                    || anyDeltaDelivered)
                {
                    return lastResult.WithAttempts(attempt);
                }

                int delayMilliseconds = _retryBaseDelayMilliseconds * (1 << (attempt - 1));
                Debug.LogWarning(
                    $"{LogPrefix} 第 {attempt}/{totalAttempts} 次流式请求失败（{lastResult.Kind}）：{lastResult.ErrorMessage}，" +
                    $"{(delayMilliseconds / 1000.0):0.#} 秒后重试。");

                if (delayMilliseconds > 0)
                {
                    try
                    {
                        await Task.Delay(delayMilliseconds, cancellationToken);
                    }
                    catch (OperationCanceledException)
                    {
                        return LLMResult.Failure(LLMResult.ErrorKind.Cancelled, "请求已取消。", 0, null, attempt);
                    }
                }
            }

            return lastResult ?? LLMResult.Failure(LLMResult.ErrorKind.NetworkError, "请求未执行。");
        }

        /// <summary>
        /// 发送单次流式请求：逐帧从 SseDownloadHandler 取事件、在主线程回调增量文本；
        /// 空闲超过超时时间或取消时在主线程 Abort；请求结束后统一把结果分类为 LLMResult。
        /// </summary>
        private async Task<LLMResult> SendStreamOnceAsync(string url, string requestJson, Action<string> onDelta, CancellationToken cancellationToken)
        {
            SseDownloadHandler handler = new SseDownloadHandler();
            using (UnityWebRequest request = BuildRequest(url, _config.ApiKey, requestJson, handler))
            {
                // 流式请求关闭 UnityWebRequest 自带的整请求超时：一个 1000 token 的回答可能持续几十秒，
                // 按总时长 30 秒切断会误杀正常回答。改由下面的逐帧循环做「空闲超时」判断。
                request.timeout = 0;
                UnityWebRequestAsyncOperation operation = request.SendWebRequest();

                System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
                long lastReceivedBytes = 0;
                double lastActivitySeconds = 0;
                bool timedOut = false;

                StringBuilder content = new StringBuilder();
                int deltaCount = 0;

                while (!operation.isDone)
                {
                    // 先分发已到达的增量，再检查取消 / 空闲超时。
                    DispatchStreamEvents(handler, onDelta, content, ref deltaCount);

                    long receivedBytes = handler.ReceivedBytes;
                    if (receivedBytes != lastReceivedBytes)
                    {
                        lastReceivedBytes = receivedBytes;
                        lastActivitySeconds = stopwatch.Elapsed.TotalSeconds;
                    }

                    if (cancellationToken.IsCancellationRequested)
                    {
                        // W3-02：先在主线程 Abort 真正断开请求（服务端随之停止生成，不再消耗 token），再记录日志。
                        request.Abort();
                        Debug.Log(FormatStreamCancelLog(deltaCount, content.Length, stopwatch.Elapsed.TotalSeconds));
                        return LLMResult.Failure(LLMResult.ErrorKind.Cancelled, "请求已取消。");
                    }

                    if (stopwatch.Elapsed.TotalSeconds - lastActivitySeconds >= _timeoutSeconds)
                    {
                        timedOut = true;
                        request.Abort();
                        break;
                    }

                    await Task.Yield();
                }

                // 请求结束的那一帧可能刚好到达 [DONE] 与 usage，补分发一次。
                DispatchStreamEvents(handler, onDelta, content, ref deltaCount);

                if (cancellationToken.IsCancellationRequested)
                {
                    // 请求刚好在点击停止的同一帧结束：仍按取消返回（已收到的内容已通过 onDelta 输出并保留）。
                    Debug.Log(FormatStreamCancelLog(deltaCount, content.Length, stopwatch.Elapsed.TotalSeconds));
                    return LLMResult.Failure(LLMResult.ErrorKind.Cancelled, "请求已取消。");
                }

                if (timedOut)
                {
                    string timeoutMessage = $"流式请求超时（超过 {_timeoutSeconds} 秒没有收到新内容）：请检查网络连接，或稍后重试。";
                    Debug.LogWarning($"{LogPrefix} {timeoutMessage}");
                    return LLMResult.Failure(LLMResult.ErrorKind.Timeout, timeoutMessage);
                }

                return HandleStreamResponse(request, handler, content.ToString(), deltaCount);
            }
        }

        /// <summary>W3-02：流式请求被取消时的日志（含已收增量块/字符数与耗时，用于在 Console 确认请求确实已中止）。</summary>
        private static string FormatStreamCancelLog(int deltaCount, int contentLength, double elapsedSeconds)
        {
            return $"{LogPrefix} 流式请求已取消：已收到 {deltaCount} 个增量块、{contentLength} 字符，已中止 UnityWebRequest（发起后 {elapsedSeconds:0.00} 秒）。";
        }

        /// <summary>把队列里的 SSE 事件取出来：Delta 追加到 content，并每帧合并成一次 onDelta 回调（减少 UI 刷新次数）。</summary>
        private static void DispatchStreamEvents(SseDownloadHandler handler, Action<string> onDelta, StringBuilder content, ref int deltaCount)
        {
            List<SseEvent> events = handler.DrainEvents();
            if (events.Count == 0)
            {
                return;
            }

            StringBuilder frameDelta = null;
            for (int i = 0; i < events.Count; i++)
            {
                SseEvent sseEvent = events[i];
                if (sseEvent.Kind != SseEventKind.Delta || string.IsNullOrEmpty(sseEvent.Text))
                {
                    continue;
                }

                content.Append(sseEvent.Text);
                deltaCount++;
                if (frameDelta == null)
                {
                    frameDelta = new StringBuilder();
                }

                frameDelta.Append(sseEvent.Text);
            }

            if (frameDelta != null && onDelta != null)
            {
                onDelta(frameDelta.ToString());
            }
        }

        /// <summary>按流式请求的最终状态分类：成功（完成标记/usage）→ 成功结果；解析或接口错误 → 对应失败；HTTP/网络错误 → 复用已有中文分类。</summary>
        private LLMResult HandleStreamResponse(UnityWebRequest request, SseDownloadHandler handler, string content, int deltaCount)
        {
            if (request.result == UnityWebRequest.Result.Success)
            {
                if (handler.HasError)
                {
                    LLMResult.ErrorKind errorKind = handler.IsApiError
                        ? LLMResult.ErrorKind.ServerError
                        : LLMResult.ErrorKind.ParseError;
                    string errorMessage = handler.IsApiError
                        ? $"流式响应返回错误：{handler.ErrorMessage}"
                        : handler.ErrorMessage;
                    Debug.LogWarning($"{LogPrefix} {errorMessage}");
                    return LLMResult.Failure(errorKind, errorMessage, 0, handler.RawText);
                }

                bool completed = handler.IsDone || !string.IsNullOrEmpty(handler.FinishReason);
                if (!completed)
                {
                    // 连接正常关闭，但既没有 [DONE] 也没有 finish_reason：说明流被中途截断。
                    if (content.Length > 0)
                    {
                        string truncatedMessage = "流式响应提前结束（未收到 [DONE] 或 finish_reason）：已保留已收到的内容，请重试。";
                        Debug.LogWarning($"{LogPrefix} {truncatedMessage}（已收到 {deltaCount} 个增量块，{content.Length} 字符）");
                        return LLMResult.Failure(LLMResult.ErrorKind.ParseError, truncatedMessage, 0, handler.RawText);
                    }

                    const string interruptedMessage = "流式响应还没输出内容就结束了：连接可能被中断，请稍后重试。";
                    Debug.LogWarning($"{LogPrefix} {interruptedMessage}");
                    return LLMResult.Failure(LLMResult.ErrorKind.NetworkError, interruptedMessage);
                }

                Debug.Log(
                    $"{LogPrefix} 流式请求成功：prompt_tokens={handler.PromptTokens}，completion_tokens={handler.CompletionTokens}，" +
                    $"total_tokens={handler.TotalTokens}，finish_reason={handler.FinishReason}，增量块={deltaCount}，共 {content.Length} 字符");
                return LLMResult.Success(content, handler.PromptTokens, handler.CompletionTokens, handler.TotalTokens, handler.RawText, finishReason: handler.FinishReason);
            }

            if (request.result == UnityWebRequest.Result.ProtocolError)
            {
                long statusCode = request.responseCode;
                string rawBody = handler.RawText;
                string apiMessage = TryExtractErrorMessage(rawBody);
                string message = BuildHttpErrorMessage(statusCode, apiMessage);
                LLMResult.ErrorKind kind = ClassifyHttpStatus(statusCode);
                Debug.LogWarning($"{LogPrefix} {message}");
                return LLMResult.Failure(kind, message, statusCode, rawBody);
            }

            string rawError = request.error ?? string.Empty;
            LLMResult.ErrorKind networkKind = ClassifyNetworkError(rawError);
            string networkMessage = BuildNetworkErrorMessage(rawError, _timeoutSeconds);
            Debug.LogWarning($"{LogPrefix} {networkMessage}");
            return LLMResult.Failure(networkKind, networkMessage, request.responseCode, handler.RawText);
        }

        /// <summary>
        /// 发送单次请求：设置超时，逐帧等待完成；超时或取消时在主线程中止请求。
        /// W2-05 审查后去掉了「取消回调里 Abort」的机制：取消回调可能在后台线程触发，
        /// 而 UnityWebRequest 只能在主线程操作，因此改为在下面的逐帧循环里检查取消（延迟最多 1 帧）。
        /// </summary>
        private async Task<LLMResult> SendOnceAsync(string url, string requestJson, CancellationToken cancellationToken)
        {
            using (UnityWebRequest request = BuildRequest(url, _config.ApiKey, requestJson))
            {
                request.timeout = _timeoutSeconds;
                UnityWebRequestAsyncOperation operation = request.SendWebRequest();

                // 兜底计时：即使底层超时没有按预期触发，也保证不会无限等待。
                System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
                bool timedOut = false;

                // UnityWebRequest 是异步操作：每帧让出主线程，等编辑器下一次更新时再检查是否完成。
                // Task.Yield 会把续体排回 Unity 主线程，因此循环体与后面的代码都在主线程执行，可以安全操作 UI 与 Abort。
                while (!operation.isDone)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        Debug.Log($"{LogPrefix} 请求已取消。");
                        request.Abort();
                        return LLMResult.Failure(LLMResult.ErrorKind.Cancelled, "请求已取消。");
                    }

                    if (!timedOut && stopwatch.Elapsed.TotalSeconds >= _timeoutSeconds)
                    {
                        timedOut = true;
                        request.Abort();
                        break;
                    }

                    await Task.Yield();
                }

                if (cancellationToken.IsCancellationRequested)
                {
                    Debug.Log($"{LogPrefix} 请求已取消。");
                    return LLMResult.Failure(LLMResult.ErrorKind.Cancelled, "请求已取消。");
                }

                if (timedOut)
                {
                    string timeoutMessage = $"请求超时（超过 {_timeoutSeconds} 秒）：请检查网络连接，或稍后重试。";
                    Debug.LogWarning($"{LogPrefix} {timeoutMessage}");
                    return LLMResult.Failure(LLMResult.ErrorKind.Timeout, timeoutMessage);
                }

                return HandleResponse(request);
            }
        }

        /// <summary>按 UnityWebRequest 的结果分类：成功 → 解析 JSON；HTTP 4xx/5xx → 按状态码细分；其余 → 网络错误 / 超时。</summary>
        private LLMResult HandleResponse(UnityWebRequest request)
        {
            string responseBody = request.downloadHandler != null ? request.downloadHandler.text : string.Empty;

            if (request.result == UnityWebRequest.Result.Success)
            {
                LLMResult result = ParseResponse(responseBody);
                if (result.IsSuccess)
                {
                    string toolCallsLog = result.HasToolCalls
                        ? $"，tool_calls={result.ToolCalls.Count}（{ToolCall.FormatNames(result.ToolCalls)}）"
                        : string.Empty;
                    Debug.Log($"{LogPrefix} 请求成功：prompt_tokens={result.PromptTokens}，completion_tokens={result.CompletionTokens}，total_tokens={result.TotalTokens}{toolCallsLog}");
                }
                else
                {
                    Debug.LogWarning($"{LogPrefix} 响应解析失败：{result.ErrorMessage}");
                }

                return result;
            }

            if (request.result == UnityWebRequest.Result.ProtocolError)
            {
                // HTTP 4xx/5xx：按状态码给出可操作的中文提示，并附上接口返回的 error.message（如有）。
                long statusCode = request.responseCode;
                string apiMessage = TryExtractErrorMessage(responseBody);
                string message = BuildHttpErrorMessage(statusCode, apiMessage);
                LLMResult.ErrorKind kind = ClassifyHttpStatus(statusCode);
                Debug.LogWarning($"{LogPrefix} {message}");
                return LLMResult.Failure(kind, message, statusCode, responseBody);
            }

            // ConnectionError / DataProcessingError：DNS 解析失败、无法连接、超时、证书问题等。
            string rawError = request.error ?? string.Empty;
            LLMResult.ErrorKind networkKind = ClassifyNetworkError(rawError);
            string networkMessage = BuildNetworkErrorMessage(rawError, _timeoutSeconds);
            Debug.LogWarning($"{LogPrefix} {networkMessage}");
            return LLMResult.Failure(networkKind, networkMessage, request.responseCode, responseBody);
        }

        /// <summary>把 HTTP 状态码映射到错误类别（决定是否重试以及 UI 展示哪类提示）。</summary>
        internal static LLMResult.ErrorKind ClassifyHttpStatus(long statusCode)
        {
            switch (statusCode)
            {
                case 401:
                    return LLMResult.ErrorKind.AuthError;
                case 402:
                    return LLMResult.ErrorKind.InsufficientBalance;
                case 429:
                    return LLMResult.ErrorKind.RateLimited;
                default:
                    if (statusCode >= 500 && statusCode <= 599)
                    {
                        return LLMResult.ErrorKind.ServerError;
                    }
                    return LLMResult.ErrorKind.HttpError;
            }
        }

        /// <summary>按 HTTP 状态码生成中文提示，并在接口有返回 error.message 时附在末尾。</summary>
        internal static string BuildHttpErrorMessage(long statusCode, string apiMessage)
        {
            string summary;
            switch (statusCode)
            {
                case 401:
                    summary = "认证失败（HTTP 401）：API Key 无效、已过期或填写有误。请在 Window/AI 助手设置 中检查当前 Key 的来源（环境变量 / 临时 Key / 本地配置）后重试。";
                    break;
                case 402:
                    summary = "余额不足（HTTP 402）：账户余额不足或已欠费，请到 DeepSeek 开放平台充值后再试。";
                    break;
                case 429:
                    summary = "请求被限流（HTTP 429）：请求过于频繁或已达配额上限，稍后会自动重试；若持续出现请稍等片刻再发送。";
                    break;
                case 400:
                case 422:
                    summary = $"请求参数有误（HTTP {statusCode}）：请检查模型名与输入内容。";
                    break;
                default:
                    if (statusCode >= 500 && statusCode <= 599)
                    {
                        summary = $"服务端错误（HTTP {statusCode}）：模型服务暂时不可用，稍后会自动重试。";
                    }
                    else if (statusCode >= 300 && statusCode <= 399)
                    {
                        summary = $"接口返回了重定向（HTTP {statusCode}）：为避免把 API Key 发给其他地址，客户端不会自动跟随重定向。请在 Window/AI 助手设置 中把 baseUrl 改为最终地址（通常以 https:// 开头）。";
                    }
                    else
                    {
                        summary = $"HTTP {statusCode} 请求失败。";
                    }
                    break;
            }

            if (!string.IsNullOrEmpty(apiMessage))
            {
                summary += $" 接口返回：{apiMessage}";
            }

            return summary;
        }

        /// <summary>判断小写错误文本是否包含超时关键字（分类与文案共用，避免两处写法不一致）。</summary>
        private static bool ContainsTimeoutKeyword(string lowerError)
        {
            return lowerError.Contains("timeout") || lowerError.Contains("timed out") || lowerError.Contains("time out");
        }

        /// <summary>按 UnityWebRequest 的底层错误文本判断是否为超时，其余归为网络错误。</summary>
        internal static LLMResult.ErrorKind ClassifyNetworkError(string error)
        {
            string lower = (error ?? string.Empty).ToLowerInvariant();
            return ContainsTimeoutKeyword(lower) ? LLMResult.ErrorKind.Timeout : LLMResult.ErrorKind.NetworkError;
        }

        /// <summary>把底层网络错误翻译成可读中文提示（保留原始错误便于排查）。</summary>
        internal static string BuildNetworkErrorMessage(string error, int timeoutSeconds)
        {
            string raw = (error ?? string.Empty).Trim();
            string lower = raw.ToLowerInvariant();

            string hint;
            if (lower.Length == 0)
            {
                return "网络请求失败：未返回具体原因，请检查网络连接后重试。";
            }
            else if (ContainsTimeoutKeyword(lower))
            {
                hint = $"请求超时（超过 {timeoutSeconds} 秒）：请检查网络连接，或稍后重试。";
            }
            else if (lower.Contains("redirect"))
            {
                hint = "接口返回了重定向：请把 baseUrl 改为重定向后的最终地址（通常以 https:// 开头）。";
            }
            else if (lower.Contains("cannot resolve host") || lower.Contains("could not resolve") || lower.Contains("name or service not known") || lower.Contains("no such host"))
            {
                hint = "无法解析域名：请检查网络连接，以及在 Window/AI 助手设置 中查看/修改的 baseUrl 是否正确。";
            }
            else if (lower.Contains("ssl") || lower.Contains("certificate") || lower.Contains("tls"))
            {
                hint = "HTTPS 证书校验失败：可能被代理或防火墙拦截，请检查系统代理设置后重试。";
            }
            else if (lower.Contains("failed to connect") || lower.Contains("could not connect") || lower.Contains("cannot connect") || lower.Contains("connection refused"))
            {
                hint = "无法连接到服务器：请检查网络连接，或确认 baseUrl 配置正确。";
            }
            else if (lower.Contains("reset") || lower.Contains("closed") || lower.Contains("broken pipe") || lower.Contains("aborted"))
            {
                hint = "连接被中断：网络不稳定，请稍后重试。";
            }
            else
            {
                hint = "网络请求失败：请检查网络连接后重试。";
            }

            return $"{hint}（原始错误：{raw}）";
        }

        /// <summary>拼装非流式请求体 JSON（model / messages / stream:false / max_tokens），供 SendChatAsync 与测试使用。</summary>
        internal static string BuildRequestBody(string model, string prompt, int maxTokens)
        {
            return BuildRequestBody(model, prompt, maxTokens, stream: false, systemPrompt: null);
        }

        /// <summary>拼装请求体 JSON：stream=true 时服务端会以 SSE 分块推送（每块为 `data: {json}`，最后 `data: [DONE]`）。</summary>
        internal static string BuildRequestBody(string model, string prompt, int maxTokens, bool stream)
        {
            return BuildRequestBody(model, prompt, maxTokens, stream, null);
        }

        /// <summary>
        /// W3-03：拼装请求体 JSON，支持可选 system 消息。
        /// 有 System Prompt 时 messages = [system, user]（system 必须在最前）；为 null / 空白时只发 user，保持旧行为不变。
        /// </summary>
        internal static string BuildRequestBody(string model, string prompt, int maxTokens, bool stream, string systemPrompt)
        {
            return BuildRequestBody(model, prompt, maxTokens, stream, systemPrompt, toolsJson: null);
        }

        /// <summary>
        /// W5-03：拼装请求体 JSON，支持可选 tools。
        /// toolsJson 为 null / 空白时输出与旧版逐字节一致；传入时在闭合大括号前追加
        /// `"tools":[...],"tool_choice":"auto"`（JsonUtility 不能直接嵌入原始 JSON 对象，所以这里做字符串拼接）。
        /// W6-01：新增可选 temperature；为 null 时不带 temperature 字段（旧请求体逐字节不变），传入时在闭合大括号前
        /// 追加 `,"temperature":0.7`（排在 tools 之前，数字用不变文化格式化，避免中文系统出现逗号小数点）。
        /// </summary>
        internal static string BuildRequestBody(string model, string prompt, int maxTokens, bool stream, string systemPrompt, string toolsJson, double? temperature = null)
        {
            ChatMessage userMessage = new ChatMessage { role = "user", content = prompt };
            ChatMessage[] messages = string.IsNullOrWhiteSpace(systemPrompt)
                ? new[] { userMessage }
                : new[]
                {
                    new ChatMessage { role = "system", content = systemPrompt },
                    userMessage
                };

            ChatRequestBody body = new ChatRequestBody
            {
                model = model,
                messages = messages,
                stream = stream,
                max_tokens = maxTokens
            };
            string json = JsonUtility.ToJson(body);

            StringBuilder extras = new StringBuilder();
            if (temperature.HasValue)
            {
                extras.Append(",\"temperature\":").Append(FormatTemperature(temperature.Value));
            }
            if (!string.IsNullOrWhiteSpace(toolsJson))
            {
                extras.Append(",\"tools\":").Append(toolsJson.Trim()).Append(",\"tool_choice\":\"auto\"");
            }

            if (extras.Length == 0)
            {
                return json;
            }

            return json.Substring(0, json.Length - 1) + extras + "}";
        }

        /// <summary>
        /// W5-04：用完整 messages JSON 数组拼装非流式请求体（多轮工具对话）。
        /// 字段顺序与旧请求体一致：model / messages / stream:false / max_tokens，可选 tools + tool_choice。
        /// JsonUtility 不能直接嵌入原始 JSON 数组，所以 messages 与 tools 做字符串拼接（与 W5-03 的 tools 处理一致）。
        /// W6-01：新增可选 temperature（在 max_tokens 之后、tools 之前）；为 null 时不带该字段。
        /// </summary>
        internal static string BuildMessagesRequestBody(string model, string messagesJson, int maxTokens, string toolsJson, double? temperature = null)
        {
            StringBuilder builder = new StringBuilder();
            builder.Append("{\"model\":\"").Append(EditorToolDefinitions.EscapeJsonString(model ?? string.Empty)).Append("\",\"messages\":");
            builder.Append((messagesJson ?? string.Empty).Trim());
            builder.Append(",\"stream\":false,\"max_tokens\":").Append(maxTokens);
            if (temperature.HasValue)
            {
                builder.Append(",\"temperature\":").Append(FormatTemperature(temperature.Value));
            }
            if (!string.IsNullOrWhiteSpace(toolsJson))
            {
                builder.Append(",\"tools\":").Append(toolsJson.Trim()).Append(",\"tool_choice\":\"auto\"");
            }

            builder.Append('}');
            return builder.ToString();
        }

        /// <summary>W6-01：JSON 里的 temperature 数值格式（不变文化 + 最多两位小数：0.7 → "0.7"，1.0 → "1"）。</summary>
        internal static string FormatTemperature(double temperature)
        {
            return temperature.ToString("0.##", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// W6-01：请求日志第一行的「生效参数」摘要，例如 "temperature=0.5，max_tokens=2048，超时=60s"。
        /// 放在第一行是为了在 Console 列表里不展开日志就能直接核对本次请求实际使用的参数
        /// （请求体 JSON 很长，max_tokens / temperature 在末尾，容易被长文本淹没）；temperature 为 null 时显示「未设置」。
        /// </summary>
        internal static string FormatRequestParamsLog(double? temperature, int maxTokens, int timeoutSeconds)
        {
            string temperatureText = temperature.HasValue ? FormatTemperature(temperature.Value) : "未设置";
            return $"temperature={temperatureText}，max_tokens={maxTokens}，超时={timeoutSeconds}s";
        }

        /// <summary>日志里标注本次请求是否带 System Prompt（含字符数），方便在 Console 区分对比的两组请求。</summary>
        private static string DescribeSystemPrompt(string systemPrompt)
        {
            return string.IsNullOrWhiteSpace(systemPrompt)
                ? "未使用 System Prompt"
                : $"已使用 System Prompt {systemPrompt.Length} 字符";
        }

        /// <summary>构造 UnityWebRequest：UTF-8 JSON 请求体 + Bearer 鉴权头（Key 只在请求头里，不写日志）。</summary>
        /// <param name="downloadHandler">下载处理器：默认用 DownloadHandlerBuffer（整包缓冲）；流式请求传入 SseDownloadHandler。</param>
        private static UnityWebRequest BuildRequest(string url, string apiKey, string requestJson, DownloadHandler downloadHandler = null)
        {
            UnityWebRequest request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST);
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(requestJson));
            request.downloadHandler = downloadHandler ?? new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
            request.SetRequestHeader("Authorization", $"Bearer {apiKey}");
            // W2-05 审查采纳（安全）：默认会自动跟随最多 32 次重定向，且自定义请求头（含 Bearer Key）
            // 会被一起带到重定向目标。置 0 表示不跟随，遇到 3xx 直接按 HTTP 状态码提示改 baseUrl。
            request.redirectLimit = 0;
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
            ToolCall[] toolCalls = MapToolCalls(response.choices[0].message.tool_calls);
            Usage usage = response.usage;
            int promptTokens = usage != null ? usage.prompt_tokens : 0;
            int completionTokens = usage != null ? usage.completion_tokens : 0;
            int totalTokens = usage != null ? usage.total_tokens : 0;
            return LLMResult.Success(content, promptTokens, completionTokens, totalTokens, responseBody, finishReason: response.choices[0].finish_reason, toolCalls: toolCalls);
        }

        /// <summary>
        /// W5-03：把响应里的 tool_calls 映射成 <see cref="ToolCall"/>，跳过残缺项（null / 缺 function / 空工具名）；
        /// 未返回时返回空数组（不把 null 传给调用方）。
        /// </summary>
        private static ToolCall[] MapToolCalls(ToolCallDto[] rawCalls)
        {
            if (rawCalls == null || rawCalls.Length == 0)
            {
                return Array.Empty<ToolCall>();
            }

            List<ToolCall> calls = new List<ToolCall>();
            for (int i = 0; i < rawCalls.Length; i++)
            {
                ToolCallDto dto = rawCalls[i];
                if (dto == null || dto.function == null || string.IsNullOrWhiteSpace(dto.function.name))
                {
                    continue;
                }

                calls.Add(new ToolCall(dto.id, dto.function.name, dto.function.arguments));
            }

            return calls.ToArray();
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

        /// <summary>请求体里的聊天消息（只含 role / content，保持与旧版 JSON 逐字节一致，不要加字段）。</summary>
        [Serializable]
        private sealed class ChatMessage
        {
            public string role = string.Empty;
            public string content = string.Empty;
        }

        /// <summary>响应里的 assistant 消息（W5-03 增加 tool_calls；与请求 DTO 分开，避免请求体多出 null 字段）。</summary>
        [Serializable]
        private sealed class ResponseMessage
        {
            public string role = string.Empty;
            public string content = string.Empty;
            public ToolCallDto[] tool_calls = null;
        }

        /// <summary>响应 tool_calls 数组的一项：id / type / function{name, arguments}。</summary>
        [Serializable]
        private sealed class ToolCallDto
        {
            public string id = string.Empty;
            public string type = string.Empty;
            public ToolCallFunctionDto function = null;
        }

        /// <summary>tool_calls[i].function：工具名 + 参数 JSON 字符串。</summary>
        [Serializable]
        private sealed class ToolCallFunctionDto
        {
            public string name = string.Empty;
            public string arguments = string.Empty;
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
            public ResponseMessage message = null;
            public string finish_reason = string.Empty;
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
