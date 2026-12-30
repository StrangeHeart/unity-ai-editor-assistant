using System;
using System.Collections.Generic;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W5-03：一个工具参数的 JSON Schema 定义（name / type / description / required / enum / items）。
    ///
    /// 设计取舍：
    /// - 参数只建模 OpenAI / DeepSeek function calling 常用的 JSON Schema 子集（string / number / array + enum + items），
    ///   够 4 个编辑器工具使用，也避免引入第三方 JSON 库；
    /// - 用工厂方法（<see cref="String"/> / <see cref="EnumString"/> / <see cref="NumberArray"/>）构造，
    ///   让 <see cref="EditorToolDefinitions"/> 里的工具定义读起来像一张表，少写样板代码。
    /// </summary>
    public sealed class ToolParameter
    {
        /// <summary>参数名（与工具参数对象里的键名一致，例如 keyword / prefix）。</summary>
        public string Name { get; }

        /// <summary>JSON Schema 的 type：string / number / boolean / array / object。</summary>
        public string Type { get; }

        /// <summary>给模型看的参数说明（写得越清楚，模型填的参数越准）。</summary>
        public string Description { get; }

        /// <summary>是否必填（进入 parameters.required 列表）。</summary>
        public bool Required { get; }

        /// <summary>可选枚举值（如 set_property 的 property 只允许列出的属性名）；无枚举时为 null。</summary>
        public string[] EnumValues { get; }

        /// <summary>数组元素的类型（如 position 的 items.type = number）；非数组为 null。</summary>
        public string ItemType { get; }

        /// <summary>数组最少元素个数（0 表示不限制）。</summary>
        public int MinItems { get; }

        /// <summary>数组最多元素个数（0 表示不限制）。</summary>
        public int MaxItems { get; }

        public ToolParameter(
            string name,
            string type,
            string description,
            bool required = true,
            string[] enumValues = null,
            string itemType = null,
            int minItems = 0,
            int maxItems = 0)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("参数名不能为空。", nameof(name));
            }

            if (string.IsNullOrWhiteSpace(type))
            {
                throw new ArgumentException("参数类型不能为空。", nameof(type));
            }

            if (string.IsNullOrWhiteSpace(description))
            {
                throw new ArgumentException("参数说明不能为空。", nameof(description));
            }

            Name = name.Trim();
            Type = type.Trim();
            Description = description.Trim();
            Required = required;
            EnumValues = enumValues ?? Array.Empty<string>();
            ItemType = itemType ?? string.Empty;
            MinItems = minItems;
            MaxItems = maxItems;
        }

        /// <summary>构造必填 / 可选字符串参数。</summary>
        public static ToolParameter String(string name, string description, bool required = true)
        {
            return new ToolParameter(name, "string", description, required);
        }

        /// <summary>构造带枚举限制的字符串参数（模型只能从给定值里选）。</summary>
        public static ToolParameter EnumString(string name, string description, string[] values, bool required = true)
        {
            if (values == null || values.Length == 0)
            {
                throw new ArgumentException("枚举参数至少需要一个取值。", nameof(values));
            }

            return new ToolParameter(name, "string", description, required, enumValues: values);
        }

        /// <summary>构造固定长度的数字数组参数（例如世界坐标 [x, y, z]）。</summary>
        public static ToolParameter NumberArray(string name, string description, int itemCount, bool required = true)
        {
            if (itemCount <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(itemCount), "数组长度必须大于 0。");
            }

            return new ToolParameter(
                name,
                "array",
                description,
                required,
                itemType: "number",
                minItems: itemCount,
                maxItems: itemCount);
        }
    }

    /// <summary>
    /// W5-03：一个可供模型调用的编辑器工具定义（OpenAI / DeepSeek function calling 的 function 部分）。
    /// 只描述「工具名 + 说明 + 参数 Schema」，**不包含任何执行逻辑**——执行器在 W5-04 实现。
    /// </summary>
    public sealed class EditorToolDefinition
    {
        private readonly ToolParameter[] _parameters;

        /// <summary>工具名（snake_case，与 function.name 一致，例如 rename_objects）。</summary>
        public string Name { get; }

        /// <summary>工具用途说明（给模型看，决定它选哪个工具、怎么填参数）。</summary>
        public string Description { get; }

        /// <summary>参数列表（顺序即 Schema properties 的输出顺序）。</summary>
        public IReadOnlyList<ToolParameter> Parameters => _parameters;

        public EditorToolDefinition(string name, string description, params ToolParameter[] parameters)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("工具名不能为空。", nameof(name));
            }

            if (string.IsNullOrWhiteSpace(description))
            {
                throw new ArgumentException("工具说明不能为空。", nameof(description));
            }

            Name = name.Trim();
            Description = description.Trim();
            _parameters = parameters ?? Array.Empty<ToolParameter>();

            // 参数名不能重复，否则生成的 JSON Schema properties 会出现同名键。
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < _parameters.Length; i++)
            {
                ToolParameter parameter = _parameters[i];
                if (parameter == null)
                {
                    throw new ArgumentException($"工具 {Name} 的第 {i + 1} 个参数为 null。", nameof(parameters));
                }

                if (!seen.Add(parameter.Name))
                {
                    throw new ArgumentException($"工具 {Name} 存在重复参数名：{parameter.Name}。", nameof(parameters));
                }
            }
        }

        /// <summary>按参数名查找参数（找不到返回 null；区分大小写）。</summary>
        public ToolParameter FindParameter(string name)
        {
            for (int i = 0; i < _parameters.Length; i++)
            {
                if (string.Equals(_parameters[i].Name, name, StringComparison.Ordinal))
                {
                    return _parameters[i];
                }
            }

            return null;
        }

        /// <summary>返回所有必填参数名（按定义顺序），用于生成 JSON Schema 的 required 数组。</summary>
        public string[] GetRequiredParameterNames()
        {
            List<string> required = new List<string>();
            for (int i = 0; i < _parameters.Length; i++)
            {
                if (_parameters[i].Required)
                {
                    required.Add(_parameters[i].Name);
                }
            }

            return required.ToArray();
        }
    }
}
