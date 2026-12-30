using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W5-04：工具调用参数（function.arguments 里的 JSON 对象字符串）的轻量解析器。
    ///
    /// 为什么手写而不直接用 JsonUtility：
    /// - JsonUtility 只能反序列化到固定 DTO，而 4 个工具的参数各不相同、还可能出现模型多给 / 少给 / 类型不对的情况，
    ///   需要按工具逐个做「缺参数 / 类型不对 / 枚举值非法」的中文报错；
    /// - 手写解析是纯 System.* 实现，可以离线单测（JsonUtility 只能在 Unity 运行时里调用）。
    ///
    /// 支持完整的 JSON 值子集（对象 / 数组 / 字符串含转义 / 数字 / 布尔 / null），
    /// 对模型常见的「类型漂移」做宽松转换：value 传了布尔或数字也能转成字符串，position 里的数字写成字符串也接受。
    /// </summary>
    public sealed class ToolArguments
    {
        private readonly Dictionary<string, object> _values;

        private ToolArguments(Dictionary<string, object> values)
        {
            _values = values;
        }

        /// <summary>
        /// 解析 arguments JSON 字符串；失败时 <paramref name="error"/> 给出中文原因（可直接展示在窗口 / 回传给模型）。
        /// 空字符串不当作合法对象，提示模型参数为空。
        /// </summary>
        public static bool TryParse(string json, out ToolArguments arguments, out string error)
        {
            arguments = null;
            error = null;

            if (string.IsNullOrWhiteSpace(json))
            {
                error = "参数为空（应为 JSON 对象，例如 {\"keyword\":\"Cube\",\"prefix\":\"Prop_\"}）。";
                return false;
            }

            string trimmed = json.Trim();
            if (trimmed[0] != '{')
            {
                error = "参数应为 JSON 对象（以 { 开头）。";
                return false;
            }

            try
            {
                int index = 0;
                object parsed = ParseValue(trimmed, ref index);
                SkipWhitespace(trimmed, ref index);
                if (index != trimmed.Length)
                {
                    error = $"参数 JSON 末尾有多余内容（第 {index + 1} 个字符起）。";
                    return false;
                }

                Dictionary<string, object> values = parsed as Dictionary<string, object>;
                if (values == null)
                {
                    error = "参数应为 JSON 对象。";
                    return false;
                }

                arguments = new ToolArguments(values);
                return true;
            }
            catch (FormatException ex)
            {
                error = "参数不是合法 JSON：" + ex.Message;
                return false;
            }
        }

        /// <summary>是否包含指定参数（值为 null 也算包含）。</summary>
        public bool Contains(string key)
        {
            return key != null && _values.ContainsKey(key);
        }

        /// <summary>
        /// 读取标量参数并转成字符串：字符串原样；布尔转 "true" / "false"；数字转十进制文本（整数不带小数点）；
        /// 对象 / 数组不接受。缺参数、值为 null 时给出明确中文原因。
        /// </summary>
        public bool TryGetScalarString(string key, out string value, out string error)
        {
            value = null;
            error = null;

            if (!_values.TryGetValue(key, out object raw))
            {
                error = $"缺少必填参数：{key}。";
                return false;
            }

            if (raw == null)
            {
                error = $"参数 {key} 不能为空。";
                return false;
            }

            if (raw is string text)
            {
                value = text;
                return true;
            }

            if (raw is bool flag)
            {
                value = flag ? "true" : "false";
                return true;
            }

            if (raw is double number)
            {
                value = FormatNumber(number);
                return true;
            }

            error = $"参数 {key} 应为字符串（收到 {DescribeJsonType(raw)}）。";
            return false;
        }

        /// <summary>
        /// 读取固定长度的数字数组（例如 position 的 [x, y, z]）。元素是数字或可解析为数字的字符串都接受；
        /// 长度不符 / 元素不是数字 / 非数组时给出中文原因。
        /// </summary>
        public bool TryGetNumberArray(string key, int expectedCount, out float[] values, out string error)
        {
            values = null;
            error = null;

            if (!_values.TryGetValue(key, out object raw))
            {
                error = $"缺少必填参数：{key}。";
                return false;
            }

            if (raw == null)
            {
                error = $"参数 {key} 不能为空。";
                return false;
            }

            List<object> list = raw as List<object>;
            if (list == null)
            {
                error = $"参数 {key} 应为 {expectedCount} 个数字的数组（例如 [0, 1, 0]，收到 {DescribeJsonType(raw)}）。";
                return false;
            }

            if (list.Count != expectedCount)
            {
                error = $"参数 {key} 应为 {expectedCount} 个数字的数组（实际 {list.Count} 个）。";
                return false;
            }

            float[] result = new float[expectedCount];
            for (int i = 0; i < expectedCount; i++)
            {
                if (!TryConvertToNumber(list[i], out double number))
                {
                    error = $"参数 {key} 的第 {i + 1} 个元素不是数字。";
                    return false;
                }

                result[i] = (float)number;
            }

            values = result;
            return true;
        }

        /// <summary>数字转十进制文本：整数不带小数点（2 而不是 2.0），小数保留原值（1.5）。</summary>
        internal static string FormatNumber(double number)
        {
            if (double.IsNaN(number) || double.IsInfinity(number))
            {
                return number.ToString(CultureInfo.InvariantCulture);
            }

            if (Math.Abs(number - Math.Floor(number)) < 1e-9 && Math.Abs(number) < 1e15)
            {
                return ((long)Math.Round(number)).ToString(CultureInfo.InvariantCulture);
            }

            return number.ToString("R", CultureInfo.InvariantCulture);
        }

        private static bool TryConvertToNumber(object raw, out double number)
        {
            number = 0;
            if (raw is double d)
            {
                if (double.IsNaN(d) || double.IsInfinity(d))
                {
                    return false;
                }

                number = d;
                return true;
            }

            if (raw is string text)
            {
                return double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out number)
                       && !double.IsNaN(number)
                       && !double.IsInfinity(number);
            }

            return false;
        }

        private static string DescribeJsonType(object raw)
        {
            if (raw is string)
            {
                return "字符串";
            }

            if (raw is double)
            {
                return "数字";
            }

            if (raw is bool)
            {
                return "布尔值";
            }

            if (raw is List<object>)
            {
                return "数组";
            }

            if (raw is Dictionary<string, object>)
            {
                return "对象";
            }

            return "未知类型";
        }

        // ---------- 以下为最小 JSON 解析器（递归下降） ----------

        private static void SkipWhitespace(string json, ref int index)
        {
            while (index < json.Length && char.IsWhiteSpace(json[index]))
            {
                index++;
            }
        }

        private static object ParseValue(string json, ref int index)
        {
            SkipWhitespace(json, ref index);
            if (index >= json.Length)
            {
                throw new FormatException("内容意外结束。");
            }

            char c = json[index];
            switch (c)
            {
                case '{':
                    return ParseObject(json, ref index);
                case '[':
                    return ParseArray(json, ref index);
                case '"':
                    return ParseString(json, ref index);
                case 't':
                    ParseLiteral(json, ref index, "true");
                    return true;
                case 'f':
                    ParseLiteral(json, ref index, "false");
                    return false;
                case 'n':
                    ParseLiteral(json, ref index, "null");
                    return null;
                default:
                    if (c == '-' || (c >= '0' && c <= '9'))
                    {
                        return ParseNumber(json, ref index);
                    }

                    throw new FormatException($"第 {index + 1} 个字符处出现无法识别的内容「{c}」。");
            }
        }

        private static Dictionary<string, object> ParseObject(string json, ref int index)
        {
            Dictionary<string, object> values = new Dictionary<string, object>(StringComparer.Ordinal);
            index++; // 跳过 '{'
            SkipWhitespace(json, ref index);
            if (index < json.Length && json[index] == '}')
            {
                index++;
                return values;
            }

            while (true)
            {
                SkipWhitespace(json, ref index);
                if (index >= json.Length)
                {
                    throw new FormatException("对象缺少结束的 }。");
                }

                if (json[index] != '"')
                {
                    throw new FormatException($"第 {index + 1} 个字符处应为参数名（用双引号包裹）。");
                }

                string key = ParseString(json, ref index);
                SkipWhitespace(json, ref index);
                if (index >= json.Length || json[index] != ':')
                {
                    throw new FormatException($"参数 {key} 后面缺少冒号。");
                }

                index++;
                object value = ParseValue(json, ref index);
                values[key] = value;

                SkipWhitespace(json, ref index);
                if (index >= json.Length)
                {
                    throw new FormatException("对象缺少结束的 }。");
                }

                char next = json[index];
                if (next == ',')
                {
                    index++;
                    continue;
                }

                if (next == '}')
                {
                    index++;
                    return values;
                }

                throw new FormatException($"第 {index + 1} 个字符处应为逗号或 }}。");
            }
        }

        private static List<object> ParseArray(string json, ref int index)
        {
            List<object> items = new List<object>();
            index++; // 跳过 '['
            SkipWhitespace(json, ref index);
            if (index < json.Length && json[index] == ']')
            {
                index++;
                return items;
            }

            while (true)
            {
                items.Add(ParseValue(json, ref index));
                SkipWhitespace(json, ref index);
                if (index >= json.Length)
                {
                    throw new FormatException("数组缺少结束的 ]。");
                }

                char next = json[index];
                if (next == ',')
                {
                    index++;
                    continue;
                }

                if (next == ']')
                {
                    index++;
                    return items;
                }

                throw new FormatException($"第 {index + 1} 个字符处应为逗号或 ]。");
            }
        }

        private static string ParseString(string json, ref int index)
        {
            StringBuilder builder = new StringBuilder();
            index++; // 跳过开头 '"'
            while (index < json.Length)
            {
                char c = json[index];
                if (c == '"')
                {
                    index++;
                    return builder.ToString();
                }

                if (c == '\\')
                {
                    index++;
                    if (index >= json.Length)
                    {
                        throw new FormatException("字符串里的转义不完整。");
                    }

                    char escaped = json[index++];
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
                            if (index + 4 > json.Length)
                            {
                                throw new FormatException("\\u 转义缺少 4 位十六进制数。");
                            }

                            string hex = json.Substring(index, 4);
                            if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                            {
                                throw new FormatException($"\\u 转义不是合法的十六进制数：{hex}。");
                            }

                            builder.Append((char)code);
                            index += 4;
                            break;
                        default:
                            throw new FormatException($"不支持的转义字符 \\{escaped}。");
                    }

                    continue;
                }

                if (c < 0x20)
                {
                    throw new FormatException("字符串里包含未转义的控制字符。");
                }

                builder.Append(c);
                index++;
            }

            throw new FormatException("字符串缺少结束的双引号。");
        }

        private static double ParseNumber(string json, ref int index)
        {
            int start = index;
            if (json[index] == '-')
            {
                index++;
            }

            int digitsStart = index;
            while (index < json.Length && json[index] >= '0' && json[index] <= '9')
            {
                index++;
            }

            if (index == digitsStart)
            {
                throw new FormatException($"第 {start + 1} 个字符处的数字不完整。");
            }

            if (index < json.Length && json[index] == '.')
            {
                index++;
                int fractionStart = index;
                while (index < json.Length && json[index] >= '0' && json[index] <= '9')
                {
                    index++;
                }

                if (index == fractionStart)
                {
                    throw new FormatException($"第 {start + 1} 个字符处的数字缺少小数部分。");
                }
            }

            if (index < json.Length && (json[index] == 'e' || json[index] == 'E'))
            {
                index++;
                if (index < json.Length && (json[index] == '+' || json[index] == '-'))
                {
                    index++;
                }

                int exponentStart = index;
                while (index < json.Length && json[index] >= '0' && json[index] <= '9')
                {
                    index++;
                }

                if (index == exponentStart)
                {
                    throw new FormatException($"第 {start + 1} 个字符处的数字缺少指数部分。");
                }
            }

            string text = json.Substring(start, index - start);
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
            {
                throw new FormatException($"无法解析数字：{text}。");
            }

            return value;
        }

        private static void ParseLiteral(string json, ref int index, string literal)
        {
            if (index + literal.Length > json.Length
                || string.CompareOrdinal(json, index, literal, 0, literal.Length) != 0)
            {
                throw new FormatException($"第 {index + 1} 个字符处应为 {literal}。");
            }

            index += literal.Length;
        }
    }
}
