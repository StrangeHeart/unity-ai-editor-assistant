using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W5-04：本地工具执行器——把模型返回的 tool_calls 真正落到 Unity Editor API 上（唯一改场景的地方）。
    ///
    /// 4 个工具（参数名与 W5-03 的 <see cref="EditorToolDefinitions"/> 完全一致）：
    /// - create_object(prefabName, name, position)：内置几何体或 Assets/ 预制体，在当前场景创建物体；
    /// - rename_objects(keyword, prefix)：给当前场景（含未激活物体）名称包含 keyword 的物体加前缀；
    /// - set_property(name, property, value)：修改指定物体的 active / static / tag / layer / 位置 / 旋转 / 缩放；
    /// - add_component(name, component)：给指定物体添加组件（已存在则不重复添加）。
    ///
    /// 安全护栏（改场景的底线）：
    /// 1. 只操作「当前激活场景」里真实存在的对象，不碰 Project 资源、不保存场景、不执行任何脚本；
    /// 2. 每个改动前都注册 Undo（创建用 RegisterCreatedObjectUndo，改名 / 改属性用 RecordObject，
    ///    加组件用 Undo.AddComponent），执行后可用 Ctrl+Z 逐步撤销，并把场景标记为已修改；
    /// 3. 找不到对象 / 组件 / 预制体 / 标签 / 属性值非法时**只报错、不做任何修改**（不硬改、不猜名字）；
    /// 4. rename_objects 跳过已经带该前缀的物体，避免重复执行变成 Prop_Prop_Cube；
    /// 5. 参数校验由 <see cref="ToolInvocation"/> 完成，解析失败直接返回失败结果，不进入执行分支；
    /// 6. W5-05：失败或执行中异常时回滚本次 Undo 组（<see cref="Undo.RevertAllDownToGroup"/>）——
    ///    异常前已做的部分修改不残留，撤销栈里也不会留下按了没反应的「AI 操作：…」空记录。
    ///
    /// 纯逻辑（参数解析、结果文案、对话消息）拆在 <see cref="ToolArguments"/> / <see cref="ToolInvocation"/> /
    /// <see cref="ToolExecutionResult"/> / <see cref="ToolConversation"/> 里，可离线单测；本类只做 Unity API 调用，
    /// 由窗口里的确认框（<see cref="ToolAgentPrompt.ConfirmTitle"/>）把关后再调用。
    /// </summary>
    public static class ToolExecutor
    {
        /// <summary>Undo 记录名前缀（Unity 编辑菜单里显示为「Undo AI 操作：…」）。</summary>
        public const string UndoPrefix = "AI 操作：";

        private static readonly string[] PrimitiveNames = { "Cube", "Sphere", "Capsule", "Cylinder", "Plane", "Quad" };

        /// <summary>
        /// 执行一次工具调用：先解析校验（<see cref="ToolInvocation.TryParse"/>），再按工具类别分派到 Unity Editor API。
        /// 不抛异常——所有失败（未知工具 / 参数非法 / 找不到对象 / Unity 异常）都转成 <see cref="ToolExecutionResult.Fail"/>，
        /// 失败时保证没有改动场景。
        /// </summary>
        public static ToolExecutionResult Execute(ToolCall call)
        {
            string callId = call != null ? call.Id : string.Empty;
            string toolName = call != null ? call.Name : string.Empty;

            if (!ToolInvocation.TryParse(call, out ToolInvocation invocation, out string parseError))
            {
                return ToolExecutionResult.Fail(callId, toolName, parseError + "（未做任何修改）");
            }

            try
            {
                // 把一次工具调用里的所有改动合并成一个 Undo 组：批量改名 / 创建物体等一次 Ctrl+Z 即可整体撤销。
                Undo.IncrementCurrentGroup();
                int undoGroup = Undo.GetCurrentGroup();
                Undo.SetCurrentGroupName(UndoPrefix + invocation.ToolName);

                ToolExecutionResult result;
                try
                {
                    switch (invocation.Kind)
                    {
                        case ToolKind.CreateObject:
                            result = ExecuteCreateObject(invocation);
                            break;
                        case ToolKind.RenameObjects:
                            result = ExecuteRenameObjects(invocation);
                            break;
                        case ToolKind.SetProperty:
                            result = ExecuteSetProperty(invocation);
                            break;
                        case ToolKind.AddComponent:
                            result = ExecuteAddComponent(invocation);
                            break;
                        default:
                            result = ToolExecutionResult.Fail(invocation.CallId, invocation.ToolName, "不支持的工具类型（未做任何修改）。");
                            break;
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[AI 操作] 工具 {invocation.ToolName} 执行异常：{ex.GetType().Name}: {ex.Message}");
                    RollbackUndoGroup(undoGroup);
                    return ToolExecutionResult.Fail(
                        invocation.CallId,
                        invocation.ToolName,
                        $"执行时发生异常：{ex.Message}（已回滚本次改动，场景未修改）");
                }

                if (result != null && result.Success)
                {
                    Undo.CollapseUndoOperations(undoGroup);
                    return result;
                }

                // W5-05 护栏：失败时回滚本次 Undo 组——若失败前已做了部分修改（如批量改名中途异常）会被恢复，
                // 若完全没改（找不到对象 / 参数非法）也顺手清掉空 Undo 组，避免撤销栈留下无效记录。
                RollbackUndoGroup(undoGroup);
                return result ?? ToolExecutionResult.Fail(invocation.CallId, invocation.ToolName, "执行失败（未做任何修改）。");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AI 操作] 工具 {invocation.ToolName} 执行异常：{ex.GetType().Name}: {ex.Message}");
                return ToolExecutionResult.Fail(
                    invocation.CallId,
                    invocation.ToolName,
                    $"执行时发生异常：{ex.Message}（场景可能未修改，请检查或用 Ctrl+Z 撤销）");
            }
        }

        /// <summary>
        /// W5-05：回滚本次工具调用所在的 Undo 组并清掉空组（组内还没有记录任何操作时也安全）。
        /// 回滚本身出错只打 Warning，不把异常抛给窗口——此时已无更好的自动恢复手段，提示用户手动 Ctrl+Z 检查。
        /// </summary>
        private static void RollbackUndoGroup(int undoGroup)
        {
            try
            {
                Undo.RevertAllDownToGroup(undoGroup);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AI 操作] 回滚本次 Undo 组失败（可手动 Ctrl+Z 检查场景）：{ex.GetType().Name}: {ex.Message}");
            }
        }

        // ---------- create_object ----------

        private static ToolExecutionResult ExecuteCreateObject(ToolInvocation invocation)
        {
            GameObject created;
            string typeLabel;

            if (TryParsePrimitive(invocation.PrefabName, out PrimitiveType primitive))
            {
                created = GameObject.CreatePrimitive(primitive);
                typeLabel = invocation.PrefabName;
            }
            else if (invocation.PrefabName.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(invocation.PrefabName);
                if (prefab == null)
                {
                    return ToolExecutionResult.Fail(
                        invocation.CallId,
                        invocation.ToolName,
                        $"找不到预制体「{invocation.PrefabName}」（路径需以 Assets/ 开头且为 .prefab；未做任何修改）。");
                }

                created = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
                if (created == null)
                {
                    return ToolExecutionResult.Fail(
                        invocation.CallId,
                        invocation.ToolName,
                        $"无法实例化预制体「{invocation.PrefabName}」（未做任何修改）。");
                }

                typeLabel = invocation.PrefabName;
            }
            else
            {
                return ToolExecutionResult.Fail(
                    invocation.CallId,
                    invocation.ToolName,
                    $"prefabName 只支持内置几何体（{string.Join(" / ", PrimitiveNames)}）或 Assets/ 下的预制体路径，" +
                    $"收到「{invocation.PrefabName}」（未做任何修改）。");
            }

            created.name = invocation.ObjectName;
            Vector3 position = new Vector3(invocation.Position[0], invocation.Position[1], invocation.Position[2]);
            created.transform.position = position;

            // 注册 Undo：撤销时销毁刚创建的物体（名字 / 位置在注册前已设置好，属于创建后的初始状态）。
            Undo.RegisterCreatedObjectUndo(created, UndoPrefix + "创建 " + created.name);
            MarkSceneDirty(created.scene);

            string message = $"已在场景中创建 {typeLabel}「{created.name}」，位置 {FormatVector(position)}。";
            return ToolExecutionResult.Ok(invocation.CallId, invocation.ToolName, message, new[] { created.name });
        }

        // ---------- rename_objects ----------

        private static ToolExecutionResult ExecuteRenameObjects(ToolInvocation invocation)
        {
            Scene scene = SceneManager.GetActiveScene();
            List<GameObject> objects = CollectSceneObjects(scene);
            if (objects.Count == 0)
            {
                return ToolExecutionResult.Fail(
                    invocation.CallId,
                    invocation.ToolName,
                    "当前没有打开的场景（或场景为空），无法改名（未做任何修改）。");
            }

            List<GameObject> matched = new List<GameObject>();
            List<GameObject> alreadyPrefixed = new List<GameObject>();
            for (int i = 0; i < objects.Count; i++)
            {
                GameObject go = objects[i];
                if (go.name.IndexOf(invocation.Keyword, StringComparison.Ordinal) < 0)
                {
                    continue;
                }

                if (go.name.StartsWith(invocation.Prefix, StringComparison.Ordinal))
                {
                    alreadyPrefixed.Add(go);
                    continue;
                }

                matched.Add(go);
            }

            if (matched.Count == 0)
            {
                if (alreadyPrefixed.Count > 0)
                {
                    return ToolExecutionResult.Ok(
                        invocation.CallId,
                        invocation.ToolName,
                        $"没有需要改名的物体：{alreadyPrefixed.Count} 个匹配物体已带前缀「{invocation.Prefix}」（未做修改）。");
                }

                return ToolExecutionResult.Fail(
                    invocation.CallId,
                    invocation.ToolName,
                    $"当前场景中没有名称包含「{invocation.Keyword}」的物体（未做任何修改）。");
            }

            string undoName = UndoPrefix + "批量改名（" + invocation.Keyword + " → " + invocation.Prefix + "）";
            List<string> renamedPairs = new List<string>();
            string[] affected = new string[matched.Count];
            for (int i = 0; i < matched.Count; i++)
            {
                GameObject go = matched[i];
                string oldName = go.name;
                Undo.RecordObject(go, undoName);
                go.name = invocation.Prefix + oldName;
                renamedPairs.Add($"{oldName} → {go.name}");
                affected[i] = go.name;
            }

            MarkSceneDirty(scene);

            string message = $"已将 {matched.Count} 个物体改名：{string.Join("、", renamedPairs)}";
            if (alreadyPrefixed.Count > 0)
            {
                message += $"（跳过 {alreadyPrefixed.Count} 个已带前缀「{invocation.Prefix}」的物体）";
            }

            return ToolExecutionResult.Ok(invocation.CallId, invocation.ToolName, message + "。", affected);
        }

        // ---------- set_property ----------

        private static ToolExecutionResult ExecuteSetProperty(ToolInvocation invocation)
        {
            GameObject target = FindSceneObject(invocation.ObjectName);
            if (target == null)
            {
                return ToolExecutionResult.Fail(
                    invocation.CallId,
                    invocation.ToolName,
                    $"当前场景中找不到名为「{invocation.ObjectName}」的物体（未做任何修改）。");
            }

            string property = invocation.Property;
            string rawValue = invocation.Value;
            string undoName = UndoPrefix + "设置 " + property;
            string displayValue;

            switch (property)
            {
                case "active":
                {
                    if (!TryParseBool(rawValue, out bool active))
                    {
                        return FailSetProperty(invocation, $"参数 value 应为 true 或 false（收到「{rawValue}」）。");
                    }

                    Undo.RecordObject(target, undoName);
                    target.SetActive(active);
                    displayValue = active ? "true" : "false";
                    break;
                }

                case "static":
                {
                    if (!TryParseBool(rawValue, out bool isStatic))
                    {
                        return FailSetProperty(invocation, $"参数 value 应为 true 或 false（收到「{rawValue}」）。");
                    }

                    Undo.RecordObject(target, undoName);
                    target.isStatic = isStatic;
                    displayValue = isStatic ? "true" : "false";
                    break;
                }

                case "tag":
                {
                    string tag = rawValue.Trim();
                    if (tag.Length == 0)
                    {
                        return FailSetProperty(invocation, "参数 value（tag）不能为空。");
                    }

                    // W5-05：先查 Tag Manager 里是否真的定义了该标签——Unity 2022 给物体赋未定义标签时不抛异常，
                    // 只在 Console 打「Tag: xxx is not defined.」错误日志并静默不生效，不能只靠 catch 判断。
                    if (!IsTagDefined(tag))
                    {
                        return FailSetProperty(invocation, $"标签「{tag}」未在 Tag Manager 中定义。");
                    }

                    try
                    {
                        Undo.RecordObject(target, undoName);
                        target.tag = tag;
                    }
                    catch (UnityException)
                    {
                        return FailSetProperty(invocation, $"标签「{tag}」未在 Tag Manager 中定义。");
                    }

                    displayValue = tag;
                    break;
                }

                case "layer":
                {
                    if (!int.TryParse(rawValue.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int layer)
                        || layer < 0
                        || layer > 31)
                    {
                        return FailSetProperty(invocation, $"参数 value（layer）应为 0~31 的整数（收到「{rawValue}」）。");
                    }

                    Undo.RecordObject(target, undoName);
                    target.layer = layer;
                    displayValue = layer.ToString(CultureInfo.InvariantCulture);
                    break;
                }

                case "position.x":
                case "position.y":
                case "position.z":
                {
                    if (!TryParseFloat(rawValue, out float number))
                    {
                        return FailSetProperty(invocation, $"参数 value 应为数字（收到「{rawValue}」）。");
                    }

                    Transform transform = target.transform;
                    Undo.RecordObject(transform, undoName);
                    Vector3 value = transform.position;
                    if (property == "position.x") value.x = number;
                    else if (property == "position.y") value.y = number;
                    else value.z = number;
                    transform.position = value;
                    displayValue = FormatFloat(number);
                    break;
                }

                case "rotation.x":
                case "rotation.y":
                case "rotation.z":
                {
                    if (!TryParseFloat(rawValue, out float number))
                    {
                        return FailSetProperty(invocation, $"参数 value 应为数字（收到「{rawValue}」）。");
                    }

                    Transform transform = target.transform;
                    Undo.RecordObject(transform, undoName);
                    Vector3 euler = transform.eulerAngles;
                    if (property == "rotation.x") euler.x = number;
                    else if (property == "rotation.y") euler.y = number;
                    else euler.z = number;
                    transform.eulerAngles = euler;
                    displayValue = FormatFloat(number);
                    break;
                }

                case "localScale.x":
                case "localScale.y":
                case "localScale.z":
                {
                    if (!TryParseFloat(rawValue, out float number))
                    {
                        return FailSetProperty(invocation, $"参数 value 应为数字（收到「{rawValue}」）。");
                    }

                    Transform transform = target.transform;
                    Undo.RecordObject(transform, undoName);
                    Vector3 scale = transform.localScale;
                    if (property == "localScale.x") scale.x = number;
                    else if (property == "localScale.y") scale.y = number;
                    else scale.z = number;
                    transform.localScale = scale;
                    displayValue = FormatFloat(number);
                    break;
                }

                default:
                    return FailSetProperty(
                        invocation,
                        $"不支持的属性「{property}」（只支持 {string.Join(" / ", EditorToolDefinitions.SetPropertyNames)}）。");
            }

            MarkSceneDirty(target.scene);
            string message = $"已把「{target.name}」的 {property} 设为 {displayValue}。";
            return ToolExecutionResult.Ok(invocation.CallId, invocation.ToolName, message, new[] { target.name });
        }

        private static ToolExecutionResult FailSetProperty(ToolInvocation invocation, string reason)
        {
            return ToolExecutionResult.Fail(invocation.CallId, invocation.ToolName, reason + "（未做任何修改）");
        }

        // ---------- add_component ----------

        private static ToolExecutionResult ExecuteAddComponent(ToolInvocation invocation)
        {
            GameObject target = FindSceneObject(invocation.ObjectName);
            if (target == null)
            {
                return ToolExecutionResult.Fail(
                    invocation.CallId,
                    invocation.ToolName,
                    $"当前场景中找不到名为「{invocation.ObjectName}」的物体（未做任何修改）。");
            }

            Type componentType = FindComponentType(invocation.Component);
            if (componentType == null)
            {
                return ToolExecutionResult.Fail(
                    invocation.CallId,
                    invocation.ToolName,
                    $"找不到组件类型「{invocation.Component}」（请填 Unity 组件类名如 Rigidbody / BoxCollider / AudioSource，" +
                    "或不含命名空间的脚本类名；未做任何修改）。");
            }

            if (target.GetComponent(componentType) != null)
            {
                return ToolExecutionResult.Ok(
                    invocation.CallId,
                    invocation.ToolName,
                    $"「{target.name}」已有组件 {componentType.Name}，未重复添加。",
                    new[] { target.name });
            }

            Component added = Undo.AddComponent(target, componentType);
            if (added == null)
            {
                return ToolExecutionResult.Fail(
                    invocation.CallId,
                    invocation.ToolName,
                    $"无法给「{target.name}」添加组件 {componentType.Name}（该组件可能不允许重复添加；未做修改）。");
            }

            MarkSceneDirty(target.scene);
            string message = $"已给「{target.name}」添加组件 {componentType.Name}。";
            return ToolExecutionResult.Ok(invocation.CallId, invocation.ToolName, message, new[] { target.name });
        }

        // ---------- 场景对象查找 / 工具函数 ----------

        /// <summary>收集当前激活场景里的全部 GameObject（含未激活物体，按层级顺序：根 → 子物体）。</summary>
        private static List<GameObject> CollectSceneObjects(Scene scene)
        {
            List<GameObject> objects = new List<GameObject>();
            if (!scene.IsValid() || !scene.isLoaded)
            {
                return objects;
            }

            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                CollectRecursive(roots[i].transform, objects);
            }

            return objects;
        }

        private static void CollectRecursive(Transform parent, List<GameObject> objects)
        {
            objects.Add(parent.gameObject);
            for (int i = 0; i < parent.childCount; i++)
            {
                CollectRecursive(parent.GetChild(i), objects);
            }
        }

        /// <summary>在当前激活场景里按完整名称精确查找物体（区分大小写）；找不到返回 null。</summary>
        private static GameObject FindSceneObject(string name)
        {
            List<GameObject> objects = CollectSceneObjects(SceneManager.GetActiveScene());
            for (int i = 0; i < objects.Count; i++)
            {
                if (string.Equals(objects[i].name, name, StringComparison.Ordinal))
                {
                    return objects[i];
                }
            }

            return null;
        }

        private static void MarkSceneDirty(Scene scene)
        {
            if (scene.IsValid() && scene.isLoaded)
            {
                EditorSceneManager.MarkSceneDirty(scene);
            }
        }

        /// <summary>标签是否已在 Tag Manager 中定义（含 Unity 内置标签，如 Untagged / MainCamera / Player）。</summary>
        private static bool IsTagDefined(string tag)
        {
            string[] tags = UnityEditorInternal.InternalEditorUtility.tags;
            for (int i = 0; i < tags.Length; i++)
            {
                if (string.Equals(tags[i], tag, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool TryParsePrimitive(string prefabName, out PrimitiveType primitive)
        {
            for (int i = 0; i < PrimitiveNames.Length; i++)
            {
                if (string.Equals(PrimitiveNames[i], prefabName, StringComparison.OrdinalIgnoreCase))
                {
                    primitive = (PrimitiveType)Enum.Parse(typeof(PrimitiveType), PrimitiveNames[i], true);
                    return true;
                }
            }

            primitive = PrimitiveType.Cube;
            return false;
        }

        private static bool TryParseBool(string raw, out bool value)
        {
            string text = (raw ?? string.Empty).Trim();
            if (string.Equals(text, "true", StringComparison.OrdinalIgnoreCase) || text == "1")
            {
                value = true;
                return true;
            }

            if (string.Equals(text, "false", StringComparison.OrdinalIgnoreCase) || text == "0")
            {
                value = false;
                return true;
            }

            value = false;
            return false;
        }

        private static bool TryParseFloat(string raw, out float value)
        {
            if (float.TryParse((raw ?? string.Empty).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                return !float.IsNaN(value) && !float.IsInfinity(value);
            }

            value = 0;
            return false;
        }

        /// <summary>
        /// 按类名（不含命名空间）查找可添加的组件类型：必须继承 Component、非抽象、非泛型定义。
        /// 同名类型优先选 UnityEngine / Assembly-CSharp 程序集，避免误选第三方程序集里的同名类。
        /// </summary>
        private static Type FindComponentType(string componentName)
        {
            if (string.IsNullOrWhiteSpace(componentName))
            {
                return null;
            }

            string targetName = componentName.Trim();
            Type best = null;
            int bestPriority = int.MaxValue;

            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Assembly assembly = assemblies[i];
                if (assembly.IsDynamic)
                {
                    continue;
                }

                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException ex)
                {
                    types = ex.Types;
                }
                catch (Exception)
                {
                    continue;
                }

                if (types == null)
                {
                    continue;
                }

                for (int j = 0; j < types.Length; j++)
                {
                    Type type = types[j];
                    if (type == null
                        || !string.Equals(type.Name, targetName, StringComparison.Ordinal)
                        || !typeof(Component).IsAssignableFrom(type)
                        || type.IsAbstract
                        || type.IsGenericTypeDefinition)
                    {
                        continue;
                    }

                    int priority = GetAssemblyPriority(assembly);
                    if (priority < bestPriority)
                    {
                        best = type;
                        bestPriority = priority;
                    }
                }
            }

            return best;
        }

        private static int GetAssemblyPriority(Assembly assembly)
        {
            string name = assembly.GetName().Name ?? string.Empty;
            if (name.StartsWith("UnityEngine", StringComparison.Ordinal))
            {
                return 0;
            }

            if (name.StartsWith("Assembly-CSharp", StringComparison.Ordinal))
            {
                return 1;
            }

            return 2;
        }

        private static string FormatFloat(float value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static string FormatVector(Vector3 value)
        {
            return $"({FormatFloat(value.x)}, {FormatFloat(value.y)}, {FormatFloat(value.z)})";
        }
    }
}
