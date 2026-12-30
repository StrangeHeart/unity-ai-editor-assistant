using System;
using System.Collections.Generic;
using System.Text;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W5-03：模型返回的一次工具调用（OpenAI / DeepSeek tool_calls 数组里的一项）。
    /// 只承载「调用哪个工具 + 参数 JSON 字符串」，**不执行任何操作**——执行与结果回传是 W5-04 的 ToolExecutor 的事。
    ///
    /// 字段对应响应里的：
    /// `{"id":"call_xxx","type":"function","function":{"name":"rename_objects","arguments":"{\"keyword\":\"Cube\",\"prefix\":\"Prop_\"}"}}`
    /// 注意 arguments 是「JSON 字符串」，里面的内容需要再解析一次才能得到参数对象（W5-04 负责）。
    /// 本类同时提供工具选择区 / Console 日志 / 输出区摘要用的纯文案函数，便于单测。
    /// </summary>
    public sealed class ToolCall
    {
        /// <summary>本次调用的唯一 id（回传 tool 消息时用，W5-04 使用）；缺失时为空字符串。</summary>
        public string Id { get; }

        /// <summary>工具名（例如 rename_objects）；缺失时为空字符串。</summary>
        public string Name { get; }

        /// <summary>模型给出的参数 JSON 原文（例如 {"keyword":"Cube","prefix":"Prop_"}）；缺失时为空字符串。</summary>
        public string ArgumentsJson { get; }

        public ToolCall(string id, string name, string argumentsJson)
        {
            Id = id ?? string.Empty;
            Name = name ?? string.Empty;
            ArgumentsJson = argumentsJson ?? string.Empty;
        }

        /// <summary>单行展示：`工具名(参数 JSON)`，例如 `rename_objects({"keyword":"Cube","prefix":"Prop_"})`。</summary>
        public string FormatInline()
        {
            return $"{Name}({ArgumentsJson})";
        }

        /// <summary>多个工具调用拼成一行：用「；」分隔；空列表返回「（无）」。</summary>
        public static string FormatCallsInline(IReadOnlyList<ToolCall> calls)
        {
            if (calls == null || calls.Count == 0)
            {
                return "（无）";
            }

            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < calls.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append("；");
                }

                ToolCall call = calls[i];
                builder.Append(call == null ? "（空）" : call.FormatInline());
            }

            return builder.ToString();
        }

        /// <summary>多个工具调用的工具名（只列名字，用于请求成功日志）：`rename_objects、set_property`；空列表返回「（无）」。</summary>
        public static string FormatNames(IReadOnlyList<ToolCall> calls)
        {
            if (calls == null || calls.Count == 0)
            {
                return "（无）";
            }

            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < calls.Count; i++)
            {
                if (i > 0)
                {
                    builder.Append("、");
                }

                ToolCall call = calls[i];
                builder.Append(call == null ? "（空）" : call.Name);
            }

            return builder.ToString();
        }

        /// <summary>窗口工具选择区状态行：`模型选择了 N 个工具调用（W5-03 仅展示，不执行）：…`；空列表给出提示。</summary>
        public static string FormatSelectionStatus(IReadOnlyList<ToolCall> calls)
        {
            int count = calls != null ? calls.Count : 0;
            if (count == 0)
            {
                return "模型没有返回 tool call。";
            }

            return $"模型选择了 {count} 个工具调用（W5-03 仅展示，不执行）：{FormatCallsInline(calls)}";
        }

        /// <summary>Console 日志：`[工具选择] 模型返回 N 个 tool call：…`。</summary>
        public static string FormatSelectionLog(IReadOnlyList<ToolCall> calls)
        {
            int count = calls != null ? calls.Count : 0;
            if (count == 0)
            {
                return "[工具选择] 模型没有返回 tool call。";
            }

            return $"[工具选择] 模型返回 {count} 个 tool call：{FormatCallsInline(calls)}";
        }

        /// <summary>输出区摘要：`[工具选择] 模型选择了 N 个工具调用（W5-03 只展示，不执行）：…`。</summary>
        public static string FormatSelectionOutputNotice(IReadOnlyList<ToolCall> calls)
        {
            int count = calls != null ? calls.Count : 0;
            if (count == 0)
            {
                return "[工具选择] 模型没有返回 tool call。";
            }

            return $"[工具选择] 模型选择了 {count} 个工具调用（W5-03 只展示，不执行）：{FormatCallsInline(calls)}";
        }

        /// <summary>请求前 Console 日志（指令 + 工具个数 + tools JSON 字符数）。</summary>
        public static string FormatSelectionRequestLog(string instruction, int toolCount, int toolsJsonLength)
        {
            return $"[工具选择] 请求：附带 {toolCount} 个工具定义（tools JSON {toolsJsonLength} 字符），指令：{instruction}";
        }

        /// <summary>模型没有返回 tool call 时窗口状态行（附 finish_reason 与下一步提示）。</summary>
        public static string FormatNoToolCallStatus(string finishReason)
        {
            return $"模型没有返回 tool call（finish_reason={NormalizeFinishReason(finishReason)}）；" +
                   "原始回复见输出区（可能该指令不需要操作场景，模型直接文字回答）。";
        }

        /// <summary>模型没有返回 tool call 时 Console 日志。</summary>
        public static string FormatNoToolCallLog(string finishReason)
        {
            return $"[工具选择] 模型没有返回 tool call（finish_reason={NormalizeFinishReason(finishReason)}）。";
        }

        /// <summary>模型没有返回 tool call 时输出区摘要（后面紧跟原始回复）。</summary>
        public static string FormatNoToolCallOutputNotice(string finishReason)
        {
            return $"[工具选择] 模型没有返回 tool call（finish_reason={NormalizeFinishReason(finishReason)}），以下为模型原始回复：";
        }

        /// <summary>输入框为空时窗口状态行。</summary>
        public static string FormatEmptyInstructionStatus()
        {
            return "请先在上方输入框写下指令（例如「把 Cube 改名」），再点「测试工具选择」。";
        }

        /// <summary>输入框为空时 Console 日志。</summary>
        public static string FormatEmptyInstructionLog()
        {
            return "[AI 助手] 工具选择：输入框为空，未发起请求。";
        }

        private static string NormalizeFinishReason(string finishReason)
        {
            return string.IsNullOrWhiteSpace(finishReason) ? "未知" : finishReason.Trim();
        }
    }
}
