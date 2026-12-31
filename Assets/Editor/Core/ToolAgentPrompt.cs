using System.Collections.Generic;
using System.Text;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W5-04：AI 操作（工具执行 + 两轮回调）的提示词与界面 / 日志文案（纯函数，便于单测）。
    ///
    /// 两轮回调口径：
    /// - 第 1 轮：把指令 + 4 个工具定义发给模型，模型返回 tool_calls；
    /// - 本地确认后执行，把结果作为 role = "tool" 消息回传，第 2 轮让模型总结；
    /// - 多操作指令（如「给所有 Cube 加 Prop_ 前缀并标记 static」）模型往往先调一个工具、看到结果后再调下一个，
    ///   因此允许最多 <see cref="MaxToolRounds"/> 轮工具调用；达到上限后不再执行新工具，改为不带 tools 再请求一次强制总结。
    /// </summary>
    public static class ToolAgentPrompt
    {
        /// <summary>最多允许几轮「模型请求工具 → 本地执行 → 回传结果」（不含达到上限后的强制总结轮）。</summary>
        public const int MaxToolRounds = 3;

        /// <summary>
        /// W5-04 工具执行 System Prompt（真实接口试跑验证过：模型会在任务未完成时继续请求工具，
        /// 全部完成后用中文总结；不会像 W5-03 的「只选一个」那样在第二轮就停下来解释）。
        /// W5-05 末尾补一句模糊 / 错误指令护栏：无法确定对象或工具做不了时不要猜、不要调工具，直接请用户补充。
        /// </summary>
        public const string SystemPrompt =
            "你是 Unity 编辑器操作助手。根据用户的中文指令，使用提供的工具完成操作。" +
            "任务包含多个操作时，先调用工具完成一步，看到工具结果后再决定下一步；" +
            "如果任务还没全部完成，继续调用工具（一次可以返回一个或多个工具调用）；" +
            "全部完成后，用简洁的中文总结完成了哪些操作、影响了哪些对象。只调用提供的工具，不要编造工具名或参数；" +
            "工具返回失败时如实说明原因，不要编造成功。" +
            "如果指令模糊、缺少要操作的对象名或无法用提供的工具完成，不要猜测、不要调用工具，直接用中文请用户补充明确信息。";

        /// <summary>达到工具调用轮次上限后的总结轮：追加到 System Prompt 末尾，要求模型只总结、不再调用工具。</summary>
        public const string SummaryInstruction =
            "工具调用阶段已结束，不要再调用任何工具。请直接用简洁的中文总结上面工具执行的结果" +
            "（完成了哪些操作、影响了哪些对象；失败则说明原因）。";

        /// <summary>确认框标题。</summary>
        public const string ConfirmTitle = "确认执行 AI 操作";

        /// <summary>确认框确认按钮。</summary>
        public const string ConfirmOkButton = "执行";

        /// <summary>确认框取消按钮。</summary>
        public const string ConfirmCancelButton = "取消";

        /// <summary>
        /// 确认框正文：列出本轮将要执行的每个工具调用（工具名 + 参数 JSON），并提示会改场景、可用 Ctrl+Z 撤销。
        /// </summary>
        public static string FormatConfirmMessage(IReadOnlyList<ToolCall> calls, int round)
        {
            int count = calls != null ? calls.Count : 0;
            StringBuilder builder = new StringBuilder();
            builder.Append($"AI 准备执行 {count} 个工具调用（第 {round} 轮）：\n\n");
            for (int i = 0; i < count; i++)
            {
                ToolCall call = calls[i];
                string name = call != null ? call.Name : "（空）";
                string arguments = call == null || string.IsNullOrEmpty(call.ArgumentsJson)
                    ? "{}"
                    : call.ArgumentsJson;
                builder.Append($"{i + 1}. {name}\n   参数：{arguments}\n");
            }

            builder.Append("\n执行后会修改当前场景，可用 Ctrl+Z 撤销。");
            return builder.ToString();
        }

        /// <summary>发起 AI 操作前的 Console 日志。</summary>
        public static string FormatRequestLog(string instruction, int toolCount, int toolsJsonLength)
        {
            return $"[AI 操作] 请求：附带 {toolCount} 个工具定义（tools JSON {toolsJsonLength} 字符），" +
                   $"最多 {MaxToolRounds} 轮工具调用，指令：{instruction}";
        }

        /// <summary>每一轮请求模型前的 Console 日志。</summary>
        public static string FormatRoundRequestLog(int round, int messageCount)
        {
            return $"[AI 操作] 第 {round} 轮请求模型（messages {messageCount} 条）…";
        }

        /// <summary>模型返回 tool call 后、等待用户确认时的窗口状态行。</summary>
        public static string FormatPendingConfirmStatus(IReadOnlyList<ToolCall> calls, int round)
        {
            int count = calls != null ? calls.Count : 0;
            return $"第 {round} 轮：模型请求调用 {count} 个工具，等待确认…";
        }

        /// <summary>模型返回 tool call 后的 Console 日志。</summary>
        public static string FormatToolCallsLog(int round, IReadOnlyList<ToolCall> calls)
        {
            return $"[AI 操作] 第 {round} 轮模型返回 tool call：{ToolCall.FormatCallsInline(calls)}";
        }

        /// <summary>用户点「取消」时的窗口状态行。</summary>
        public static string FormatConfirmCancelledStatus()
        {
            return "已取消执行：未对场景做任何修改。";
        }

        /// <summary>用户点「取消」时的 Console 日志。</summary>
        public static string FormatConfirmCancelledLog(int round)
        {
            return $"[AI 操作] 用户取消执行（第 {round} 轮），场景未修改。";
        }

        /// <summary>一轮工具执行完成后的 Console 日志。</summary>
        public static string FormatExecutedLog(int round, IReadOnlyList<ToolExecutionResult> results)
        {
            return $"[AI 操作] 第 {round} 轮执行完成：{ToolExecutionResult.FormatSummary(results)}。";
        }

        /// <summary>达到工具调用轮次上限时的窗口状态行。</summary>
        public static string FormatRoundLimitStatus()
        {
            return $"已达到工具调用轮次上限（{MaxToolRounds} 轮），不再执行新的工具调用，改为让模型总结。";
        }

        /// <summary>达到工具调用轮次上限时的 Console 日志。</summary>
        public static string FormatRoundLimitLog()
        {
            return $"[AI 操作] 已达到工具调用轮次上限（{MaxToolRounds} 轮），不再执行新的工具调用，改为强制总结。";
        }

        /// <summary>
        /// 全部完成后的窗口状态行。W5-05：传入 <paramref name="failedCount"/>（本次执行中失败的调用数）时，
        /// 明确写出成功 / 失败个数并说明「失败调用未修改场景」，避免错误指令也显示成「执行 1 个工具调用（可 Ctrl+Z 撤销）」误导用户。
        /// </summary>
        public static string FormatCompletedStatus(int modelRounds, int executedCount, int failedCount = 0)
        {
            string baseText = $"AI 操作完成：共 {modelRounds} 轮模型请求，执行 {executedCount} 个工具调用";
            if (failedCount > 0)
            {
                int successCount = executedCount - failedCount;
                if (successCount < 0)
                {
                    successCount = 0;
                }

                return baseText +
                       $"（成功 {successCount} 个，失败 {failedCount} 个，失败调用未修改场景；成功的改动可 Ctrl+Z 撤销）。";
            }

            return baseText + "（可 Ctrl+Z 撤销）。";
        }

        /// <summary>全部完成后的 Console 日志（W5-05：有失败调用时在末尾标出成功 / 失败个数）。</summary>
        public static string FormatCompletedLog(int modelRounds, int executedCount, int failedCount = 0)
        {
            string baseText = $"[AI 操作] 完成：共 {modelRounds} 轮模型请求，执行 {executedCount} 个工具调用";
            if (failedCount > 0)
            {
                int successCount = executedCount - failedCount;
                if (successCount < 0)
                {
                    successCount = 0;
                }

                return baseText + $"（成功 {successCount} 个，失败 {failedCount} 个）。";
            }

            return baseText + "。";
        }

        /// <summary>第一轮模型就没有返回 tool call 时的窗口状态行。</summary>
        public static string FormatNoToolCallStatus(string finishReason)
        {
            return $"模型没有返回 tool call（finish_reason={NormalizeFinishReason(finishReason)}）；" +
                   "原始回复见输出区（可能该指令不需要操作场景，模型直接文字回答）。";
        }

        /// <summary>第一轮模型没有返回 tool call 时的 Console 日志。</summary>
        public static string FormatNoToolCallLog(string finishReason)
        {
            return $"[AI 操作] 模型没有返回 tool call（finish_reason={NormalizeFinishReason(finishReason)}）。";
        }

        /// <summary>第一轮模型没有返回 tool call 时的输出区摘要（后面紧跟原始回复）。</summary>
        public static string FormatNoToolCallOutputNotice(string finishReason)
        {
            return $"[AI 操作] 模型没有返回 tool call（finish_reason={NormalizeFinishReason(finishReason)}），以下为模型原始回复：";
        }

        /// <summary>请求被用户停止时的窗口状态行。</summary>
        public static string FormatStoppedStatus()
        {
            return "AI 操作已停止。";
        }

        /// <summary>请求被用户停止时的输出区提示（说明已执行的改动仍保留、可撤销）。</summary>
        public static string FormatStoppedOutputNotice(int executedCount)
        {
            return executedCount > 0
                ? $"[已停止] AI 操作已取消；此前已执行的 {executedCount} 个工具调用保留在场景中，可用 Ctrl+Z 撤销。"
                : "[已停止] AI 操作已取消，未执行任何工具调用。";
        }

        /// <summary>输入框为空时的窗口状态行。</summary>
        public static string FormatEmptyInstructionStatus()
        {
            return "请先在上方输入框写下指令（例如「给所有 Cube 加 Prop_ 前缀并标记 static」），再点「执行 AI 操作」。";
        }

        /// <summary>输入框为空时的 Console 日志。</summary>
        public static string FormatEmptyInstructionLog()
        {
            return "[AI 助手] AI 操作：输入框为空，未发起请求。";
        }

        private static string NormalizeFinishReason(string finishReason)
        {
            return string.IsNullOrWhiteSpace(finishReason) ? "未知" : finishReason.Trim();
        }
    }
}
