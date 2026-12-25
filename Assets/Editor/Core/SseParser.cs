using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>SSE 流解析出的事件类型。</summary>
    public enum SseEventKind
    {
        /// <summary>收到一段增量文本（choices[0].delta.content）。</summary>
        Delta = 0,

        /// <summary>收到 [DONE] 结束标记。</summary>
        Done
    }

    /// <summary>SSE 解析事件：Kind 区分事件，Text 仅在 Delta 时是增量文本（其余为空串）。</summary>
    public sealed class SseEvent
    {
        public SseEventKind Kind { get; private set; }
        public string Text { get; private set; }

        private SseEvent(SseEventKind kind, string text)
        {
            Kind = kind;
            Text = text ?? string.Empty;
        }

        public static SseEvent Delta(string text)
        {
            return new SseEvent(SseEventKind.Delta, text);
        }

        public static SseEvent Done()
        {
            return new SseEvent(SseEventKind.Done, string.Empty);
        }
    }

    /// <summary>
    /// W3-01：OpenAI 兼容接口的 SSE（Server-Sent Events）增量解析器。纯逻辑、不碰网络，便于 EditMode 单测。
    ///
    /// 协议要点（取自 docs/practice/W3-01-sse-sample.txt 的真实抓包）：
    /// - 每个事件一行，形如 `data: {json}`，事件之间用空行分隔；一个响应里可能有上百行 `data:`。
    /// - JSON 里取 `choices[0].delta.content`（首块可能只有 `delta.role`，没有内容；也可能是空串）。
    /// - 最后一块带 `finish_reason` 与 `usage`（prompt/completion/total tokens），随后收到 `data: [DONE]`。
    /// - 网络是字节流，任意位置都可能被切开：可能切在行中间、JSON 中间，甚至把一个汉字的 3 个 UTF-8 字节切到两次回调里。
    ///   因此本类按「字节」累积、只在遇到换行符（0x0A）时才把整行按 UTF-8 解码——UTF-8 的多字节序列里不会出现 0x0A，
    ///   所以整行解码天然不会出现半个汉字乱码。
    /// - 收到 [DONE] 后不再解析后续字节，IsDone = true。
    /// </summary>
    public sealed class SseParser
    {
        private const byte LineFeedByte = (byte)'\n';
        private const byte CarriageReturnByte = (byte)'\r';
        private const string DataPrefix = "data:";
        private const string DoneMarker = "[DONE]";

        private byte[] _buffer = new byte[4096];
        private int _bufferLength;

        /// <summary>是否已经收到 [DONE]（收到后忽略后续数据）。</summary>
        public bool IsDone { get; private set; }

        /// <summary>解析过程中是否遇到错误（非法 JSON 或接口返回的 error 块）。</summary>
        public bool HasError { get; private set; }

        /// <summary>错误是否来自接口返回的 error 对象（true → 服务端错误；false → 本地 JSON 解析失败）。</summary>
        public bool IsApiError { get; private set; }

        /// <summary>错误说明（HasError 为 true 时有效）。</summary>
        public string ErrorMessage { get; private set; } = string.Empty;

        /// <summary>finish_reason（如 "stop"、"length"）；未收到则为空。</summary>
        public string FinishReason { get; private set; } = string.Empty;

        /// <summary>是否收到过 usage 块。</summary>
        public bool HasUsage { get; private set; }

        public int PromptTokens { get; private set; }
        public int CompletionTokens { get; private set; }
        public int TotalTokens { get; private set; }

        /// <summary>
        /// 喂入一段字节（可以是任意切分的片段）。返回本次新解析出的事件（可能为空列表）。
        /// 收到 [DONE] 后本方法直接返回空列表，不再读取。
        /// </summary>
        public List<SseEvent> Feed(byte[] data, int length)
        {
            List<SseEvent> events = new List<SseEvent>();
            if (data == null || length <= 0 || IsDone)
            {
                return events;
            }

            int usable = Math.Min(length, data.Length);
            Append(data, usable);

            int lineStart = 0;
            while (true)
            {
                int newlineIndex = Array.IndexOf(_buffer, LineFeedByte, lineStart, _bufferLength - lineStart);
                if (newlineIndex < 0)
                {
                    break;
                }

                int lineLength = newlineIndex - lineStart;
                if (lineLength > 0 && _buffer[lineStart + lineLength - 1] == CarriageReturnByte)
                {
                    lineLength--; // 兼容 \r\n 行尾
                }

                if (lineLength > 0)
                {
                    ProcessLine(_buffer, lineStart, lineLength, events);
                }

                lineStart = newlineIndex + 1;

                if (IsDone)
                {
                    // 收到 [DONE] 后丢弃同一批里可能还带着的后续字节。
                    lineStart = _bufferLength;
                    break;
                }
            }

            Compact(lineStart);
            return events;
        }

        /// <summary>
        /// 响应流关闭（CompleteContent）时调用：把缓冲区里没有以换行符结尾的最后一行也解析掉，
        /// 然后清空缓冲。若已经收到 [DONE] 则什么都不做。
        /// </summary>
        public List<SseEvent> Complete()
        {
            List<SseEvent> events = new List<SseEvent>();
            if (IsDone)
            {
                _bufferLength = 0;
                return events;
            }

            int length = _bufferLength;
            if (length > 0 && _buffer[length - 1] == CarriageReturnByte)
            {
                length--;
            }

            if (length > 0)
            {
                ProcessLine(_buffer, 0, length, events);
            }

            _bufferLength = 0;
            return events;
        }

        /// <summary>处理一整行：只关心 `data:` 行；空行、注释行（以 : 开头）、event:/id:/retry: 等一律忽略。</summary>
        private void ProcessLine(byte[] buffer, int start, int length, List<SseEvent> events)
        {
            string line = Encoding.UTF8.GetString(buffer, start, length).Trim();
            if (line.Length == 0 || line[0] == ':')
            {
                return;
            }

            if (!line.StartsWith(DataPrefix, StringComparison.Ordinal))
            {
                return;
            }

            string payload = line.Substring(DataPrefix.Length).Trim();
            if (payload.Length == 0)
            {
                return;
            }

            if (payload == DoneMarker)
            {
                IsDone = true;
                events.Add(SseEvent.Done());
                return;
            }

            StreamChunk chunk;
            try
            {
                chunk = JsonUtility.FromJson<StreamChunk>(payload);
            }
            catch (ArgumentException ex)
            {
                // 数据块不是合法 JSON：记录错误但继续解析后续行，由调用方统一判断。
                HasError = true;
                IsApiError = false;
                ErrorMessage = $"SSE 数据块不是合法 JSON：{ex.Message}";
                return;
            }

            if (chunk == null)
            {
                return;
            }

            if (chunk.error != null && !string.IsNullOrEmpty(chunk.error.message))
            {
                HasError = true;
                IsApiError = true;
                ErrorMessage = chunk.error.message;
                return;
            }

            if (chunk.usage != null)
            {
                HasUsage = true;
                PromptTokens = chunk.usage.prompt_tokens;
                CompletionTokens = chunk.usage.completion_tokens;
                TotalTokens = chunk.usage.total_tokens;
            }

            if (chunk.choices == null || chunk.choices.Length == 0)
            {
                return;
            }

            StreamChoice choice = chunk.choices[0];
            if (choice == null)
            {
                return;
            }

            if (!string.IsNullOrEmpty(choice.finish_reason))
            {
                FinishReason = choice.finish_reason;
            }

            string deltaContent = choice.delta != null ? choice.delta.content : null;
            if (!string.IsNullOrEmpty(deltaContent))
            {
                events.Add(SseEvent.Delta(deltaContent));
            }
        }

        private void Append(byte[] data, int length)
        {
            if (_bufferLength + length > _buffer.Length)
            {
                int newSize = _buffer.Length;
                while (newSize < _bufferLength + length)
                {
                    newSize *= 2;
                }

                Array.Resize(ref _buffer, newSize);
            }

            Buffer.BlockCopy(data, 0, _buffer, _bufferLength, length);
            _bufferLength += length;
        }

        /// <summary>把已经处理过的前 consumed 个字节移出缓冲区，未成行的剩余字节留在开头。</summary>
        private void Compact(int consumed)
        {
            if (consumed <= 0)
            {
                return;
            }

            int remaining = _bufferLength - consumed;
            if (remaining > 0)
            {
                Buffer.BlockCopy(_buffer, consumed, _buffer, 0, remaining);
            }

            _bufferLength = remaining;
        }

        // ---------- 以下为流式响应块的 JSON DTO ----------
        // 字段名必须与接口 JSON 键名一致（JsonUtility 按字段名反序列化），因此不按 _camelCase 命名。
        // 未声明的字段（id / object / model / logprobs / system_fingerprint 等）会被 JsonUtility 忽略。

        [Serializable]
        private sealed class StreamChunk
        {
            public StreamChoice[] choices = null;
            public StreamUsage usage = null;
            public StreamError error = null;
        }

        [Serializable]
        private sealed class StreamChoice
        {
            public StreamDelta delta = null;
            public string finish_reason = string.Empty;
        }

        [Serializable]
        private sealed class StreamDelta
        {
            public string role = string.Empty;
            public string content = string.Empty;
        }

        [Serializable]
        private sealed class StreamUsage
        {
            public int prompt_tokens = 0;
            public int completion_tokens = 0;
            public int total_tokens = 0;
        }

        [Serializable]
        private sealed class StreamError
        {
            public string message = string.Empty;
            public string type = string.Empty;
            public string code = string.Empty;
        }
    }
}
