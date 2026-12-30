using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W5-04：工具调用多轮对话的 messages 历史（OpenAI / DeepSeek 兼容格式）。
    ///
    /// 两轮回调的消息结构：
    /// ```json
    /// [
    ///   {"role":"system","content":"…"},
    ///   {"role":"user","content":"给所有 Cube 加 Prop_ 前缀并标记 static"},
    ///   {"role":"assistant","content":"","tool_calls":[{"id":"call_xxx","type":"function","function":{"name":"rename_objects","arguments":"{\"keyword\":\"Cube\",\"prefix\":\"Prop_\"}"}}]},
    ///   {"role":"tool","tool_call_id":"call_xxx","content":"{\"ok\":true,\"tool\":\"rename_objects\",\"message\":\"…\"}"}
    /// ]
    /// ```
    /// 关键约束：
    /// - assistant 消息里的 `tool_calls[i].id` 与 tool 消息里的 `tool_call_id` 必须一致（模型给的 id 缺失时用
    ///   <see cref="EffectiveCallId"/> 生成 `call_1` 这类兜底 id，两边用同一个）；
    /// - `arguments` 是「JSON 字符串」（要再转义一层），不是嵌套对象；
    /// - 全部用字符串拼接 + 统一转义（<see cref="EditorToolDefinitions.EscapeJsonString"/>），
    ///   因为 JsonUtility 不能直接嵌入原始 JSON 数组，且纯 System.* 实现可离线单测。
    /// </summary>
    public sealed class ToolConversation
    {
        private readonly string _systemPrompt;
        private readonly List<string> _messages = new List<string>();

        /// <summary>当前消息总数（含 system 消息）。</summary>
        public int MessageCount => _messages.Count + (string.IsNullOrWhiteSpace(_systemPrompt) ? 0 : 1);

        /// <summary>构造对话：system（可为空）+ user 指令。</summary>
        public ToolConversation(string systemPrompt, string instruction)
        {
            _systemPrompt = systemPrompt ?? string.Empty;
            _messages.Add(BuildUserMessage(instruction));
        }

        /// <summary>追加一条 assistant 消息，携带模型返回的 tool_calls（参数 JSON 原样保留为字符串）。</summary>
        public void AddAssistantToolCalls(string content, IReadOnlyList<ToolCall> calls)
        {
            _messages.Add(BuildAssistantToolCallsMessage(content, calls));
        }

        /// <summary>追加一条 role = "tool" 消息（content 是 <see cref="ToolExecutionResult.ToToolMessageContent"/> 的输出）。</summary>
        public void AddToolResult(string callId, string content)
        {
            _messages.Add(BuildToolMessage(callId, content));
        }

        /// <summary>
        /// 输出完整 messages JSON 数组。传 <paramref name="systemPromptOverride"/> 时用新 system 文本替换原 system 消息
        /// （W5-04 轮次上限后的强制总结轮：在 system 里追加「不要再调用工具」的指令）。
        /// </summary>
        public string ToMessagesJson(string systemPromptOverride = null)
        {
            string system = string.IsNullOrWhiteSpace(systemPromptOverride) ? _systemPrompt : systemPromptOverride;
            StringBuilder builder = new StringBuilder();
            builder.Append('[');
            bool first = true;
            if (!string.IsNullOrWhiteSpace(system))
            {
                builder.Append(BuildSystemMessage(system));
                first = false;
            }

            for (int i = 0; i < _messages.Count; i++)
            {
                if (!first)
                {
                    builder.Append(',');
                }

                builder.Append(_messages[i]);
                first = false;
            }

            builder.Append(']');
            return builder.ToString();
        }

        /// <summary>system 消息：`{"role":"system","content":"…"}`。</summary>
        public static string BuildSystemMessage(string systemPrompt)
        {
            return "{\"role\":\"system\",\"content\":" + Quote(systemPrompt) + "}";
        }

        /// <summary>user 消息：`{"role":"user","content":"…"}`。</summary>
        public static string BuildUserMessage(string instruction)
        {
            return "{\"role\":\"user\",\"content\":" + Quote(instruction) + "}";
        }

        /// <summary>
        /// assistant 消息：`{"role":"assistant","content":"…","tool_calls":[...]}`。
        /// content 为空时仍保留空字符串（OpenAI 兼容接口要求 assistant 消息带 content 字段）；
        /// arguments 为空时补 "{}"，保证是合法 JSON 字符串。
        /// </summary>
        public static string BuildAssistantToolCallsMessage(string content, IReadOnlyList<ToolCall> calls)
        {
            StringBuilder builder = new StringBuilder();
            builder.Append("{\"role\":\"assistant\",\"content\":").Append(Quote(content));
            builder.Append(",\"tool_calls\":[");

            int count = calls != null ? calls.Count : 0;
            for (int i = 0; i < count; i++)
            {
                if (i > 0)
                {
                    builder.Append(',');
                }

                ToolCall call = calls[i];
                string name = call != null ? call.Name : string.Empty;
                string arguments = call == null || string.IsNullOrWhiteSpace(call.ArgumentsJson)
                    ? "{}"
                    : call.ArgumentsJson.Trim();
                builder.Append("{\"id\":").Append(Quote(EffectiveCallId(call, i)));
                builder.Append(",\"type\":\"function\",\"function\":{\"name\":").Append(Quote(name));
                builder.Append(",\"arguments\":").Append(Quote(arguments)).Append("}}");
            }

            builder.Append("]}");
            return builder.ToString();
        }

        /// <summary>tool 消息：`{"role":"tool","tool_call_id":"…","content":"…"}`。</summary>
        public static string BuildToolMessage(string callId, string content)
        {
            return "{\"role\":\"tool\",\"tool_call_id\":" + Quote(callId) + ",\"content\":" + Quote(content) + "}";
        }

        /// <summary>模型给的 id 为空 / 空白时生成兜底 id（`call_1` 起）；assistant 消息与 tool 消息必须用同一个。</summary>
        public static string EffectiveCallId(ToolCall call, int index)
        {
            if (call != null && !string.IsNullOrWhiteSpace(call.Id))
            {
                return call.Id.Trim();
            }

            return "call_" + (index + 1).ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>JSON 字符串字面量（带双引号）；null 当空串处理。</summary>
        public static string Quote(string value)
        {
            return "\"" + EditorToolDefinitions.EscapeJsonString(value ?? string.Empty) + "\"";
        }
    }
}
