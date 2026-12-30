using System;
using System.Collections.Generic;
using System.Text;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W5-04：一次工具调用的执行结果（成功 / 失败 + 中文说明 + 受影响对象）。
    /// 同时负责三种输出文案：
    /// - <see cref="ToToolMessageContent"/>：作为 role = "tool" 消息的 content 回传给模型（JSON 字符串）；
    /// - <see cref="FormatLine"/>：窗口工具区 / 输出区的一行结果（✓ / ✗）；
    /// - <see cref="FormatLog"/>：Console 日志。
    /// 纯 System.* 实现，不依赖 Unity API（可离线单测）。
    /// </summary>
    public sealed class ToolExecutionResult
    {
        /// <summary>对应的工具调用 id（与 assistant 消息里 tool_calls[i].id 一致，回传 tool 消息时配对）。</summary>
        public string CallId { get; }

        /// <summary>工具名。</summary>
        public string ToolName { get; }

        /// <summary>是否执行成功。</summary>
        public bool Success { get; }

        /// <summary>中文结果说明（成功说明做了什么，失败说明原因且强调未做修改）。</summary>
        public string Message { get; }

        /// <summary>受影响的对象名称列表（例如改名后的新名字）；无则为空集合（永不为 null）。</summary>
        public IReadOnlyList<string> Affected { get; }

        private ToolExecutionResult(string callId, string toolName, bool success, string message, string[] affected)
        {
            CallId = callId ?? string.Empty;
            ToolName = toolName ?? string.Empty;
            Success = success;
            Message = message ?? string.Empty;
            Affected = affected ?? Array.Empty<string>();
        }

        /// <summary>构造成功结果。</summary>
        public static ToolExecutionResult Ok(string callId, string toolName, string message, string[] affected = null)
        {
            return new ToolExecutionResult(callId, toolName, true, message, affected);
        }

        /// <summary>构造失败结果（失败时没有受影响对象）。</summary>
        public static ToolExecutionResult Fail(string callId, string toolName, string message)
        {
            return new ToolExecutionResult(callId, toolName, false, message, null);
        }

        /// <summary>
        /// 回传给模型的 tool 消息内容（JSON 字符串）：
        /// `{"ok":true,"tool":"rename_objects","message":"…","affected":["Prop_Cube"]}`；
        /// 失败时 ok 为 false 且不带 affected。
        /// </summary>
        public string ToToolMessageContent()
        {
            StringBuilder builder = new StringBuilder();
            builder.Append("{\"ok\":").Append(Success ? "true" : "false");
            builder.Append(",\"tool\":\"").Append(EditorToolDefinitions.EscapeJsonString(ToolName)).Append('"');
            builder.Append(",\"message\":\"").Append(EditorToolDefinitions.EscapeJsonString(Message)).Append('"');

            if (Affected.Count > 0)
            {
                builder.Append(",\"affected\":[");
                for (int i = 0; i < Affected.Count; i++)
                {
                    if (i > 0)
                    {
                        builder.Append(',');
                    }

                    builder.Append('"').Append(EditorToolDefinitions.EscapeJsonString(Affected[i])).Append('"');
                }

                builder.Append(']');
            }

            builder.Append('}');
            return builder.ToString();
        }

        /// <summary>窗口工具区的一行结果：`✓ 已将 2 个物体改名：…` 或 `✗ 当前场景中没有…`。</summary>
        public string FormatLine()
        {
            return (Success ? "✓ " : "✗ ") + Message;
        }

        /// <summary>Console 日志：`[AI 操作] 执行 #1 rename_objects ✓：已将…`。</summary>
        public string FormatLog(int index)
        {
            return $"[AI 操作] 执行 #{index} {ToolName} {(Success ? "✓" : "✗")}：{Message}";
        }

        /// <summary>一批执行结果的统计：`成功 X 个，失败 Y 个`；空列表返回「未执行」。</summary>
        public static string FormatSummary(IReadOnlyList<ToolExecutionResult> results)
        {
            if (results == null || results.Count == 0)
            {
                return "未执行";
            }

            int success = 0;
            int failed = 0;
            for (int i = 0; i < results.Count; i++)
            {
                ToolExecutionResult result = results[i];
                if (result == null)
                {
                    continue;
                }

                if (result.Success)
                {
                    success++;
                }
                else
                {
                    failed++;
                }
            }

            return $"成功 {success} 个，失败 {failed} 个";
        }
    }
}
