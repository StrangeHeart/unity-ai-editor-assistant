using System.Collections.Generic;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W4-02：审查问题的严重度口径。
    /// Prompt 要求模型只输出「高 / 中 / 低」，但实际回复常见英文别名（high / medium / low）或同义词，
    /// 这里统一归一成三档，无法识别的保留原文（排序时排最后），不因为一个 severity 写法差异就整条丢弃。
    /// </summary>
    public static class ReviewSeverity
    {
        public const string High = "高";
        public const string Medium = "中";
        public const string Low = "低";

        /// <summary>
        /// 把模型输出的 severity 归一成「高 / 中 / 低」：
        /// - 识别大小写与英文别名（high / critical / medium / warning / low / info 等）与常见中文同义词；
        /// - 空白返回空字符串；无法识别时返回去掉首尾空白的原文（不丢字段）。
        /// </summary>
        public static string Normalize(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            string trimmed = raw.Trim();
            switch (trimmed.ToLowerInvariant())
            {
                case "高":
                case "high":
                case "critical":
                case "severe":
                case "blocker":
                case "严重":
                    return High;
                case "中":
                case "medium":
                case "moderate":
                case "warning":
                case "warn":
                case "中等":
                case "警告":
                    return Medium;
                case "低":
                case "low":
                case "minor":
                case "info":
                case "information":
                case "suggestion":
                case "轻微":
                case "提示":
                case "建议":
                    return Low;
                default:
                    return trimmed;
            }
        }

        /// <summary>
        /// 排序权重：高 = 0，中 = 1，低 = 2，无法识别 = 3（排最后）。
        /// W4-03 的结果列表按这个权重从高到低展示。
        /// </summary>
        public static int GetRank(string severity)
        {
            string normalized = Normalize(severity);
            if (normalized == High)
            {
                return 0;
            }

            if (normalized == Medium)
            {
                return 1;
            }

            if (normalized == Low)
            {
                return 2;
            }

            return 3;
        }
    }

    /// <summary>W4-02：一条审查问题（对应输出 Schema 的 line / severity / issue / suggestion）。</summary>
    public sealed class ReviewIssue
    {
        /// <summary>行号（1 起，对应 <see cref="ScriptReviewInput.ReviewInput.NumberedContent"/> 左侧的 N）。</summary>
        public int Line { get; private set; }

        /// <summary>严重度（已由 <see cref="ReviewSeverity.Normalize"/> 归一；无法识别时为原文）。</summary>
        public string Severity { get; private set; }

        /// <summary>问题描述（含原因）。</summary>
        public string Issue { get; private set; }

        /// <summary>修复建议。</summary>
        public string Suggestion { get; private set; }

        public ReviewIssue(int line, string severity, string issue, string suggestion)
        {
            Line = line;
            Severity = severity ?? string.Empty;
            Issue = issue ?? string.Empty;
            Suggestion = suggestion ?? string.Empty;
        }
    }

    /// <summary>
    /// W4-02：一次审查的结构化结果。
    /// - <see cref="IsSuccess"/> 为 true：模型回复里的 JSON 数组解析成功，<see cref="Issues"/> 是字段齐全的问题列表；
    ///   <see cref="InvalidItemCount"/> 记录因缺字段 / 行号非法被丢弃的条目数，<see cref="LineOutOfRangeCount"/>
    ///   记录行号超出脚本总行数（仍保留，便于人核对）的条数；
    /// - <see cref="IsSuccess"/> 为 false（<see cref="IsFallback"/> 为 true）：解析失败，<see cref="Error"/> 给出中文原因，
    ///   上层的原始回复 <see cref="RawText"/> 仍保留，用于降级纯文本显示。
    /// </summary>
    public sealed class CodeReviewResult
    {
        public bool IsSuccess { get; private set; }

        /// <summary>是否已降级为纯文本（解析失败）。</summary>
        public bool IsFallback
        {
            get { return !IsSuccess; }
        }

        /// <summary>解析出的问题列表（失败时为空列表，永不为 null；顺序与模型输出一致，排序用 <see cref="GetSortedIssues"/>）。</summary>
        public List<ReviewIssue> Issues { get; private set; }

        /// <summary>模型原始回复（成功与失败都保留）。</summary>
        public string RawText { get; private set; }

        /// <summary>解析失败的中文原因（成功时为空字符串）。</summary>
        public string Error { get; private set; }

        /// <summary>因字段不全或行号非法被丢弃的条目数（仅解析成功时有意义）。</summary>
        public int InvalidItemCount { get; private set; }

        /// <summary>行号超出脚本总行数的条目数（仍保留在 <see cref="Issues"/> 中，只做提示）。</summary>
        public int LineOutOfRangeCount { get; private set; }

        /// <summary>校验行号是否越界用的脚本总行数（未启用校验时为 0）。</summary>
        public int MaxLine { get; private set; }

        public int Count
        {
            get { return Issues.Count; }
        }

        public int HighCount
        {
            get { return CountBySeverity(ReviewSeverity.High); }
        }

        public int MediumCount
        {
            get { return CountBySeverity(ReviewSeverity.Medium); }
        }

        public int LowCount
        {
            get { return CountBySeverity(ReviewSeverity.Low); }
        }

        /// <summary>severity 无法归一到高 / 中 / 低 的条数。</summary>
        public int UnknownSeverityCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < Issues.Count; i++)
                {
                    string severity = Issues[i].Severity;
                    if (severity != ReviewSeverity.High && severity != ReviewSeverity.Medium && severity != ReviewSeverity.Low)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        private CodeReviewResult()
        {
        }

        /// <summary>构造解析成功的结果（issues 为 null 按空列表处理）。</summary>
        public static CodeReviewResult Success(
            List<ReviewIssue> issues,
            string rawText,
            int invalidItemCount,
            int lineOutOfRangeCount,
            int maxLine)
        {
            return new CodeReviewResult
            {
                IsSuccess = true,
                Issues = issues != null ? new List<ReviewIssue>(issues) : new List<ReviewIssue>(),
                RawText = rawText ?? string.Empty,
                Error = string.Empty,
                InvalidItemCount = invalidItemCount < 0 ? 0 : invalidItemCount,
                LineOutOfRangeCount = lineOutOfRangeCount < 0 ? 0 : lineOutOfRangeCount,
                MaxLine = maxLine < 0 ? 0 : maxLine
            };
        }

        /// <summary>构造降级结果：保留原始回复并记录中文原因。</summary>
        public static CodeReviewResult Fallback(string rawText, string error)
        {
            return new CodeReviewResult
            {
                IsSuccess = false,
                Issues = new List<ReviewIssue>(),
                RawText = rawText ?? string.Empty,
                Error = string.IsNullOrEmpty(error) ? "未知原因" : error,
                InvalidItemCount = 0,
                LineOutOfRangeCount = 0,
                MaxLine = 0
            };
        }

        /// <summary>
        /// 返回按「严重度（高 → 中 → 低 → 无法识别）+ 行号升序」排好序的新列表（稳定排序，不修改 <see cref="Issues"/>）。
        /// W4-03 的列表 UI 直接用这个顺序。
        /// </summary>
        public List<ReviewIssue> GetSortedIssues()
        {
            List<ReviewIssue> sorted = new List<ReviewIssue>(Issues);
            // 插入排序：问题条数很少（≤ 8），稳定且无需 LINQ / 额外分配。
            for (int i = 1; i < sorted.Count; i++)
            {
                ReviewIssue current = sorted[i];
                int j = i - 1;
                while (j >= 0 && CompareIssues(current, sorted[j]) < 0)
                {
                    sorted[j + 1] = sorted[j];
                    j--;
                }

                sorted[j + 1] = current;
            }

            return sorted;
        }

        private int CountBySeverity(string severity)
        {
            int count = 0;
            for (int i = 0; i < Issues.Count; i++)
            {
                if (Issues[i].Severity == severity)
                {
                    count++;
                }
            }

            return count;
        }

        private static int CompareIssues(ReviewIssue left, ReviewIssue right)
        {
            int rankCompare = ReviewSeverity.GetRank(left.Severity).CompareTo(ReviewSeverity.GetRank(right.Severity));
            if (rankCompare != 0)
            {
                return rankCompare;
            }

            return left.Line.CompareTo(right.Line);
        }
    }
}
