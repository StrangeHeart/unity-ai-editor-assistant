using System;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>W5-04：4 个本地工具的执行类别（Unknown 表示解析失败或未知工具）。</summary>
    public enum ToolKind
    {
        Unknown = 0,
        CreateObject,
        RenameObjects,
        SetProperty,
        AddComponent
    }

    /// <summary>
    /// W5-04：把模型返回的 <see cref="ToolCall"/> 解析并校验成「类型明确、参数已就绪」的执行请求。
    ///
    /// 职责边界：
    /// - 只做参数解析 + 校验（纯 System.*，不碰 Unity API），把「未知工具 / 缺参数 / 类型不对 / 枚举值非法 / 参数为空」
    ///   统一转成中文错误原因，交给 <see cref="ToolExecutionResult.Fail"/> 回传模型与展示；
    /// - 真正改场景的是 <see cref="ToolExecutor"/>，本类不做任何修改。
    ///
    /// 校验口径与 W5-03 的 <see cref="EditorToolDefinitions"/> 完全一致（参数名、property 枚举列表取自同一份定义）。
    /// </summary>
    public sealed class ToolInvocation
    {
        /// <summary>工具类别。</summary>
        public ToolKind Kind { get; private set; }

        /// <summary>工具名（create_object / rename_objects / set_property / add_component）。</summary>
        public string ToolName { get; private set; }

        /// <summary>模型给这次调用的 id（回传 tool 消息时用）。</summary>
        public string CallId { get; private set; }

        /// <summary>create_object：内置几何体名或预制体路径。</summary>
        public string PrefabName { get; private set; }

        /// <summary>create_object / set_property / add_component：目标物体名称。</summary>
        public string ObjectName { get; private set; }

        /// <summary>create_object：世界坐标 [x, y, z]（长度固定 3）。</summary>
        public float[] Position { get; private set; }

        /// <summary>rename_objects：名称关键字（区分大小写的包含匹配）。</summary>
        public string Keyword { get; private set; }

        /// <summary>rename_objects：加在原名前面的前缀。</summary>
        public string Prefix { get; private set; }

        /// <summary>set_property：属性名（必须在 <see cref="EditorToolDefinitions.SetPropertyNames"/> 里）。</summary>
        public string Property { get; private set; }

        /// <summary>set_property：属性值（字符串形式）。</summary>
        public string Value { get; private set; }

        /// <summary>add_component：组件类名（不含命名空间）。</summary>
        public string Component { get; private set; }

        private ToolInvocation()
        {
        }

        /// <summary>
        /// 解析并校验一次工具调用；失败时返回 false 并把中文原因写入 <paramref name="error"/>。
        /// </summary>
        public static bool TryParse(ToolCall call, out ToolInvocation invocation, out string error)
        {
            invocation = null;
            error = null;

            if (call == null)
            {
                error = "工具调用为空。";
                return false;
            }

            string toolName = call.Name ?? string.Empty;
            if (EditorToolDefinitions.Find(toolName) == null)
            {
                error = $"未知工具：{(string.IsNullOrWhiteSpace(toolName) ? "（空）" : toolName)}" +
                        $"（只支持 {EditorToolDefinitions.NamesText}）。";
                return false;
            }

            if (!ToolArguments.TryParse(call.ArgumentsJson, out ToolArguments args, out error))
            {
                return false;
            }

            ToolInvocation result = new ToolInvocation
            {
                ToolName = toolName,
                CallId = call.Id ?? string.Empty
            };

            switch (toolName)
            {
                case EditorToolDefinitions.CreateObject:
                    result.Kind = ToolKind.CreateObject;
                    if (!TryReadRequiredText(args, "prefabName", out string prefabName, out error))
                    {
                        return false;
                    }

                    if (!TryReadRequiredText(args, "name", out string objectName, out error))
                    {
                        return false;
                    }

                    if (!args.TryGetNumberArray("position", 3, out float[] position, out error))
                    {
                        return false;
                    }

                    result.PrefabName = prefabName;
                    result.ObjectName = objectName;
                    result.Position = position;
                    break;

                case EditorToolDefinitions.RenameObjects:
                    result.Kind = ToolKind.RenameObjects;
                    if (!TryReadRequiredText(args, "keyword", out string keyword, out error))
                    {
                        return false;
                    }

                    if (!TryReadRequiredText(args, "prefix", out string prefix, out error))
                    {
                        return false;
                    }

                    result.Keyword = keyword;
                    result.Prefix = prefix;
                    break;

                case EditorToolDefinitions.SetProperty:
                    result.Kind = ToolKind.SetProperty;
                    if (!TryReadRequiredText(args, "name", out string targetName, out error))
                    {
                        return false;
                    }

                    if (!TryReadRequiredText(args, "property", out string property, out error))
                    {
                        return false;
                    }

                    if (Array.IndexOf(EditorToolDefinitions.SetPropertyNames, property) < 0)
                    {
                        error = $"参数 property 只能是：{string.Join(" / ", EditorToolDefinitions.SetPropertyNames)}（收到「{property}」）。";
                        return false;
                    }

                    if (!TryReadRequiredText(args, "value", out string value, out error))
                    {
                        return false;
                    }

                    result.ObjectName = targetName;
                    result.Property = property;
                    result.Value = value;
                    break;

                case EditorToolDefinitions.AddComponent:
                    result.Kind = ToolKind.AddComponent;
                    if (!TryReadRequiredText(args, "name", out string addTargetName, out error))
                    {
                        return false;
                    }

                    if (!TryReadRequiredText(args, "component", out string component, out error))
                    {
                        return false;
                    }

                    result.ObjectName = addTargetName;
                    result.Component = component;
                    break;
            }

            invocation = result;
            return true;
        }

        private static bool TryReadRequiredText(ToolArguments args, string key, out string value, out string error)
        {
            if (!args.TryGetScalarString(key, out value, out error))
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(value))
            {
                value = null;
                error = $"参数 {key} 不能为空。";
                return false;
            }

            value = value.Trim();
            return true;
        }
    }
}
