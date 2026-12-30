using System;
using System.Text;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W5-03：4 个编辑器工具的 Function Calling Schema（唯一数据源）。
    ///
    /// 工具集（与第 5 周计划一致，参数名固定，W5-04 的 ToolExecutor 会按同一套参数名解析）：
    /// - <see cref="CreateObject"/>：create_object(prefabName, name, position) —— 在场景里创建一个新物体；
    /// - <see cref="RenameObjects"/>：rename_objects(keyword, prefix) —— 给名称包含 keyword 的物体批量加前缀；
    /// - <see cref="SetProperty"/>：set_property(name, property, value) —— 修改指定物体的一个属性；
    /// - <see cref="AddComponent"/>：add_component(name, component) —— 给指定物体添加组件。
    ///
    /// 设计要点：
    /// - 只定义 Schema，不实现任何执行逻辑（执行器与两轮回调是 W5-04 的事）；模型只负责返回「调用哪个工具 + 参数」，
    ///   执行权始终在本地；
    /// - description 写清「什么时候用 + 参数语义 + 示例」，模型选工具和填参数主要靠它；
    /// - 同一份定义可输出两种 JSON：紧凑版（<see cref="BuildToolsJson()"/>）直接塞进请求体的 tools 字段；
    ///   缩进版（<see cref="BuildToolsJsonFileContent"/>）导出为仓库根目录的 tools.json，方便人阅读与评审；
    /// - 纯 System.* 实现，不依赖 Unity API（可离线单测）。
    /// </summary>
    public static class EditorToolDefinitions
    {
        /// <summary>工具名：创建物体。</summary>
        public const string CreateObject = "create_object";

        /// <summary>工具名：批量给匹配物体加名称前缀。</summary>
        public const string RenameObjects = "rename_objects";

        /// <summary>工具名：修改物体属性。</summary>
        public const string SetProperty = "set_property";

        /// <summary>工具名：给物体添加组件。</summary>
        public const string AddComponent = "add_component";

        /// <summary>set_property 的 property 允许取值（W5-04 执行器按同一份列表分派）。</summary>
        public static readonly string[] SetPropertyNames =
        {
            "active",
            "static",
            "tag",
            "layer",
            "position.x",
            "position.y",
            "position.z",
            "rotation.x",
            "rotation.y",
            "rotation.z",
            "localScale.x",
            "localScale.y",
            "localScale.z"
        };

        /// <summary>
        /// W5-03 工具选择用的 System Prompt：只要求模型「从给定工具里选一个并填参数」，
        /// 不要求它输出解释文字（两轮对话的总结由 W5-04 负责）。
        /// </summary>
        public const string SystemPrompt =
            "你是 Unity 编辑器操作助手。根据用户的中文指令，从提供的工具中选择最合适的一个并填写参数。" +
            "只调用提供的工具，不要编造工具名或参数；不要输出多余解释。参数无法确定时使用最保守的默认值。";

        /// <summary>全部工具定义（顺序即 tools 数组顺序：create_object / rename_objects / set_property / add_component）。</summary>
        public static readonly EditorToolDefinition[] All =
        {
            new EditorToolDefinition(
                CreateObject,
                "在当前打开的场景中创建一个新的 GameObject（只修改场景，不保存场景资源）。" +
                "prefabName 填 Unity 内置几何体名称（Cube、Sphere、Capsule、Cylinder、Plane、Quad）或 Assets/ 下的预制体路径；" +
                "name 是新物体在 Hierarchy 里的名称；position 是世界坐标 [x, y, z]。" +
                "用户说「创建一个 Cube 叫 Player，放在 (0, 1, 0)」时用本工具。",
                ToolParameter.String(
                    "prefabName",
                    "要创建的物体类型：Unity 内置几何体名称（Cube / Sphere / Capsule / Cylinder / Plane / Quad），" +
                    "或 Assets/ 下的预制体路径（例如 Assets/Prefabs/Enemy.prefab）。"),
                ToolParameter.String(
                    "name",
                    "新物体在 Hierarchy 中的名称（例如 Player）；用户没给名字时用 prefabName 作为名称。"),
                ToolParameter.NumberArray(
                    "position",
                    "新物体的世界坐标 [x, y, z]（3 个数字，例如 [0, 1, 0]）；用户未指定位置时填 [0, 0, 0]。",
                    3)),

            new EditorToolDefinition(
                RenameObjects,
                "给当前场景中名称包含 keyword 的所有 GameObject 在原名前加上 prefix 前缀" +
                "（例如 keyword=\"Cube\"、prefix=\"Prop_\" 会把 Cube 改名为 Prop_Cube，Cube (1) 改名为 Prop_Cube (1)）。" +
                "只改物体名称，不改层级、不改组件、不改资源文件名。" +
                "用户说「把 Cube 改名」「给所有 Cube 加 Prop_ 前缀」时用本工具。",
                ToolParameter.String(
                    "keyword",
                    "名称关键字（区分大小写的包含匹配）：只处理名称里包含该关键字的场景物体，例如 Cube。"),
                ToolParameter.String(
                    "prefix",
                    "加在原名前面的前缀（例如 Prop_）；用户只说「改名」没给前缀时，填一个简短明确的前缀（例如 Renamed_）。")),

            new EditorToolDefinition(
                SetProperty,
                "修改当前场景中某个 GameObject 的一个属性。name 是物体的完整名称（精确匹配）；" +
                "property 只能取列出的属性名；value 一律写成字符串：布尔填 \"true\" / \"false\"，" +
                "数字填十进制数（如 \"1.5\"），tag 填标签名，layer 填整数。" +
                "用户说「把 Cube 设为 static」「隐藏 Cube」「把 Cube 的 X 坐标改成 2」时用本工具。",
                ToolParameter.String(
                    "name",
                    "要修改的 GameObject 名称（精确匹配，例如 Cube）。"),
                ToolParameter.EnumString(
                    "property",
                    "要修改的属性名：active（显示 / 隐藏，布尔）、static（是否 Static，布尔）、tag（标签名）、" +
                    "layer（层，整数 0~31）、position.x / position.y / position.z（世界坐标，数字）、" +
                    "rotation.x / rotation.y / rotation.z（欧拉角，数字）、localScale.x / localScale.y / localScale.z（缩放，数字）。",
                    SetPropertyNames),
                ToolParameter.String(
                    "value",
                    "属性值（一律写成字符串）：布尔写 \"true\" 或 \"false\"，数字写十进制（例如 \"1.5\"），" +
                    "tag 写标签名，layer 写整数（例如 \"5\"）。")),

            new EditorToolDefinition(
                AddComponent,
                "给当前场景中某个 GameObject 添加一个组件（如果已经存在则不重复添加）。" +
                "name 是物体完整名称（精确匹配）；component 是 Unity 组件类名" +
                "（如 Rigidbody、BoxCollider、MeshRenderer、Light、AudioSource）或项目里的脚本类名（不含命名空间）。" +
                "用户说「给 Cube 加 Rigidbody」「给 Player 添加 AudioSource」时用本工具。",
                ToolParameter.String(
                    "name",
                    "要添加组件的 GameObject 名称（精确匹配，例如 Cube）。"),
                ToolParameter.String(
                    "component",
                    "要添加的组件类名（不含命名空间），例如 Rigidbody、BoxCollider、MeshRenderer、Light、AudioSource。"))
        };

        /// <summary>工具名列表的展示文本：`create_object / rename_objects / set_property / add_component`。</summary>
        public static string NamesText
        {
            get
            {
                string[] names = new string[All.Length];
                for (int i = 0; i < All.Length; i++)
                {
                    names[i] = All[i].Name;
                }

                return string.Join(" / ", names);
            }
        }

        /// <summary>按工具名查找定义（区分大小写；找不到返回 null）。</summary>
        public static EditorToolDefinition Find(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return null;
            }

            for (int i = 0; i < All.Length; i++)
            {
                if (string.Equals(All[i].Name, name, StringComparison.Ordinal))
                {
                    return All[i];
                }
            }

            return null;
        }

        /// <summary>
        /// 生成 OpenAI / DeepSeek 兼容的 tools JSON 数组（紧凑、单行），直接用于请求体：
        /// `[{"type":"function","function":{"name":"...","description":"...","parameters":{...}}}, ...]`。
        /// </summary>
        public static string BuildToolsJson()
        {
            return BuildToolsJson(pretty: false);
        }

        /// <summary>生成 tools JSON 数组；<paramref name="pretty"/> 为 true 时输出带 2 空格缩进的多行版本（用于 tools.json）。</summary>
        public static string BuildToolsJson(bool pretty)
        {
            StringBuilder builder = new StringBuilder();
            builder.Append('[');
            for (int i = 0; i < All.Length; i++)
            {
                if (i > 0)
                {
                    builder.Append(',');
                }

                if (pretty)
                {
                    builder.Append('\n').Append("  ");
                }

                AppendTool(builder, All[i], pretty, 2);
            }

            if (pretty)
            {
                builder.Append('\n');
            }

            builder.Append(']');
            return builder.ToString();
        }

        /// <summary>
        /// tools.json 的完整文件内容：缩进版 + 末尾换行（UTF-8 无 BOM 写入）。
        /// 仓库根目录的 tools.json 由本方法导出，单测会逐字符比对，防止文档与代码漂移。
        /// </summary>
        public static string BuildToolsJsonFileContent()
        {
            return BuildToolsJson(pretty: true) + "\n";
        }

        /// <summary>JSON 字符串转义（引号、反斜杠、控制字符）；工具说明里出现引号 / 换行时保证生成的 JSON 合法。</summary>
        internal static string EscapeJsonString(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            StringBuilder builder = new StringBuilder(value.Length + 8);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '"':
                        builder.Append("\\\"");
                        break;
                    case '\\':
                        builder.Append("\\\\");
                        break;
                    case '\b':
                        builder.Append("\\b");
                        break;
                    case '\f':
                        builder.Append("\\f");
                        break;
                    case '\n':
                        builder.Append("\\n");
                        break;
                    case '\r':
                        builder.Append("\\r");
                        break;
                    case '\t':
                        builder.Append("\\t");
                        break;
                    default:
                        if (c < 0x20)
                        {
                            builder.Append("\\u").Append(((int)c).ToString("x4"));
                        }
                        else
                        {
                            builder.Append(c);
                        }

                        break;
                }
            }

            return builder.ToString();
        }

        private static string Quote(string value)
        {
            return "\"" + EscapeJsonString(value) + "\"";
        }

        private static void AppendTool(StringBuilder builder, EditorToolDefinition tool, bool pretty, int indent)
        {
            string nl = pretty ? "\n" : string.Empty;
            string i0 = pretty ? new string(' ', indent) : string.Empty;
            string i1 = pretty ? new string(' ', indent + 2) : string.Empty;
            string i2 = pretty ? new string(' ', indent + 4) : string.Empty;
            string colon = pretty ? ": " : ":";

            builder.Append('{').Append(nl);
            builder.Append(i1).Append("\"type\"").Append(colon).Append("\"function\",").Append(nl);
            builder.Append(i1).Append("\"function\"").Append(colon).Append('{').Append(nl);
            builder.Append(i2).Append("\"name\"").Append(colon).Append(Quote(tool.Name)).Append(',').Append(nl);
            builder.Append(i2).Append("\"description\"").Append(colon).Append(Quote(tool.Description)).Append(',').Append(nl);
            builder.Append(i2).Append("\"parameters\"").Append(colon);
            AppendParametersSchema(builder, tool, pretty, indent + 4);
            builder.Append(nl).Append(i1).Append('}').Append(nl).Append(i0).Append('}');
        }

        private static void AppendParametersSchema(StringBuilder builder, EditorToolDefinition tool, bool pretty, int indent)
        {
            string nl = pretty ? "\n" : string.Empty;
            string i0 = pretty ? new string(' ', indent) : string.Empty;
            string i1 = pretty ? new string(' ', indent + 2) : string.Empty;
            string i2 = pretty ? new string(' ', indent + 4) : string.Empty;
            string colon = pretty ? ": " : ":";

            builder.Append('{').Append(nl);
            builder.Append(i1).Append("\"type\"").Append(colon).Append("\"object\",").Append(nl);
            builder.Append(i1).Append("\"properties\"").Append(colon).Append('{').Append(nl);

            for (int i = 0; i < tool.Parameters.Count; i++)
            {
                ToolParameter parameter = tool.Parameters[i];
                builder.Append(i2).Append(Quote(parameter.Name)).Append(colon);
                AppendParameterSchema(builder, parameter, pretty, indent + 4);
                if (i < tool.Parameters.Count - 1)
                {
                    builder.Append(',');
                }

                builder.Append(nl);
            }

            builder.Append(i1).Append('}');

            string[] required = tool.GetRequiredParameterNames();
            if (required.Length > 0)
            {
                builder.Append(',').Append(nl).Append(i1).Append("\"required\"").Append(colon).Append('[');
                if (pretty)
                {
                    builder.Append(nl);
                }

                for (int i = 0; i < required.Length; i++)
                {
                    if (pretty)
                    {
                        builder.Append(i2);
                    }

                    builder.Append(Quote(required[i]));
                    if (i < required.Length - 1)
                    {
                        builder.Append(',');
                    }

                    if (pretty)
                    {
                        builder.Append(nl);
                    }
                }

                if (pretty)
                {
                    builder.Append(i1);
                }

                builder.Append(']');
            }

            builder.Append(nl).Append(i0).Append('}');
        }

        private static void AppendParameterSchema(StringBuilder builder, ToolParameter parameter, bool pretty, int indent)
        {
            string nl = pretty ? "\n" : string.Empty;
            string i0 = pretty ? new string(' ', indent) : string.Empty;
            string i1 = pretty ? new string(' ', indent + 2) : string.Empty;
            string i2 = pretty ? new string(' ', indent + 4) : string.Empty;
            string colon = pretty ? ": " : ":";

            builder.Append('{').Append(nl);
            builder.Append(i1).Append("\"type\"").Append(colon).Append(Quote(parameter.Type)).Append(',').Append(nl);
            builder.Append(i1).Append("\"description\"").Append(colon).Append(Quote(parameter.Description));

            if (parameter.EnumValues.Length > 0)
            {
                builder.Append(',').Append(nl).Append(i1).Append("\"enum\"").Append(colon).Append('[');
                for (int i = 0; i < parameter.EnumValues.Length; i++)
                {
                    if (i > 0)
                    {
                        builder.Append(pretty ? ", " : ",");
                    }

                    builder.Append(Quote(parameter.EnumValues[i]));
                }

                builder.Append(']');
            }

            if (!string.IsNullOrEmpty(parameter.ItemType))
            {
                builder.Append(',').Append(nl).Append(i1).Append("\"items\"").Append(colon).Append('{');
                builder.Append(nl).Append(i2).Append("\"type\"").Append(colon).Append(Quote(parameter.ItemType));
                builder.Append(nl).Append(i1).Append('}');
            }

            if (parameter.MinItems > 0)
            {
                builder.Append(',').Append(nl).Append(i1).Append("\"minItems\"").Append(colon).Append(parameter.MinItems);
            }

            if (parameter.MaxItems > 0)
            {
                builder.Append(',').Append(nl).Append(i1).Append("\"maxItems\"").Append(colon).Append(parameter.MaxItems);
            }

            builder.Append(nl).Append(i0).Append('}');
        }
    }
}
