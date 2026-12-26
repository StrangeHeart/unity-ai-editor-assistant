using System;
using System.Collections.Generic;
using System.Text;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W3-05：把输出区文本按 Markdown 三反引号（```）围栏切成「普通文本 / 代码块」两类片段，供窗口等宽渲染与一键复制。
    ///
    /// 设计要点：
    /// - 纯字符串处理、不依赖 Unity/Editor API，便于单测；窗口在每帧增量追加后重新解析整个输出区（文本量小，成本可忽略）。
    /// - 只识别「行首（允许缩进）以 ``` 开头」的行作为围栏，行内的 ``` 不触发（例如说明文字「放在 ```csharp 代码块中」）。
    /// - 识别流式输出中的**未闭合代码块**：起始围栏后直到文本结束都没有结束围栏时，仍然切出一个 IsClosed=false 的代码段，
    ///   这样逐字输出过程中代码块能实时以等宽字体显示、已收到的部分也能复制（被停止时同样保持可见）。
    /// - 代码正文不含围栏行、不含语言标记，行间统一用 \n 连接且不带末尾换行，直接写入剪贴板即可粘贴使用。
    /// - 解析三节标题（## 结论 等）不属于本类职责；普通文本段原样保留，窗口只做显示侧的最小修剪。
    /// </summary>
    public static class CodeBlockParser
    {
        /// <summary>Markdown 代码围栏标记（三个反引号）。</summary>
        public const string Fence = "```";

        /// <summary>输出区的一个片段：普通文本段或代码块段。</summary>
        public sealed class OutputSegment
        {
            /// <summary>true = 代码块（由围栏包住）；false = 围栏外的普通文本。</summary>
            public bool IsCode { get; set; }

            /// <summary>
            /// IsCode=false：围栏外的原始文本（保留换行，仅去掉 \r）；
            /// IsCode=true：代码正文（不含围栏行与语言标记，行间用 \n 连接，无末尾换行）。
            /// </summary>
            public string Content { get; set; }

            /// <summary>仅代码段：起始围栏后的语言标记（原样去空白，如 csharp / cs，空字符串表示未写语言）。</summary>
            public string Language { get; set; }

            /// <summary>仅代码段：是否遇到结束围栏。流式输出中、被停止或回复截断时为 false。</summary>
            public bool IsClosed { get; set; }

            /// <summary>仅代码段：代码行数（空代码为 0）。</summary>
            public int LineCount { get; set; }
        }

        /// <summary>
        /// 解析输出区文本，按出现顺序返回普通文本段与代码块段（不会出现相邻的代码段，普通文本段按原文保留）。
        /// 空输入返回空列表。
        /// 规则：
        /// - 起始围栏：行 trim 后以 ``` 开头，其后剩余内容为语言标记（如 ```csharp）；
        /// - 结束围栏：代码块内整行 trim 后恰好等于 ```（``` 后带其他内容不算结束，避免误切）；
        /// - 未闭合：起始围栏后直到文本结束都没有结束围栏 → 代码段 IsClosed=false；
        /// - 最后一行没有 \n 也参与解析（流式下一帧再追加）。
        /// </summary>
        public static List<OutputSegment> Parse(string output)
        {
            List<OutputSegment> segments = new List<OutputSegment>();
            if (string.IsNullOrEmpty(output))
            {
                return segments;
            }

            StringBuilder textBuffer = new StringBuilder();
            List<string> codeLines = new List<string>();
            bool inCode = false;
            string language = string.Empty;

            int position = 0;
            while (position < output.Length)
            {
                int newlineIndex = output.IndexOf('\n', position);
                bool hasNewline = newlineIndex >= 0;
                int lineEnd = hasNewline ? newlineIndex : output.Length;
                string line = output.Substring(position, lineEnd - position);
                if (line.Length > 0 && line[line.Length - 1] == '\r')
                {
                    line = line.Substring(0, line.Length - 1);
                }

                string trimmed = line.Trim();
                bool startsWithFence = trimmed.StartsWith(Fence, StringComparison.Ordinal);

                if (!inCode)
                {
                    if (startsWithFence)
                    {
                        FlushText(segments, textBuffer);
                        inCode = true;
                        language = trimmed.Substring(Fence.Length).Trim();
                        codeLines.Clear();
                    }
                    else
                    {
                        textBuffer.Append(line);
                        if (hasNewline)
                        {
                            textBuffer.Append('\n');
                        }
                    }
                }
                else if (startsWithFence && trimmed.Length == Fence.Length)
                {
                    FlushCode(segments, language, codeLines, isClosed: true);
                    inCode = false;
                    language = string.Empty;
                    codeLines.Clear();
                }
                else
                {
                    codeLines.Add(line);
                }

                position = hasNewline ? newlineIndex + 1 : output.Length;
            }

            if (inCode)
            {
                // 走到文本末尾代码块仍未闭合：按未闭合代码段返回，流式输出中仍可等宽显示与复制已收到部分。
                FlushCode(segments, language, codeLines, isClosed: false);
            }

            FlushText(segments, textBuffer);
            return segments;
        }

        /// <summary>只取代码块片段（按出现顺序），供复制统计、代码块数量日志等使用。</summary>
        public static List<OutputSegment> ExtractCodeBlocks(string output)
        {
            List<OutputSegment> all = Parse(output);
            List<OutputSegment> codeBlocks = new List<OutputSegment>();
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].IsCode)
                {
                    codeBlocks.Add(all[i]);
                }
            }

            return codeBlocks;
        }

        /// <summary>
        /// 把围栏后的语言标记转成界面显示用名称：csharp / cs / c# → C#，js → JavaScript，空 → 代码，其余原样返回（去掉空白）。
        /// </summary>
        public static string GetLanguageDisplayName(string language)
        {
            if (string.IsNullOrWhiteSpace(language))
            {
                return "代码";
            }

            string trimmed = language.Trim();
            switch (trimmed.ToLowerInvariant())
            {
                case "cs":
                case "c#":
                case "csharp":
                    return "C#";
                case "js":
                case "javascript":
                    return "JavaScript";
                case "ts":
                case "typescript":
                    return "TypeScript";
                case "json":
                    return "JSON";
                case "xml":
                    return "XML";
                case "sh":
                case "bash":
                case "shell":
                    return "Shell";
                case "hlsl":
                case "shader":
                case "cg":
                    return "Shader";
                default:
                    return trimmed;
            }
        }

        /// <summary>
        /// 代码块标题栏文案，例如：`C# 代码块 #1 · 12 行 · 342 字符`；未闭合时追加 ` · 未闭合`。
        /// index 从 1 开始（界面上显示给用户的编号）。
        /// </summary>
        public static string FormatCodeBlockTitle(int index, OutputSegment block)
        {
            if (block == null || !block.IsCode)
            {
                throw new ArgumentException("只能为代码块生成标题。", nameof(block));
            }

            if (index < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(index), "代码块编号从 1 开始。");
            }

            string content = block.Content ?? string.Empty;
            string state = block.IsClosed ? string.Empty : " · 未闭合";
            return $"{GetLanguageDisplayName(block.Language)} 代码块 #{index} · {block.LineCount} 行 · {content.Length} 字符{state}";
        }

        /// <summary>
        /// 回复成功后的验收日志文案：`共 1 个代码块（均已闭合），共 58 字符` / `共 2 个代码块（其中 1 个未闭合），共 120 字符` / `未发现代码块`。
        /// </summary>
        public static string DescribeCodeBlocks(string reply)
        {
            List<OutputSegment> blocks = ExtractCodeBlocks(reply);
            if (blocks.Count == 0)
            {
                return "未发现代码块";
            }

            int openCount = 0;
            int totalChars = 0;
            for (int i = 0; i < blocks.Count; i++)
            {
                if (!blocks[i].IsClosed)
                {
                    openCount++;
                }

                totalChars += blocks[i].Content.Length;
            }

            string closedText = openCount == 0 ? "均已闭合" : $"其中 {openCount} 个未闭合";
            return $"共 {blocks.Count} 个代码块（{closedText}），共 {totalChars:N0} 字符";
        }

        private static void FlushText(List<OutputSegment> segments, StringBuilder buffer)
        {
            if (buffer.Length == 0)
            {
                return;
            }

            segments.Add(new OutputSegment
            {
                IsCode = false,
                Content = buffer.ToString(),
                Language = string.Empty,
                IsClosed = true,
                LineCount = 0,
            });
            buffer.Clear();
        }

        private static void FlushCode(List<OutputSegment> segments, string language, List<string> codeLines, bool isClosed)
        {
            string code = codeLines.Count == 0 ? string.Empty : string.Join("\n", codeLines);
            segments.Add(new OutputSegment
            {
                IsCode = true,
                Content = code,
                Language = language ?? string.Empty,
                IsClosed = isClosed,
                LineCount = codeLines.Count,
            });
        }
    }
}
