using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W4-01：代码审查输入准备（读取选中脚本全文、转换成带行号文本、统计行数 / 字符数）。
    ///
    /// 背景：代码审查要求模型引用「第 N 行」来定位问题，只有带行号的上下文才让结论可核对；
    /// 与 W3-04 的「对话上下文打包」不同，审查需要**全文 + 行号**（不做 8,000 字符截断），
    /// 所以单独一个类，避免改动已经稳定的 <see cref="ContextPacker"/> 打包口径。
    ///
    /// 设计要点：
    /// - 纯逻辑（<see cref="NormalizeNewLines"/> / <see cref="CountLines"/> / <see cref="BuildNumberedContent"/> /
    ///   <see cref="Prepare"/> / <see cref="FormatSummary"/> / <see cref="FormatLog"/> / <see cref="BuildPreview"/>）
    ///   不依赖 Unity API，可直接 EditMode 单测；
    /// - 依赖 Selection / AssetDatabase 的读取集中在 <see cref="TryReadSelectedScript"/>，
    ///   并复用 <see cref="ContextPacker.TryReadSelectedScriptText"/>，保证「未选中 / 文件夹 / 非 .cs / 读取失败」
    ///   的错误文案与 W3-04 完全一致；
    /// - 行号格式固定为 `N | 原文`（行号右对齐；空行写 `N |` 不带尾随空格），W4-02 的审查 Prompt 直接使用
    ///   <see cref="ReviewInput.NumberedContent"/>，模型输出的 line 字段即对应这里的行号；
    /// - 超过 <see cref="ContextPacker.MaxScriptChars"/> 只做提示（<see cref="ReviewInput.ExceedsBudget"/>），
    ///   本任务不截断，截断 / 分段策略留给 W4-02 设计审查 Prompt 时决定。
    /// </summary>
    public static class ScriptReviewInput
    {
        /// <summary>行号与代码正文之间的分隔（空行只保留 "N |"，不追加尾部空格）。</summary>
        public const string LineNumberSeparator = " | ";

        /// <summary>窗口折叠预览默认显示的最大行数。</summary>
        public const int DefaultPreviewLines = 10;

        /// <summary>
        /// 审查输入：原文 + 带行号文本 + 统计信息。
        /// 不可变视图（字段只读），窗口、Console 日志与测试共用同一份统计口径。
        /// </summary>
        public sealed class ReviewInput
        {
            /// <summary>Asset 路径（相对工程根目录，例如 Assets/Scripts/Test/BadExample.cs）。</summary>
            public string AssetPath { get; private set; }

            /// <summary>文件名（Asset 路径的最后一段，例如 BadExample.cs）。</summary>
            public string FileName { get; private set; }

            /// <summary>脚本原文（换行已归一化为 \n；未截断）。</summary>
            public string Content { get; private set; }

            /// <summary>带行号文本：每行 `N | 原文`（行号右对齐，空行写 `N |`），行间用 \n 连接。</summary>
            public string NumberedContent { get; private set; }

            /// <summary>总行数（按归一化后的换行口径：空文本 0 行，末尾换行不额外算一行）。</summary>
            public int LineCount { get; private set; }

            /// <summary>原文总字符数。</summary>
            public int CharCount
            {
                get { return Content != null ? Content.Length : 0; }
            }

            /// <summary>带行号文本的总字符数（真正要发给模型的那份文本的长度）。</summary>
            public int NumberedCharCount
            {
                get { return NumberedContent != null ? NumberedContent.Length : 0; }
            }

            /// <summary>带行号文本的 token 粗估（复用 W3-04 的 2 字符 ≈ 1 token 口径）。</summary>
            public int EstimatedTokens
            {
                get { return ContextPacker.EstimateTokens(NumberedCharCount); }
            }

            /// <summary>
            /// 带行号文本是否超过上下文打包的单文件预算（<see cref="ContextPacker.MaxScriptChars"/>）。
            /// 只用于提示（W4-01 不截断），实际截断 / 分段策略在 W4-02 设计审查 Prompt 时确定。
            /// </summary>
            public bool ExceedsBudget
            {
                get { return NumberedCharCount > ContextPacker.MaxScriptChars; }
            }

            internal ReviewInput(string assetPath, string fileName, string content, string numberedContent, int lineCount)
            {
                AssetPath = assetPath;
                FileName = fileName;
                Content = content;
                NumberedContent = numberedContent;
                LineCount = lineCount;
            }
        }

        /// <summary>
        /// 把 \r\n 与单独的 \r 统一成 \n（Windows 脚本多为 CRLF，行号切分与发给模型的文本都用 \n）。
        /// null 按空字符串处理。
        /// </summary>
        public static string NormalizeNewLines(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            return text.Replace("\r\n", "\n").Replace('\r', '\n');
        }

        /// <summary>
        /// 统计行数（与 <see cref="BuildNumberedContent"/> 使用同一口径）：
        /// - 空文本 → 0 行；
        /// - 末尾换行不额外算一行（"a\nb\n" → 2 行）；
        /// - 中间空行照常算一行（"a\n\nb" → 3 行）；
        /// - 只有换行 "\n" → 1 行（一行空行）。
        /// </summary>
        public static int CountLines(string text)
        {
            return SplitNormalizedLines(NormalizeNewLines(text)).Count;
        }

        /// <summary>
        /// 生成带行号文本：第 i 行（1 起）写成 `N | 原文`；行号按总行数的位数右对齐（1~9 行宽度 1，10~99 行宽度 2），
        /// 便于模型和人对齐阅读。空行只写 `N |`（不带尾随空格）；保留原文缩进与 Tab，不改写代码。
        /// 空文本返回空字符串。
        /// </summary>
        public static string BuildNumberedContent(string text)
        {
            List<string> lines = SplitNormalizedLines(NormalizeNewLines(text));
            if (lines.Count == 0)
            {
                return string.Empty;
            }

            int width = lines.Count.ToString(CultureInfo.InvariantCulture).Length;
            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < lines.Count; i++)
            {
                string number = (i + 1).ToString(CultureInfo.InvariantCulture).PadLeft(width, ' ');
                builder.Append(number).Append(" |");
                if (lines[i].Length > 0)
                {
                    builder.Append(' ').Append(lines[i]);
                }

                if (i < lines.Count - 1)
                {
                    builder.Append('\n');
                }
            }

            return builder.ToString();
        }

        /// <summary>
        /// 由「Asset 路径 + 原文」准备审查输入（纯函数，不读盘）：
        /// 归一化换行 → 统计行数 → 生成带行号文本。
        /// assetPath 为空白时抛 <see cref="ArgumentException"/>；sourceText 为 null 按空文件处理。
        /// </summary>
        public static ReviewInput Prepare(string assetPath, string sourceText)
        {
            if (string.IsNullOrWhiteSpace(assetPath))
            {
                throw new ArgumentException("assetPath 不能为空。", nameof(assetPath));
            }

            string normalizedPath = assetPath.Replace('\\', '/');
            string fileName = ExtractFileName(normalizedPath);
            string content = NormalizeNewLines(sourceText);
            string numbered = BuildNumberedContent(content);
            int lineCount = CountLines(content);
            return new ReviewInput(normalizedPath, fileName, content, numbered, lineCount);
        }

        /// <summary>
        /// 窗口展示用的摘要文案（不直接写日志）：
        /// 第一行给路径，第二行给文件名 / 总行数 / 字符数 / 带行号后的字符数与 token 估算；
        /// 超出预算时追加一行提示（只提示、不截断）。
        /// </summary>
        public static string FormatSummary(ReviewInput input)
        {
            if (input == null)
            {
                return "审查输入：未准备";
            }

            StringBuilder builder = new StringBuilder();
            builder.Append("审查输入：").Append(input.AssetPath).Append('\n');
            builder.Append("文件名：").Append(input.FileName)
                .Append(" ｜ 总行数：").Append(input.LineCount.ToString("N0", CultureInfo.InvariantCulture)).Append(" 行")
                .Append(" ｜ 字符数：").Append(input.CharCount.ToString("N0", CultureInfo.InvariantCulture)).Append(" 字符")
                .Append(" ｜ 带行号后：").Append(input.NumberedCharCount.ToString("N0", CultureInfo.InvariantCulture)).Append(" 字符")
                .Append("（约 ").Append(input.EstimatedTokens.ToString("N0", CultureInfo.InvariantCulture)).Append(" tokens）");

            if (input.ExceedsBudget)
            {
                builder.Append('\n')
                    .Append("提示：带行号后已超过上下文打包预算（")
                    .Append(ContextPacker.MaxScriptChars.ToString("N0", CultureInfo.InvariantCulture))
                    .Append(" 字符）；W4-01 不截断，截断 / 分段策略在 W4-02 设计审查 Prompt 时确定。");
            }

            return builder.ToString();
        }

        /// <summary>
        /// Console 验收日志（纯逻辑，便于单测）：
        /// `[AI 助手] 审查输入：{路径}；文件名 {文件名}；总行数 {N} 行；字符数 {M} 字符；带行号后 {K} 字符（约 {T} tokens）。`
        /// 超出预算时追加 `；已超过上下文打包预算（{预算} 字符），未截断`。
        /// </summary>
        public static string FormatLog(ReviewInput input)
        {
            if (input == null)
            {
                return "[AI 助手] 审查输入：未准备。";
            }

            string text = string.Format(
                CultureInfo.InvariantCulture,
                "[AI 助手] 审查输入：{0}；文件名 {1}；总行数 {2:N0} 行；字符数 {3:N0} 字符；带行号后 {4:N0} 字符（约 {5:N0} tokens）。",
                input.AssetPath,
                input.FileName,
                input.LineCount,
                input.CharCount,
                input.NumberedCharCount,
                input.EstimatedTokens);

            if (input.ExceedsBudget)
            {
                text += string.Format(
                    CultureInfo.InvariantCulture,
                    "已超过上下文打包预算（{0:N0} 字符），未截断。",
                    ContextPacker.MaxScriptChars);
            }

            return text;
        }

        /// <summary>
        /// 带行号文本的窗口预览：最多显示前 <paramref name="maxLines"/> 行，超出时在末尾追加
        /// `…（其余 X 行未显示，共 Y 行）`；空文件返回占位说明。
        /// </summary>
        public static string BuildPreview(ReviewInput input, int maxLines = DefaultPreviewLines)
        {
            if (input == null)
            {
                return string.Empty;
            }

            if (input.LineCount == 0 || string.IsNullOrEmpty(input.NumberedContent))
            {
                return "（空文件，0 行）";
            }

            if (maxLines <= 0)
            {
                return string.Empty;
            }

            string[] lines = input.NumberedContent.Split('\n');
            if (lines.Length <= maxLines)
            {
                return input.NumberedContent;
            }

            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < maxLines; i++)
            {
                if (i > 0)
                {
                    builder.Append('\n');
                }

                builder.Append(lines[i]);
            }

            int hidden = input.LineCount - maxLines;
            builder.Append('\n')
                .Append("…（其余 ").Append(hidden.ToString("N0", CultureInfo.InvariantCulture))
                .Append(" 行未显示，共 ").Append(input.LineCount.ToString("N0", CultureInfo.InvariantCulture)).Append(" 行）");
            return builder.ToString();
        }

        /// <summary>
        /// 读取 Unity 当前选中项对应的 .cs 脚本并准备审查输入（依赖 Selection / AssetDatabase / 磁盘，只能在 Unity 编辑器里调用）。
        /// 失败不抛异常：返回 false，error 为可直接展示给用户的中文原因（与 W3-04 共用同一套读取与错误文案）。
        /// </summary>
        public static bool TryReadSelectedScript(out ReviewInput input, out string error)
        {
            input = null;
            if (!ContextPacker.TryReadSelectedScriptText(out string assetPath, out string source, out error))
            {
                return false;
            }

            input = Prepare(assetPath, source);
            return true;
        }

        /// <summary>取 Asset 路径最后一段作为文件名（路径已统一为 /；无斜杠时原样返回）。</summary>
        private static string ExtractFileName(string normalizedPath)
        {
            int slash = normalizedPath.LastIndexOf('/');
            return slash >= 0 && slash < normalizedPath.Length - 1
                ? normalizedPath.Substring(slash + 1)
                : normalizedPath;
        }

        /// <summary>
        /// 按 \n 切行并去掉「末尾换行」带来的那个空尾项（"a\n" → ["a"]；"a\nb" → ["a","b"]；
        /// "\n" → [""]；"" → []）。所有行号相关逻辑都经这里，保证 CountLines 与 BuildNumberedContent 口径一致。
        /// </summary>
        private static List<string> SplitNormalizedLines(string normalized)
        {
            List<string> lines = new List<string>();
            if (normalized.Length == 0)
            {
                return lines;
            }

            string[] raw = normalized.Split('\n');
            int count = raw.Length;
            if (count > 0 && raw[count - 1].Length == 0)
            {
                count--; // 文件末尾的换行不是一行新内容
            }

            for (int i = 0; i < count; i++)
            {
                lines.Add(raw[i]);
            }

            return lines;
        }
    }
}
