using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W5-01：解析「生成 Editor 脚本」的模型回复——提取代码、识别类名与建议保存路径，并做程序化检查
    /// （using / UnityEngine / UnityEditor / [MenuItem] / 无占位符），同时提供窗口显示与 Console 日志的纯函数文案。
    ///
    /// 设计要点：
    /// - 模型输出只是候选，程序负责收卷：无论回复里是否包了 ``` 围栏、带了多少解释文字，都先用
    ///   <see cref="CodeBlockParser.ExtractCodeBlocks"/> 找代码块（优先 csharp + 含 class 的块），
    ///   没有围栏但整段含 class 时也当代码处理；提取不到或找不到 class 声明时返回带中文原因的结果，
    ///   原始回复保留在 <see cref="GeneratedScriptResult.RawText"/>，窗口降级显示，不静默丢弃；
    /// - 类名用正则从代码里提取（优先 `public class`，其次任意 `class`），保存路径统一拼成
    ///   `Assets/Editor/Generated/{类名}.cs`；类名含非法字符 / 路径分隔符时 <see cref="BuildSavePath"/> 返回空串；
    /// - 不做编译：编译验收由 Unity 导入时完成（W5-01 只显示不保存，W5-02 才写盘），这里只做静态检查
    ///   （缺 using / 缺 [MenuItem] / 占位符等），结果逐条列在窗口检查清单里提示人工审核；
    /// - 纯字符串处理、不依赖 Unity API，EditMode 测试与离线校验可直接调用。
    /// </summary>
    public static class GeneratedScriptParser
    {
        /// <summary>生成脚本的建议保存目录（与 <see cref="ScriptGenerationPrompt.GeneratedFolder"/> 保持一致）。</summary>
        public const string SaveFolder = ScriptGenerationPrompt.GeneratedFolder;

        private const string CheckPassedPrefix = "✓ ";
        private const string CheckFailedPrefix = "✗ ";

        private static readonly Regex UsingRegex = new Regex(
            @"^\s*using\s+[A-Za-z_][A-Za-z0-9_.]*\s*;",
            RegexOptions.Multiline);

        private static readonly Regex UnityEngineUsingRegex = new Regex(
            @"^\s*using\s+UnityEngine\s*;",
            RegexOptions.Multiline);

        private static readonly Regex UnityEditorUsingRegex = new Regex(
            @"^\s*using\s+UnityEditor\s*;",
            RegexOptions.Multiline);

        private static readonly Regex MenuItemRegex = new Regex(
            @"\[\s*(?:UnityEditor\.)?MenuItem\s*\(");

        private static readonly Regex PublicClassRegex = new Regex(
            @"^\s*public\s+(?:(?:static|abstract|sealed|partial)\s+)*class\s+([A-Za-z_][A-Za-z0-9_]*)",
            RegexOptions.Multiline);

        private static readonly Regex AnyClassRegex = new Regex(
            @"^\s*(?:(?:public|internal|private|protected)\s+)?(?:(?:static|abstract|sealed|partial)\s+)*class\s+([A-Za-z_][A-Za-z0-9_]*)",
            RegexOptions.Multiline);

        private static readonly Regex ValidIdentifierRegex = new Regex(@"^[A-Za-z_][A-Za-z0-9_]*$");

        private static readonly Regex TodoRegex = new Regex(@"\bTODO\b");

        private static readonly Regex NotImplementedRegex = new Regex(@"\bNotImplementedException\b");

        // 注释里的省略号 / 「省略」或块注释占位（如 // ...、// 省略其余代码、/* ... */）。
        private static readonly Regex EllipsisCommentRegex = new Regex(
            @"//[^\n]*(?:\.\.\.|…|省略)|/\*\s*(?:\.\.\.|…|省略)");

        // 注释里显式写「占位」。
        private static readonly Regex PlaceholderCommentRegex = new Regex(
            @"//[^\n]*占位|/\*[^\n]*占位");

        /// <summary>
        /// 解析模型回复：提取代码 → 规范化 → 识别类名 → 计算保存路径与检查项。
        /// reply 为 null / 空白 / 无代码 / 无 class 声明时返回失败结果（<see cref="GeneratedScriptResult.IsSuccess"/> 为 false，
        /// <see cref="GeneratedScriptResult.Error"/> 给出中文原因，RawText 始终保留原文）。
        /// W5-01 修正：truncated = true（模型回复因 max_tokens 被截断，finish_reason = "length"）时直接返回失败，
        /// 不把半截代码当成功展示 / 复制；即便没有 truncated 标记，大括号不匹配的代码也会被判为不完整。
        /// </summary>
        public static GeneratedScriptResult Parse(string reply, bool truncated = false)
        {
            string raw = reply ?? string.Empty;
            if (truncated)
            {
                return GeneratedScriptResult.Failure(
                    raw,
                    "模型回复达到 max_tokens 上限被截断（finish_reason = length），脚本不完整；请重试或把需求拆小");
            }

            string extracted = ExtractCode(raw);
            string code = NormalizeCode(extracted);
            if (code.Length == 0)
            {
                return GeneratedScriptResult.Failure(raw, "模型没有返回可用的脚本内容");
            }

            string className = ExtractClassName(code);
            if (className.Length == 0)
            {
                return GeneratedScriptResult.Failure(raw, "未在生成的代码中找到 class 声明（无法确定类名与保存路径）");
            }

            if (!HasBalancedBraces(code))
            {
                return GeneratedScriptResult.Failure(
                    raw,
                    "生成的代码大括号不匹配，脚本不完整（可能回复被截断或输出中断）；请重试");
            }

            bool hasUsing = UsingRegex.IsMatch(code);
            bool hasUnityEngineUsing = UnityEngineUsingRegex.IsMatch(code);
            bool hasUnityEditorUsing = UnityEditorUsingRegex.IsMatch(code);
            bool hasMenuItem = MenuItemRegex.IsMatch(code);
            List<string> placeholderHits = CollectPlaceholderHits(code);

            return GeneratedScriptResult.Success(
                raw,
                code,
                className,
                BuildSavePath(className),
                CountLines(code),
                code.Length,
                hasUsing,
                hasUnityEngineUsing,
                hasUnityEditorUsing,
                hasMenuItem,
                placeholderHits);
        }

        /// <summary>
        /// 计算建议保存路径：`Assets/Editor/Generated/{className}.cs`。
        /// className 为空 / 不是合法 C# 标识符（含空格、路径分隔符、`..` 等）时返回空字符串，防止路径越界。
        /// </summary>
        public static string BuildSavePath(string className)
        {
            if (string.IsNullOrWhiteSpace(className))
            {
                return string.Empty;
            }

            string trimmed = className.Trim();
            if (!ValidIdentifierRegex.IsMatch(trimmed))
            {
                return string.Empty;
            }

            return SaveFolder + "/" + trimmed + ".cs";
        }

        /// <summary>
        /// 检查清单（多行文本，每行 `✓` 或 `✗`）：含 using / using UnityEngine; / using UnityEditor; /
        /// [MenuItem] 菜单入口 / 无占位符。解析失败或 null 返回空字符串。
        /// </summary>
        public static string FormatChecklist(GeneratedScriptResult result)
        {
            if (result == null || !result.IsSuccess)
            {
                return string.Empty;
            }

            List<string> lines = new List<string>
            {
                result.HasUsing
                    ? CheckPassedPrefix + "含 using 语句"
                    : CheckFailedPrefix + "缺少 using 语句",
                result.HasUnityEngineUsing
                    ? CheckPassedPrefix + "含 using UnityEngine;"
                    : CheckFailedPrefix + "缺少 using UnityEngine;",
                result.HasUnityEditorUsing
                    ? CheckPassedPrefix + "含 using UnityEditor;"
                    : CheckFailedPrefix + "缺少 using UnityEditor;",
                result.HasMenuItem
                    ? CheckPassedPrefix + "含 [MenuItem] 菜单入口"
                    : CheckFailedPrefix + "未找到 [MenuItem] 菜单入口（无法从菜单调用）",
                result.HasPlaceholder
                    ? CheckFailedPrefix + "发现占位符：" + string.Join("、", result.PlaceholderHits)
                    : CheckPassedPrefix + "无占位符（TODO / 省略 / NotImplementedException）"
            };
            return string.Join("\n", lines.ToArray());
        }

        /// <summary>
        /// 生成结果摘要（窗口「脚本生成」区 HelpBox）：类名 / 建议保存路径（注明当前不保存）/ 行数与字符数 /
        /// 检查是否全部通过。null 返回「（尚无生成结果）」，解析失败返回「解析失败：原因」。
        /// </summary>
        public static string FormatSummary(GeneratedScriptResult result)
        {
            if (result == null)
            {
                return "（尚无生成结果）";
            }

            if (!result.IsSuccess)
            {
                return "解析失败：" + result.Error;
            }

            StringBuilder builder = new StringBuilder();
            builder.Append("类名：").Append(result.ClassName).Append('\n');
            builder.Append("保存路径（W5-02 起才写入，当前不保存）：").Append(result.SavePath).Append('\n');
            builder.Append(result.LineCount.ToString("N0", CultureInfo.InvariantCulture))
                .Append(" 行 / ")
                .Append(result.CharCount.ToString("N0", CultureInfo.InvariantCulture))
                .Append(" 字符 ｜ ");
            builder.Append(result.PassesChecks
                ? "检查全部通过"
                : "检查有 " + result.FailedCheckCount.ToString(CultureInfo.InvariantCulture) + " 项未通过（见下方清单）");
            return builder.ToString();
        }

        /// <summary>
        /// 同名文件提示（窗口显示）：项目里已存在该保存路径时返回提醒（W5-02 保存时会提示覆盖），
        /// 否则或路径为空返回空字符串。
        /// </summary>
        public static string FormatExistingFileNote(string savePath, bool exists)
        {
            if (!exists || string.IsNullOrEmpty(savePath))
            {
                return string.Empty;
            }

            return "注意：项目中已存在同名脚本 " + savePath + "，W5-02 保存时会提示覆盖。";
        }

        /// <summary>
        /// 脚本生成请求发出前的 Console 日志（纯逻辑，便于单测）：需求字符数、生成 Prompt 字符数、
        /// user message 字符数与整条请求的 token 粗估（与 W3-04 的 2 字符 ≈ 1 token 口径一致）。
        /// </summary>
        public static string FormatGenerateRequestLog(string requirement, string userMessage)
        {
            if (string.IsNullOrWhiteSpace(requirement))
            {
                return "[AI 助手] 生成请求：需求为空，未发起请求。";
            }

            int requirementChars = requirement.Trim().Length;
            int userChars = userMessage != null ? userMessage.Length : 0;
            int totalChars = ScriptGenerationPrompt.System.Length + userChars;
            return $"[AI 助手] 生成请求：需求 {requirementChars:N0} 字符；" +
                   $"生成 System Prompt {ScriptGenerationPrompt.System.Length:N0} 字符；user message {userChars:N0} 字符；" +
                   $"整条请求估算约 {ContextPacker.EstimateTokens(totalChars):N0} tokens。";
        }

        /// <summary>
        /// 解析成功时的 Console 验收日志：类名、保存路径（注明仅显示未保存）、行数 / 字符数、
        /// 检查是否通过（未通过时给出项数）、原始回复字符数。
        /// </summary>
        public static string FormatParseLog(GeneratedScriptResult result)
        {
            if (result == null)
            {
                return "[AI 助手] 生成结果：未解析。";
            }

            int rawChars = result.RawText != null ? result.RawText.Length : 0;
            if (!result.IsSuccess)
            {
                return $"[AI 助手] 生成结果：脚本解析失败（{result.Error}），已按纯文本保留原始回复，未生成保存路径；" +
                       $"原始回复 {rawChars} 字符。";
            }

            string checkText = result.PassesChecks
                ? "检查全部通过"
                : "检查未通过 " + result.FailedCheckCount.ToString(CultureInfo.InvariantCulture) + " 项";

            return $"[AI 助手] 生成结果：解析成功，类名 {result.ClassName}；保存路径 {result.SavePath}（仅显示，未保存）；" +
                   $"{result.LineCount:N0} 行 / {result.CharCount:N0} 字符；{checkText}；原始回复 {rawChars} 字符。";
        }

        /// <summary>
        /// 解析失败时的 Console 日志：失败原因、已按纯文本保留原始回复、未生成保存路径（窗口降级提示）。
        /// </summary>
        public static string FormatFallbackLog(GeneratedScriptResult result)
        {
            if (result == null)
            {
                return "[AI 助手] 生成结果：未解析。";
            }

            int rawChars = result.RawText != null ? result.RawText.Length : 0;
            return $"[AI 助手] 生成结果：脚本解析失败（{result.Error}），已按纯文本保留原始回复，未生成保存路径；" +
                   $"原始回复 {rawChars} 字符。";
        }

        /// <summary>
        /// 生成结束后追加到输出区的结构化摘要（纯逻辑，便于单测）：
        /// - 成功：`[生成结果] 解析成功：类名 X；保存路径（W5-02 起才写入，当前不保存）Assets/...；N 行 / M 字符；检查全部通过（或：检查有 K 项未通过：…）（详见「脚本生成」区）。`
        /// - 降级：`[降级显示] 生成的脚本解析失败（原因），已按纯文本保留上面的原始回复，未生成保存路径；可重试或手动检查。`
        /// </summary>
        public static string FormatOutputNotice(GeneratedScriptResult result)
        {
            if (result == null)
            {
                return "[生成结果] 未解析。";
            }

            if (!result.IsSuccess)
            {
                return $"[降级显示] 生成的脚本解析失败（{result.Error}），已按纯文本保留上面的原始回复，未生成保存路径；可重试或手动检查。";
            }

            string checkText = result.PassesChecks
                ? "检查全部通过"
                : "检查有 " + result.FailedCheckCount.ToString(CultureInfo.InvariantCulture) + " 项未通过：" + FormatFailedChecks(result);

            return $"[生成结果] 解析成功：类名 {result.ClassName}；保存路径（W5-02 起才写入，当前不保存）{result.SavePath}；" +
                   $"{result.LineCount:N0} 行 / {result.CharCount:N0} 字符；{checkText}（详见「脚本生成」区）。";
        }

        /// <summary>复制成功时的 Console 日志：类名与字符数；没有可复制脚本时返回失败提示。</summary>
        public static string FormatCopyScriptLog(GeneratedScriptResult result)
        {
            if (result == null || !result.IsSuccess || result.Code.Length == 0)
            {
                return "[AI 助手] 复制生成脚本失败：没有可复制的脚本。";
            }

            return $"[AI 助手] 已复制生成的脚本：{result.ClassName}（{result.CharCount} 字符）到剪贴板。";
        }

        /// <summary>复制成功后的窗口状态行文案：`已复制脚本 {类名} 到剪贴板（N 字符）。`</summary>
        public static string FormatCopyStatus(GeneratedScriptResult result)
        {
            if (result == null || !result.IsSuccess || result.Code.Length == 0)
            {
                return "复制失败：没有可复制的脚本。";
            }

            return $"已复制脚本 {result.ClassName} 到剪贴板（{result.CharCount} 字符）。";
        }

        /// <summary>输入框为空时点击「生成脚本」的窗口状态提示。</summary>
        public static string FormatEmptyRequirementStatus()
        {
            return "请先在上方输入框填写需求（例如：批量给选中的物体加前缀），再点「生成脚本」。";
        }

        /// <summary>输入框为空时点击「生成脚本」的 Console 提示（Warning）。</summary>
        public static string FormatEmptyRequirementLog()
        {
            return "[AI 助手] 无法生成脚本：输入框为空，请先填写需求。";
        }

        /// <summary>
        /// 从模型回复中提取代码：优先「csharp / cs / c# 且含 class 声明」的代码块，其次任意含 class 的代码块，
        /// 再次第一个非空代码块；完全没有围栏但整段含 class 声明时把整段当代码（模型偶尔直接输出裸代码）。
        /// 提取不到返回空字符串。
        /// </summary>
        private static string ExtractCode(string reply)
        {
            if (string.IsNullOrWhiteSpace(reply))
            {
                return string.Empty;
            }

            List<CodeBlockParser.OutputSegment> blocks = CodeBlockParser.ExtractCodeBlocks(reply);
            if (blocks.Count > 0)
            {
                for (int i = 0; i < blocks.Count; i++)
                {
                    if (IsCSharpLanguage(blocks[i].Language) && AnyClassRegex.IsMatch(blocks[i].Content ?? string.Empty))
                    {
                        return blocks[i].Content;
                    }
                }

                for (int i = 0; i < blocks.Count; i++)
                {
                    if (AnyClassRegex.IsMatch(blocks[i].Content ?? string.Empty))
                    {
                        return blocks[i].Content;
                    }
                }

                for (int i = 0; i < blocks.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(blocks[i].Content))
                    {
                        return blocks[i].Content;
                    }
                }

                return string.Empty;
            }

            return AnyClassRegex.IsMatch(reply) ? reply : string.Empty;
        }

        private static bool IsCSharpLanguage(string language)
        {
            if (string.IsNullOrWhiteSpace(language))
            {
                return false;
            }

            string normalized = language.Trim().ToLowerInvariant();
            return normalized == "csharp" || normalized == "cs" || normalized == "c#";
        }

        /// <summary>统一换行（\r\n、\r → \n）并去掉首尾空白，避免首尾空行被计入行数。</summary>
        private static string NormalizeCode(string code)
        {
            if (string.IsNullOrEmpty(code))
            {
                return string.Empty;
            }

            return code.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        }

        /// <summary>优先取第一个 `public class`，没有则取第一个任意访问级别的 `class`；找不到返回空字符串。</summary>
        private static string ExtractClassName(string code)
        {
            Match publicMatch = PublicClassRegex.Match(code);
            if (publicMatch.Success)
            {
                return publicMatch.Groups[1].Value;
            }

            Match anyMatch = AnyClassRegex.Match(code);
            return anyMatch.Success ? anyMatch.Groups[1].Value : string.Empty;
        }

        /// <summary>
        /// W5-01 修正：检查大括号是否成对（忽略注释、普通 / 逐字字符串与字符字面量里的括号），
        /// 用于识别被截断或输出中断的代码（例如模型写到一半停住，类体缺少结尾的 `}`）。
        /// </summary>
        internal static bool HasBalancedBraces(string code)
        {
            if (string.IsNullOrEmpty(code))
            {
                return false;
            }

            int depth = 0;
            int i = 0;
            int length = code.Length;
            while (i < length)
            {
                char c = code[i];
                char next = i + 1 < length ? code[i + 1] : '\0';
                if (c == '/' && next == '/')
                {
                    i += 2;
                    while (i < length && code[i] != '\n')
                    {
                        i++;
                    }

                    continue;
                }

                if (c == '/' && next == '*')
                {
                    i += 2;
                    while (i + 1 < length && !(code[i] == '*' && code[i + 1] == '/'))
                    {
                        i++;
                    }

                    i = Math.Min(length, i + 2);
                    continue;
                }

                if (c == '$' && next == '@' && i + 2 < length && code[i + 2] == '"')
                {
                    i = SkipVerbatimString(code, i + 3);
                    continue;
                }

                if (c == '@' && next == '$' && i + 2 < length && code[i + 2] == '"')
                {
                    i = SkipVerbatimString(code, i + 3);
                    continue;
                }

                if (c == '@' && next == '"')
                {
                    i = SkipVerbatimString(code, i + 2);
                    continue;
                }

                if (c == '"')
                {
                    i = SkipRegularString(code, i + 1);
                    continue;
                }

                if (c == '\'')
                {
                    i = SkipCharLiteral(code, i + 1);
                    continue;
                }

                if (c == '{')
                {
                    depth++;
                }
                else if (c == '}')
                {
                    depth--;
                    if (depth < 0)
                    {
                        return false;
                    }
                }

                i++;
            }

            return depth == 0;
        }

        private static int SkipRegularString(string code, int index)
        {
            int i = index;
            while (i < code.Length)
            {
                char c = code[i];
                if (c == '\\')
                {
                    i += 2;
                    continue;
                }

                if (c == '"')
                {
                    return i + 1;
                }

                if (c == '\n')
                {
                    return i;
                }

                i++;
            }

            return code.Length;
        }

        private static int SkipVerbatimString(string code, int index)
        {
            int i = index;
            while (i < code.Length)
            {
                if (code[i] == '"')
                {
                    if (i + 1 < code.Length && code[i + 1] == '"')
                    {
                        i += 2;
                        continue;
                    }

                    return i + 1;
                }

                i++;
            }

            return code.Length;
        }

        private static int SkipCharLiteral(string code, int index)
        {
            int i = index;
            while (i < code.Length)
            {
                char c = code[i];
                if (c == '\\')
                {
                    i += 2;
                    continue;
                }

                if (c == '\'')
                {
                    return i + 1;
                }

                if (c == '\n')
                {
                    return i;
                }

                i++;
            }

            return code.Length;
        }

        private static int CountLines(string code)
        {
            if (string.IsNullOrEmpty(code))
            {
                return 0;
            }

            int lines = 1;
            for (int i = 0; i < code.Length; i++)
            {
                if (code[i] == '\n')
                {
                    lines++;
                }
            }

            return lines;
        }

        private static List<string> CollectPlaceholderHits(string code)
        {
            List<string> hits = new List<string>();
            AddHit(hits, "TODO", TodoRegex.Matches(code).Count);
            AddHit(hits, "NotImplementedException", NotImplementedRegex.Matches(code).Count);
            AddHit(hits, "省略占位", EllipsisCommentRegex.Matches(code).Count);
            AddHit(hits, "占位注释", PlaceholderCommentRegex.Matches(code).Count);
            return hits;
        }

        private static void AddHit(List<string> hits, string label, int count)
        {
            if (count > 0)
            {
                hits.Add(label + " ×" + count.ToString(CultureInfo.InvariantCulture));
            }
        }

        /// <summary>未通过检查项的简短描述（拼在输出区摘要与提示里）。</summary>
        private static string FormatFailedChecks(GeneratedScriptResult result)
        {
            List<string> failed = new List<string>();
            if (!result.HasUsing)
            {
                failed.Add("缺少 using 语句");
            }

            if (!result.HasUnityEngineUsing)
            {
                failed.Add("缺少 using UnityEngine;");
            }

            if (!result.HasUnityEditorUsing)
            {
                failed.Add("缺少 using UnityEditor;");
            }

            if (!result.HasMenuItem)
            {
                failed.Add("未找到 [MenuItem] 菜单入口");
            }

            if (result.HasPlaceholder)
            {
                failed.Add("发现占位符：" + string.Join("、", result.PlaceholderHits));
            }

            return string.Join("；", failed.ToArray());
        }
    }
}
