using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W3-04：上下文打包（把选中的 .cs 脚本喂给模型）。
    ///
    /// 背景：模型只能看到我们发给它的内容，而上下文窗口 / 费用 / 延迟都有限，所以不能把整个工程都塞进去。
    /// 本类只负责「一个脚本」的最小可用闭环：
    /// 1. 从 Unity 当前选中项解析出资源路径（<see cref="TryReadSelectedScript"/>，仅支持 Project 里的 .cs 文件）；
    /// 2. 按预算截断（默认单文件最多 <see cref="MaxScriptChars"/> 字符，尽量在换行处切、不切半行代码）；
    /// 3. 估算字符 / token 用量（<see cref="EstimateTokens"/>）；
    /// 4. 把「脚本说明 + 代码块 + 问题」拼成最终的 user message（<see cref="BuildUserMessage"/>）。
    ///
    /// 设计要点：
    /// - 纯逻辑（<see cref="Pack"/> / <see cref="BuildUserMessage"/> / <see cref="FormatUsage"/> / <see cref="EstimateTokens"/>）
    ///   不依赖 Unity API，可直接 EditMode 单测；依赖 Selection / AssetDatabase 的读取集中在一个方法里。
    /// - 截断只发生在「读取之后、拼接之前」，原始文件不动；截断信息同时写进窗口提示、输出区与发给模型的文本里，
    ///   避免模型基于不完整代码给出「已经看全了」的错误结论。
    /// - 不改 <see cref="LLMClient"/>：打包结果就是普通的 user prompt 字符串，请求体、流式、取消、重试全部复用现有链路。
    /// - token 只是粗估（见 <see cref="CharsPerToken"/>），真实用量以回复结束时的 usage.prompt_tokens 为准。
    /// </summary>
    public static class ContextPacker
    {
        /// <summary>单个脚本最多发送的字符数（建议 ≤ 8k）：超出部分截断，不发送。</summary>
        public const int MaxScriptChars = 8000;

        /// <summary>token 粗估口径：约 2 个字符 ≈ 1 token（中文约 0.6 token/字、英文代码约 0.25 token/字符，取偏保守的混合值）。</summary>
        public const int CharsPerToken = 2;

        /// <summary>拼接后的 user message 里给选中脚本 / 问题加的标题，便于模型区分「上下文」与「本次问题」。</summary>
        public const string SelectedScriptHeader = "【选中脚本】";
        public const string QuestionHeader = "【问题】";
        public const string TruncatedCodeCommentPrefix = "// ...（已截断：";

        /// <summary>
        /// 打包结果：原始脚本 → 实际发送的正文 + 预算统计。
        /// 不可变视图（字段只读），窗口与测试共用同一份统计口径，避免日志里各算各的。
        /// </summary>
        public sealed class PackedScript
        {
            /// <summary>Asset 路径（相对工程根目录，例如 Assets/Editor/Core/LLMClient.cs）。</summary>
            public string AssetPath { get; private set; }

            /// <summary>实际发送给模型的脚本正文（未截断时等于原文；截断时是原文的前缀）。</summary>
            public string Content { get; private set; }

            /// <summary>原始文件的字符数（含被截断的部分）。</summary>
            public int OriginalChars { get; private set; }

            /// <summary>本次使用的字符上限。</summary>
            public int MaxChars { get; private set; }

            /// <summary>实际发送的字符数（= Content.Length）。</summary>
            public int UsedChars
            {
                get { return Content != null ? Content.Length : 0; }
            }

            /// <summary>是否发生了截断（原文比实际发送的多）。</summary>
            public bool Truncated
            {
                get { return OriginalChars > UsedChars; }
            }

            /// <summary>被截断、未发送的字符数。</summary>
            public int OmittedChars
            {
                get { return OriginalChars - UsedChars; }
            }

            /// <summary>正文的 token 粗估（向上取整）。</summary>
            public int EstimatedTokens
            {
                get { return EstimateTokens(UsedChars); }
            }

            internal PackedScript(string assetPath, string content, int originalChars, int maxChars)
            {
                AssetPath = assetPath;
                Content = content;
                OriginalChars = originalChars;
                MaxChars = maxChars;
            }
        }

        /// <summary>
        /// 判断资源路径是否是 .cs 脚本（忽略大小写）；空值 / 文件夹 / 其他扩展名返回 false。
        /// 这里只做路径判断，不访问磁盘，便于单测。
        /// </summary>
        public static bool IsCSharpScriptPath(string assetPath)
        {
            if (string.IsNullOrWhiteSpace(assetPath))
            {
                return false;
            }

            return assetPath.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 字符数 → token 粗估（向上取整）：0 字符为 0；1 字符为 1；8000 字符约 4000 tokens。
        /// 仅用于预算展示与日志参考，实际用量以服务端 usage.prompt_tokens 为准。
        /// </summary>
        public static int EstimateTokens(int charCount)
        {
            if (charCount <= 0)
            {
                return 0;
            }

            return (charCount + CharsPerToken - 1) / CharsPerToken;
        }

        /// <summary>
        /// 把一个脚本原文按预算打包（不截原文对象，只取前缀）：
        /// - 原文长度 ≤ maxChars：完整保留，Truncated = false；
        /// - 原文超限：截到 maxChars 以内，并尽量回退到最近的换行处（避免把一行代码从中间切断），
        ///   但回退不跨过预算的一半，防止文件只有开头一点有换行时把内容截得过短。
        /// </summary>
        /// <param name="assetPath">Asset 路径（仅用于展示与拼接，非空）。</param>
        /// <param name="sourceText">脚本原文（null 按空字符串处理）。</param>
        /// <param name="maxChars">字符上限，默认 <see cref="MaxScriptChars"/>；必须大于 0。</param>
        public static PackedScript Pack(string assetPath, string sourceText, int maxChars = MaxScriptChars)
        {
            if (string.IsNullOrWhiteSpace(assetPath))
            {
                throw new ArgumentException("assetPath 不能为空。", nameof(assetPath));
            }

            if (maxChars <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxChars), "字符上限必须大于 0。");
            }

            string source = sourceText ?? string.Empty;
            int cut = source.Length;
            if (cut > maxChars)
            {
                cut = maxChars;

                // 在 [0, cut-1] 里找最后一个换行；找到且位置不算太靠前时，截到换行之后（保留整行）。
                int lastNewLine = source.LastIndexOf('\n', cut - 1, cut);
                if (lastNewLine >= maxChars / 2)
                {
                    cut = lastNewLine + 1;
                }
            }

            return new PackedScript(assetPath, source.Substring(0, cut), source.Length, maxChars);
        }

        /// <summary>
        /// 拼出最终发给模型的 user message：脚本说明与用量 → ```csharp 代码块（超限时末尾加截断注释）→ 【问题】。
        /// 脚本永远排在问题前面（「拼到 user message 前」），并明确要求模型引用脚本里真实存在的类名 / 方法名 / 字段名。
        /// </summary>
        public static string BuildUserMessage(PackedScript script, string question)
        {
            if (script == null)
            {
                throw new ArgumentNullException(nameof(script));
            }

            StringBuilder builder = new StringBuilder();
            builder.Append("以下是选中的 Unity 脚本，请结合它的真实实现回答问题；引用时使用脚本中真实存在的类名、方法名与字段名。\n");
            builder.Append(SelectedScriptHeader)
                .Append(script.AssetPath)
                .Append("（").Append(script.UsedChars.ToString("N0", CultureInfo.InvariantCulture))
                .Append(" / ").Append(script.MaxChars.ToString("N0", CultureInfo.InvariantCulture))
                .Append(" 字符，约 ").Append(script.EstimatedTokens.ToString("N0", CultureInfo.InvariantCulture))
                .Append(" tokens");
            if (script.Truncated)
            {
                builder.Append("；原文 ").Append(script.OriginalChars.ToString("N0", CultureInfo.InvariantCulture))
                    .Append(" 字符，已截断 ").Append(script.OmittedChars.ToString("N0", CultureInfo.InvariantCulture))
                    .Append(" 字符（只发送开头部分，后续内容未提供）");
            }

            builder.Append("）\n");
            builder.Append("```csharp\n");
            builder.Append(script.Content);
            if (!script.Content.EndsWith("\n", StringComparison.Ordinal))
            {
                builder.Append('\n');
            }

            if (script.Truncated)
            {
                builder.Append(TruncatedCodeCommentPrefix)
                    .Append("仅发送前 ").Append(script.UsedChars.ToString("N0", CultureInfo.InvariantCulture))
                    .Append(" 字符，剩余 ").Append(script.OmittedChars.ToString("N0", CultureInfo.InvariantCulture))
                    .Append(" 字符未发送）\n");
            }

            builder.Append("```\n\n");
            builder.Append(QuestionHeader).Append('\n');
            builder.Append((question ?? string.Empty).Trim());
            return builder.ToString();
        }

        /// <summary>
        /// 预算使用情况的一行说明（窗口状态区、输出区、Console 共用同一文案）：
        /// 未截断：`5,748 / 8,000 字符（约 2,874 tokens）`；
        /// 已截断：`8,000 / 8,000 字符（约 4,000 tokens）；原文 12,345 字符，已截断 4,345 字符`。
        /// </summary>
        public static string FormatUsage(PackedScript script)
        {
            if (script == null)
            {
                throw new ArgumentNullException(nameof(script));
            }

            string usage = string.Format(
                CultureInfo.InvariantCulture,
                "{0:N0} / {1:N0} 字符（约 {2:N0} tokens）",
                script.UsedChars,
                script.MaxChars,
                script.EstimatedTokens);

            if (script.Truncated)
            {
                usage += string.Format(
                    CultureInfo.InvariantCulture,
                    "；原文 {0:N0} 字符，已截断 {1:N0} 字符",
                    script.OriginalChars,
                    script.OmittedChars);
            }

            return usage;
        }

        /// <summary>
        /// 整条请求的输入 token 粗估 =（System Prompt 字符 + 实际发送的脚本正文 + 问题字符）/ 2。
        /// 只用于窗口提示与 Console 对照，实际以服务端返回的 usage.prompt_tokens 为准。
        /// </summary>
        public static int EstimateInputTokens(int systemPromptChars, PackedScript script, string question)
        {
            int totalChars = Math.Max(0, systemPromptChars)
                + (script != null ? script.UsedChars : 0)
                + (question != null ? question.Length : 0);
            return EstimateTokens(totalChars);
        }

        /// <summary>
        /// 读取 Unity 当前选中项对应的 .cs 脚本并打包（依赖 Selection / AssetDatabase / 磁盘，只能在 Unity 编辑器里调用）。
        /// 失败不抛异常：返回 false，并通过 error 给出可直接展示给用户的中文原因
        /// （未选中 / 选中的是场景对象 / 选中的是文件夹 / 不是 .cs / 读取失败）。
        /// </summary>
        public static bool TryReadSelectedScript(out PackedScript script, out string error)
        {
            script = null;
            if (!TryReadSelectedScriptText(out string assetPath, out string source, out error))
            {
                return false;
            }

            script = Pack(assetPath, source);
            return true;
        }

        /// <summary>
        /// 读取 Unity 当前选中项对应的 .cs 脚本**全文**（W3-04 打包与 W4-01 审查输入共用）：
        /// 校验顺序 未选中 → 非 Asset（场景对象等）→ 文件夹 → 非 .cs → 读取磁盘文件；
        /// 失败返回 false，error 为可直接展示给用户的中文原因，不抛异常。
        /// </summary>
        internal static bool TryReadSelectedScriptText(out string assetPath, out string source, out string error)
        {
            assetPath = null;
            source = null;
            error = null;

            UnityEngine.Object selected = Selection.activeObject;
            if (selected == null)
            {
                error = "当前没有选中任何资源：请先在 Project 窗口选中一个 .cs 脚本";
                return false;
            }

            string path = AssetDatabase.GetAssetPath(selected);
            if (string.IsNullOrEmpty(path))
            {
                // 例如 Hierarchy 里选中的 GameObject / 组件：没有对应的 Asset 路径。
                error = $"选中的是「{selected.name}」（{selected.GetType().Name}），不在 Project 资源目录里；请在 Project 窗口选中 .cs 文件";
                return false;
            }

            if (AssetDatabase.IsValidFolder(path))
            {
                error = $"选中的是文件夹「{path}」，请选中具体的 .cs 文件";
                return false;
            }

            if (!IsCSharpScriptPath(path))
            {
                error = $"选中的不是 .cs 脚本：「{path}」";
                return false;
            }

            try
            {
                string fullPath = AssetPathToFullPath(path);
                source = File.ReadAllText(fullPath, Encoding.UTF8);
                assetPath = path;
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // 文件被占用 / 无权限等情况按可读错误返回，不影响窗口继续发送不带上下文的问题。
                error = $"读取脚本失败「{path}」：{ex.Message}";
                return false;
            }
        }

        /// <summary>把 Asset 路径转成磁盘绝对路径：`Assets/...` 相对 Application.dataPath 的上一级，其余按原路径处理。</summary>
        private static string AssetPathToFullPath(string assetPath)
        {
            string normalized = assetPath.Replace('\\', '/');
            const string assetsPrefix = "Assets/";
            if (normalized.StartsWith(assetsPrefix, StringComparison.Ordinal))
            {
                string relative = normalized.Substring(assetsPrefix.Length).Replace('/', Path.DirectorySeparatorChar);
                return Path.Combine(Application.dataPath, relative);
            }

            return Path.GetFullPath(normalized);
        }
    }
}
