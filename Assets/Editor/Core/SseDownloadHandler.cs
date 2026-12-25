using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine.Networking;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W3-01：把 UnityWebRequest 的流式下载回调接到 <see cref="SseParser"/> 上。
    ///
    /// 为什么需要它：默认的 DownloadHandlerBuffer 会把整个响应攒完才交给你，流式请求必须用 DownloadHandlerScript，
    /// 在 ReceiveData 里一边收字节一边解析。Unity 会在主线程按数据到达节奏分批回调 ReceiveData。
    ///
    /// 线程与职责划分：
    /// - ReceiveData 只做「追加原始字节 + 喂给 SseParser + 把事件放进队列」，不直接回调 UI（加锁保护，即使回调线程变化也不出错）。
    /// - LLMClient 在逐帧等待循环里调用 <see cref="DrainEvents"/> 取走事件并在主线程触发增量回调，保证 UI 操作安全。
    /// - 额外保留最多 4KB 原始字节（RawText），HTTP 4xx/5xx 时用来提取接口返回的 error.message。
    /// </summary>
    internal sealed class SseDownloadHandler : DownloadHandlerScript
    {
        private const int MaxRawBytes = 4096;

        private readonly object _gate = new object();
        private readonly SseParser _parser = new SseParser();
        private readonly List<SseEvent> _pendingEvents = new List<SseEvent>();
        private readonly byte[] _rawBuffer = new byte[MaxRawBytes];
        private int _rawLength;
        private long _receivedBytes;

        /// <summary>
        /// 预分配接收缓冲区：让 Unity 按数据到达的节奏更频繁地回调 ReceiveData（而不是等缓冲区攒满或响应结束），
        /// 这样首字才能尽快显示。
        /// </summary>
        public SseDownloadHandler() : base(new byte[4096])
        {
        }

        /// <summary>累计收到的字节数（LLMClient 用它判断是否还有新数据到达，用于空闲超时）。</summary>
        public long ReceivedBytes
        {
            get { lock (_gate) { return _receivedBytes; } }
        }

        /// <summary>是否已收到 [DONE]。</summary>
        public bool IsDone
        {
            get { lock (_gate) { return _parser.IsDone; } }
        }

        /// <summary>解析是否出错（非法 JSON 或接口 error 块）。</summary>
        public bool HasError
        {
            get { lock (_gate) { return _parser.HasError; } }
        }

        /// <summary>错误是否来自接口返回的 error 对象。</summary>
        public bool IsApiError
        {
            get { lock (_gate) { return _parser.IsApiError; } }
        }

        public string ErrorMessage
        {
            get { lock (_gate) { return _parser.ErrorMessage; } }
        }

        public string FinishReason
        {
            get { lock (_gate) { return _parser.FinishReason; } }
        }

        public int PromptTokens
        {
            get { lock (_gate) { return _parser.PromptTokens; } }
        }

        public int CompletionTokens
        {
            get { lock (_gate) { return _parser.CompletionTokens; } }
        }

        public int TotalTokens
        {
            get { lock (_gate) { return _parser.TotalTokens; } }
        }

        /// <summary>响应的前 4KB 原始文本（按 UTF-8 解码；仅用于错误排查与提取 error.message）。</summary>
        public string RawText
        {
            get { lock (_gate) { return Encoding.UTF8.GetString(_rawBuffer, 0, _rawLength); } }
        }

        /// <summary>Unity 下载回调：流式数据分批到达时被调用。返回 true 表示继续接收。</summary>
        protected override bool ReceiveData(byte[] data, int dataLength)
        {
            if (data == null || dataLength <= 0)
            {
                return true;
            }

            lock (_gate)
            {
                _receivedBytes += dataLength;

                int copyLength = Math.Min(dataLength, MaxRawBytes - _rawLength);
                if (copyLength > 0)
                {
                    Buffer.BlockCopy(data, 0, _rawBuffer, _rawLength, copyLength);
                    _rawLength += copyLength;
                }

                _pendingEvents.AddRange(_parser.Feed(data, dataLength));
            }

            return true;
        }

        /// <summary>响应接收完成：把缓冲区里没有换行符结尾的最后一行也解析掉。</summary>
        protected override void CompleteContent()
        {
            lock (_gate)
            {
                _pendingEvents.AddRange(_parser.Complete());
            }
        }

        /// <summary>取走并清空待分发的事件（由 LLMClient 在逐帧循环中调用）。</summary>
        public List<SseEvent> DrainEvents()
        {
            lock (_gate)
            {
                if (_pendingEvents.Count == 0)
                {
                    return new List<SseEvent>();
                }

                List<SseEvent> events = new List<SseEvent>(_pendingEvents);
                _pendingEvents.Clear();
                return events;
            }
        }
    }
}
