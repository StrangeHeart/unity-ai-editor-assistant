using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W4-02：审查结果解析器——把模型回复解析成 <see cref="CodeReviewResult"/>。
    ///
    /// 为什么不用 JsonUtility 直接解析数组：
    /// - JsonUtility 不支持顶层数组（会抛 ArgumentException），必须再包一层 {"items":[...]} 的壳；
    /// - 类型不匹配（例如 line 被写成字符串）时行为不直观，且无法做「逐条字段校验 / 跳过非法条目」；
    /// - 这里需要离线可测的纯逻辑（不依赖 Unity 运行时 ECall），所以实现了一个只覆盖 JSON 子集的小解析器：
    ///   支持字符串（含 \\" \\\\ \\/ \\b \\f \\n \\r \\t \\uXXXX 转义）、数字、对象、数组、true / false / null，
    ///   容忍对象 / 数组末尾多余的逗号，未知字段与嵌套值会被跳过。
    ///
    /// 容错策略（验收要求「解析成功 / 失败降级纯文本」）：
    /// 1. 模型若把 JSON 包在 ``` 围栏里、或在前后加了说明文字，先剥围栏并匹配出第一个完整的 JSON 数组再解析；
    /// 2. 数组里逐条校验：line 为正整数、severity / issue / suggestion 为非空字符串，不合格的条目丢弃并计入
    ///    <see cref="CodeReviewResult.InvalidItemCount"/>；若数组非空但全部不合格，整体降级为纯文本；
    /// 3. 模型返回 [] 视为解析成功、0 条问题（「没有发现问题」是合法结论，不等于解析失败）；
    /// 4. 找不到数组 / 数组未闭合 / JSON 语法错误 / 回复为空 → 返回降级结果（保留原始回复 + 中文原因）。
    /// </summary>
    public static class ReviewResultParser
    {
        private const string RequiredFieldsText = "line / severity / issue / suggestion";

        /// <summary>
        /// 解析模型回复。
        /// </summary>
        /// <param name="reply">模型原始回复（可含 ``` 围栏或前后说明文字）。</param>
        /// <param name="maxLine">
        /// 脚本总行数（可选）：> 0 时，line 超出 1..maxLine 的条目仍会保留（模型可能数错行，供人工核对），
        /// 但计入 <see cref="CodeReviewResult.LineOutOfRangeCount"/> 并在日志提示；传 0 表示不校验范围。
        /// </param>
        public static CodeReviewResult Parse(string reply, int maxLine = 0)
        {
            string raw = reply ?? string.Empty;
            if (string.IsNullOrWhiteSpace(raw))
            {
                return CodeReviewResult.Fallback(raw, "回复为空");
            }

            if (!TryExtractJsonArrayText(raw, out string arrayText, out string extractError))
            {
                return CodeReviewResult.Fallback(raw, extractError);
            }

            List<ReviewIssue> issues = new List<ReviewIssue>();
            int invalidCount = 0;
            int parsedItemCount = 0;
            int outOfRangeCount = 0;
            int effectiveMaxLine = maxLine > 0 ? maxLine : 0;

            try
            {
                JsonCursor cursor = new JsonCursor(arrayText);
                cursor.Expect('[');
                cursor.SkipWhitespace();

                if (!cursor.TryConsume(']'))
                {
                    while (true)
                    {
                        cursor.SkipWhitespace();
                        if (cursor.IsAtEnd)
                        {
                            throw new FormatException("JSON 数组未闭合（可能回复被截断）");
                        }

                        parsedItemCount++;
                        if (cursor.TryReadIssue(out ReviewIssue issue))
                        {
                            if (effectiveMaxLine > 0 && issue.Line > effectiveMaxLine)
                            {
                                outOfRangeCount++;
                            }

                            issues.Add(issue);
                        }
                        else
                        {
                            invalidCount++;
                        }

                        cursor.SkipWhitespace();
                        if (cursor.TryConsume(','))
                        {
                            cursor.SkipWhitespace();
                            if (cursor.TryConsume(']'))
                            {
                                break; // 容忍末尾多余逗号：[{...},]
                            }

                            continue;
                        }

                        cursor.Expect(']');
                        break;
                    }
                }

                cursor.SkipWhitespace();
                if (!cursor.IsAtEnd)
                {
                    throw new FormatException("JSON 数组结束后存在多余内容");
                }
            }
            catch (FormatException ex)
            {
                return CodeReviewResult.Fallback(raw, "JSON 解析失败：" + ex.Message);
            }

            if (parsedItemCount > 0 && issues.Count == 0 && invalidCount > 0)
            {
                // 是合法 JSON 数组，但没有一条满足字段要求：按「字段不全」降级，避免显示成「0 条问题」误导用户。
                return CodeReviewResult.Fallback(raw, "JSON 数组中没有字段齐全的问题条目（需要 " + RequiredFieldsText + "）");
            }

            return CodeReviewResult.Success(issues, raw, invalidCount, outOfRangeCount, effectiveMaxLine);
        }

        /// <summary>
        /// 从回复中提取第一个完整的 JSON 数组文本（纯字符串操作，不解析内容）：
        /// - 若回复含 ``` 围栏且围栏内有 `[`，优先取围栏内容（忽略围栏前的说明文字）；
        /// - 从第一个 `[` 起按括号配对找到对应的 `]`（字符串内的括号不计），容忍数组前后的解释文字；
        /// 找不到返回 false，error 给出中文原因。
        /// </summary>
        public static bool TryExtractJsonArrayText(string reply, out string arrayText, out string error)
        {
            arrayText = null;
            error = null;
            if (string.IsNullOrWhiteSpace(reply))
            {
                error = "回复为空";
                return false;
            }

            string candidate = reply.Trim();
            string fenceBody = ExtractFirstCodeFenceBody(candidate);
            if (fenceBody != null && fenceBody.IndexOf('[') >= 0)
            {
                candidate = fenceBody;
            }

            int start = candidate.IndexOf('[');
            if (start < 0)
            {
                error = "未找到 JSON 数组（应以 [ 开头）";
                return false;
            }

            int end = FindMatchingBracket(candidate, start);
            if (end < 0)
            {
                error = "JSON 数组未闭合（可能回复被截断）";
                return false;
            }

            arrayText = candidate.Substring(start, end - start + 1);
            return true;
        }

        /// <summary>提取第一个 Markdown 代码围栏（``` 开头到下一个 ``` 之间）的正文；没有围栏返回 null。</summary>
        private static string ExtractFirstCodeFenceBody(string text)
        {
            int open = text.IndexOf("```", StringComparison.Ordinal);
            if (open < 0)
            {
                return null;
            }

            int bodyStart = text.IndexOf('\n', open);
            if (bodyStart < 0)
            {
                return null;
            }

            bodyStart++;
            int close = text.IndexOf("```", bodyStart, StringComparison.Ordinal);
            if (close < 0)
            {
                // 围栏未闭合（可能回复被截断）：把剩余内容当正文尝试解析，失败会走降级。
                return text.Substring(bodyStart).Trim();
            }

            return text.Substring(bodyStart, close - bodyStart).Trim();
        }

        /// <summary>从 openIndex 处的 `[` 开始按深度配对找对应的 `]`（跳过字符串字面量与其转义）；找不到返回 -1。</summary>
        private static int FindMatchingBracket(string text, int openIndex)
        {
            int depth = 0;
            bool inString = false;
            bool escaping = false;
            for (int i = openIndex; i < text.Length; i++)
            {
                char c = text[i];
                if (inString)
                {
                    if (escaping)
                    {
                        escaping = false;
                    }
                    else if (c == '\\')
                    {
                        escaping = true;
                    }
                    else if (c == '"')
                    {
                        inString = false;
                    }

                    continue;
                }

                if (c == '"')
                {
                    inString = true;
                }
                else if (c == '[')
                {
                    depth++;
                }
                else if (c == ']')
                {
                    depth--;
                    if (depth == 0)
                    {
                        return i;
                    }
                }
            }

            return -1;
        }

        /// <summary>
        /// 面向审查 Schema 的最小 JSON 游标：只读解析数组元素对象，未知 / 嵌套字段用 SkipValue 跳过。
        /// 所有语法错误抛 <see cref="FormatException"/>（Parse 捕获后转降级）。
        /// </summary>
        private sealed class JsonCursor
        {
            private readonly string _text;
            private int _position;

            public JsonCursor(string text)
            {
                _text = text ?? string.Empty;
                _position = 0;
            }

            public bool IsAtEnd
            {
                get { return _position >= _text.Length; }
            }

            public void SkipWhitespace()
            {
                while (_position < _text.Length)
                {
                    char c = _text[_position];
                    if (c == ' ' || c == '\t' || c == '\n' || c == '\r')
                    {
                        _position++;
                    }
                    else
                    {
                        break;
                    }
                }
            }

            public bool TryPeek(char expected)
            {
                SkipWhitespace();
                return _position < _text.Length && _text[_position] == expected;
            }

            public bool TryConsume(char expected)
            {
                if (_position < _text.Length && _text[_position] == expected)
                {
                    _position++;
                    return true;
                }

                return false;
            }

            public void Expect(char expected)
            {
                SkipWhitespace();
                if (_position >= _text.Length)
                {
                    throw new FormatException("JSON 提前结束，缺少 '" + expected + "'");
                }

                if (_text[_position] != expected)
                {
                    throw new FormatException("位置 " + _position + " 处期望 '" + expected + "'，实际为 '" + _text[_position] + "'");
                }

                _position++;
            }

            /// <summary>
            /// 读取数组中的一个元素：仅当它是对象且四个字段齐全时为有效问题，否则跳过该值并返回 false。
            /// </summary>
            public bool TryReadIssue(out ReviewIssue issue)
            {
                issue = null;
                SkipWhitespace();
                if (!TryPeek('{'))
                {
                    SkipValue(); // 非对象元素（数字 / 字符串 / 数组 / null 等）计为字段不全
                    return false;
                }

                Expect('{');
                SkipWhitespace();

                bool hasLine = false;
                int line = 0;
                string severity = null;
                string issueText = null;
                string suggestion = null;

                if (!TryConsume('}'))
                {
                    while (true)
                    {
                        SkipWhitespace();
                        string key = ReadString();
                        SkipWhitespace();
                        Expect(':');
                        SkipWhitespace();

                        switch (key)
                        {
                            case ReviewPrompt.FieldLine:
                                hasLine = TryReadLineNumber(out int parsedLine);
                                if (hasLine)
                                {
                                    line = parsedLine;
                                }

                                break;
                            case ReviewPrompt.FieldSeverity:
                                severity = TryReadStringOrNull();
                                break;
                            case ReviewPrompt.FieldIssue:
                                issueText = TryReadStringOrNull();
                                break;
                            case ReviewPrompt.FieldSuggestion:
                                suggestion = TryReadStringOrNull();
                                break;
                            default:
                                SkipValue();
                                break;
                        }

                        SkipWhitespace();
                        if (TryConsume(','))
                        {
                            SkipWhitespace();
                            if (TryConsume('}'))
                            {
                                break; // 容忍对象末尾多余逗号
                            }

                            continue;
                        }

                        Expect('}');
                        break;
                    }
                }

                if (!hasLine || line <= 0
                    || string.IsNullOrWhiteSpace(severity)
                    || string.IsNullOrWhiteSpace(issueText)
                    || string.IsNullOrWhiteSpace(suggestion))
                {
                    return false;
                }

                string normalizedSeverity = ReviewSeverity.Normalize(severity);
                if (normalizedSeverity.Length == 0)
                {
                    return false;
                }

                issue = new ReviewIssue(line, normalizedSeverity, issueText.Trim(), suggestion.Trim());
                return true;
            }

            /// <summary>读取行号：接受 JSON 整数（如 19）、整数形式的数字（19.0 / 1.9e1）或数字字符串（"19"）；其余类型跳过并返回 false。</summary>
            private bool TryReadLineNumber(out int line)
            {
                line = 0;
                SkipWhitespace();
                if (IsAtEnd)
                {
                    throw new FormatException("JSON 提前结束");
                }

                char c = _text[_position];
                if (c == '"')
                {
                    string text = ReadString().Trim();
                    if (!long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsedFromString))
                    {
                        return false;
                    }

                    if (parsedFromString < int.MinValue || parsedFromString > int.MaxValue)
                    {
                        return false;
                    }

                    line = (int)parsedFromString;
                    return true;
                }

                if (c != '-' && !IsDigit(c))
                {
                    SkipValue();
                    return false;
                }

                string token = ReadNumberToken();
                if (long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out long integerValue))
                {
                    if (integerValue < int.MinValue || integerValue > int.MaxValue)
                    {
                        return false;
                    }

                    line = (int)integerValue;
                    return true;
                }

                // 容忍 19.0 / 1.9e1 这类值为整数的浮点写法；带小数部分（19.5）判为非法行号。
                if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double doubleValue)
                    && !double.IsNaN(doubleValue)
                    && !double.IsInfinity(doubleValue)
                    && Math.Abs(doubleValue - Math.Round(doubleValue)) < 1e-9
                    && doubleValue >= int.MinValue
                    && doubleValue <= int.MaxValue)
                {
                    line = (int)Math.Round(doubleValue);
                    return true;
                }

                return false;
            }

            /// <summary>当前位置是字符串则读取并返回，否则跳过一个 JSON 值并返回 null（字段类型不对按缺失处理）。</summary>
            private string TryReadStringOrNull()
            {
                SkipWhitespace();
                if (_position < _text.Length && _text[_position] == '"')
                {
                    return ReadString();
                }

                SkipValue();
                return null;
            }

            /// <summary>读取 JSON 字符串（当前位置必须是双引号），支持标准转义与 \uXXXX。</summary>
            private string ReadString()
            {
                if (_position >= _text.Length || _text[_position] != '"')
                {
                    throw new FormatException("需要字符串（缺少双引号）");
                }

                _position++;
                StringBuilder builder = new StringBuilder();
                while (_position < _text.Length)
                {
                    char c = _text[_position++];
                    if (c == '"')
                    {
                        return builder.ToString();
                    }

                    if (c != '\\')
                    {
                        builder.Append(c);
                        continue;
                    }

                    if (_position >= _text.Length)
                    {
                        throw new FormatException("字符串中的转义序列未闭合");
                    }

                    char escaped = _text[_position++];
                    switch (escaped)
                    {
                        case '"':
                            builder.Append('"');
                            break;
                        case '\\':
                            builder.Append('\\');
                            break;
                        case '/':
                            builder.Append('/');
                            break;
                        case 'b':
                            builder.Append('\b');
                            break;
                        case 'f':
                            builder.Append('\f');
                            break;
                        case 'n':
                            builder.Append('\n');
                            break;
                        case 'r':
                            builder.Append('\r');
                            break;
                        case 't':
                            builder.Append('\t');
                            break;
                        case 'u':
                            if (_position + 4 > _text.Length)
                            {
                                throw new FormatException("\\u 转义需要 4 位十六进制数");
                            }

                            string hex = _text.Substring(_position, 4);
                            if (!ushort.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort code))
                            {
                                throw new FormatException("\\u 转义不是合法的十六进制数：" + hex);
                            }

                            builder.Append((char)code);
                            _position += 4;
                            break;
                        default:
                            throw new FormatException("不支持的转义字符：\\" + escaped);
                    }
                }

                throw new FormatException("字符串未闭合");
            }

            /// <summary>跳过一个任意 JSON 值（对象 / 数组递归跳过），用于未知字段与非法类型的字段。</summary>
            private void SkipValue()
            {
                SkipWhitespace();
                if (IsAtEnd)
                {
                    throw new FormatException("JSON 提前结束");
                }

                char c = _text[_position];
                if (c == '"')
                {
                    ReadString();
                    return;
                }

                if (c == '{')
                {
                    SkipObject();
                    return;
                }

                if (c == '[')
                {
                    SkipArray();
                    return;
                }

                if (c == 't')
                {
                    ExpectLiteral("true");
                    return;
                }

                if (c == 'f')
                {
                    ExpectLiteral("false");
                    return;
                }

                if (c == 'n')
                {
                    ExpectLiteral("null");
                    return;
                }

                if (c == '-' || IsDigit(c))
                {
                    ReadNumberToken();
                    return;
                }

                throw new FormatException("位置 " + _position + " 处出现非法字符 '" + c + "'");
            }

            private void SkipObject()
            {
                Expect('{');
                SkipWhitespace();
                if (TryConsume('}'))
                {
                    return;
                }

                while (true)
                {
                    SkipWhitespace();
                    ReadString();
                    SkipWhitespace();
                    Expect(':');
                    SkipWhitespace();
                    SkipValue();
                    SkipWhitespace();
                    if (TryConsume(','))
                    {
                        SkipWhitespace();
                        if (TryConsume('}'))
                        {
                            return;
                        }

                        continue;
                    }

                    Expect('}');
                    return;
                }
            }

            private void SkipArray()
            {
                Expect('[');
                SkipWhitespace();
                if (TryConsume(']'))
                {
                    return;
                }

                while (true)
                {
                    SkipWhitespace();
                    SkipValue();
                    SkipWhitespace();
                    if (TryConsume(','))
                    {
                        SkipWhitespace();
                        if (TryConsume(']'))
                        {
                            return;
                        }

                        continue;
                    }

                    Expect(']');
                    return;
                }
            }

            private void ExpectLiteral(string literal)
            {
                if (_position + literal.Length > _text.Length
                    || string.CompareOrdinal(_text, _position, literal, 0, literal.Length) != 0)
                {
                    throw new FormatException("位置 " + _position + " 处出现非法字面量");
                }

                _position += literal.Length;
            }

            /// <summary>读取一个数字字面量（-、整数、小数、指数），返回原始文本；调用方再决定是否解析。</summary>
            private string ReadNumberToken()
            {
                int start = _position;
                if (_position < _text.Length && _text[_position] == '-')
                {
                    _position++;
                }

                int digitsStart = _position;
                while (_position < _text.Length && IsDigit(_text[_position]))
                {
                    _position++;
                }

                if (_position == digitsStart)
                {
                    throw new FormatException("位置 " + start + " 处的数字格式不合法");
                }

                if (_position < _text.Length && _text[_position] == '.')
                {
                    _position++;
                    int fractionStart = _position;
                    while (_position < _text.Length && IsDigit(_text[_position]))
                    {
                        _position++;
                    }

                    if (_position == fractionStart)
                    {
                        throw new FormatException("位置 " + start + " 处的小数格式不合法");
                    }
                }

                if (_position < _text.Length && (_text[_position] == 'e' || _text[_position] == 'E'))
                {
                    _position++;
                    if (_position < _text.Length && (_text[_position] == '+' || _text[_position] == '-'))
                    {
                        _position++;
                    }

                    int exponentStart = _position;
                    while (_position < _text.Length && IsDigit(_text[_position]))
                    {
                        _position++;
                    }

                    if (_position == exponentStart)
                    {
                        throw new FormatException("位置 " + start + " 处的指数格式不合法");
                    }
                }

                return _text.Substring(start, _position - start);
            }

            private static bool IsDigit(char c)
            {
                return c >= '0' && c <= '9';
            }
        }
    }
}
