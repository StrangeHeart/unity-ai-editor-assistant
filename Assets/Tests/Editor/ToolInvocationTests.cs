using NUnit.Framework;
using UnityAiAssistant.Editor.Core;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>
    /// W5-04：工具调用参数解析与校验（ToolArguments + ToolInvocation）测试——
    /// 4 个工具的正常参数、模型常见的类型漂移（数字 / 布尔写成字符串或反过来）、
    /// 未知工具、参数 JSON 非法、缺参数、参数为空、position 长度 / 元素类型、property 枚举校验。
    /// </summary>
    public class ToolInvocationTests
    {
        private static ToolCall Call(string name, string arguments)
        {
            return new ToolCall("call_0_test", name, arguments);
        }

        // ---------- 正常解析 ----------

        [Test]
        public void Parse_RenameObjects_ReadsKeywordAndPrefix()
        {
            bool ok = ToolInvocation.TryParse(
                Call("rename_objects", "{ \"keyword\": \"Cube\", \"prefix\": \"Prop_\" }"),
                out ToolInvocation invocation,
                out string error);

            Assert.IsTrue(ok, error);
            Assert.AreEqual(ToolKind.RenameObjects, invocation.Kind);
            Assert.AreEqual("rename_objects", invocation.ToolName);
            Assert.AreEqual("call_0_test", invocation.CallId);
            Assert.AreEqual("Cube", invocation.Keyword);
            Assert.AreEqual("Prop_", invocation.Prefix);
        }

        [Test]
        public void Parse_CreateObject_ReadsPrefabNameNameAndPosition()
        {
            bool ok = ToolInvocation.TryParse(
                Call("create_object", "{\"prefabName\":\"Cube\",\"name\":\"Player\",\"position\":[0,1.5,-2]}"),
                out ToolInvocation invocation,
                out string error);

            Assert.IsTrue(ok, error);
            Assert.AreEqual(ToolKind.CreateObject, invocation.Kind);
            Assert.AreEqual("Cube", invocation.PrefabName);
            Assert.AreEqual("Player", invocation.ObjectName);
            Assert.AreEqual(3, invocation.Position.Length);
            Assert.AreEqual(0f, invocation.Position[0]);
            Assert.AreEqual(1.5f, invocation.Position[1]);
            Assert.AreEqual(-2f, invocation.Position[2]);
        }

        [Test]
        public void Parse_CreateObject_AcceptsNumericStringsInPosition()
        {
            bool ok = ToolInvocation.TryParse(
                Call("create_object", "{\"prefabName\":\"Sphere\",\"name\":\"Ball\",\"position\":[\"1\",\"2.5\",\"-3\"]}"),
                out ToolInvocation invocation,
                out string error);

            Assert.IsTrue(ok, error);
            Assert.AreEqual(1f, invocation.Position[0]);
            Assert.AreEqual(2.5f, invocation.Position[1]);
            Assert.AreEqual(-3f, invocation.Position[2]);
        }

        [Test]
        public void Parse_SetProperty_ReadsNamePropertyValue()
        {
            bool ok = ToolInvocation.TryParse(
                Call("set_property", "{\"name\":\"Cube\",\"property\":\"static\",\"value\":\"true\"}"),
                out ToolInvocation invocation,
                out string error);

            Assert.IsTrue(ok, error);
            Assert.AreEqual(ToolKind.SetProperty, invocation.Kind);
            Assert.AreEqual("Cube", invocation.ObjectName);
            Assert.AreEqual("static", invocation.Property);
            Assert.AreEqual("true", invocation.Value);
        }

        [Test]
        public void Parse_SetProperty_ConvertsBooleanAndNumberValuesToText()
        {
            Assert.IsTrue(ToolInvocation.TryParse(
                Call("set_property", "{\"name\":\"Cube\",\"property\":\"active\",\"value\":false}"),
                out ToolInvocation boolInvocation,
                out string boolError), boolError);
            Assert.AreEqual("false", boolInvocation.Value);

            Assert.IsTrue(ToolInvocation.TryParse(
                Call("set_property", "{\"name\":\"Cube\",\"property\":\"position.x\",\"value\":2}"),
                out ToolInvocation intInvocation,
                out string intError), intError);
            Assert.AreEqual("2", intInvocation.Value);

            Assert.IsTrue(ToolInvocation.TryParse(
                Call("set_property", "{\"name\":\"Cube\",\"property\":\"position.y\",\"value\":1.5}"),
                out ToolInvocation floatInvocation,
                out string floatError), floatError);
            Assert.AreEqual("1.5", floatInvocation.Value);
        }

        [Test]
        public void Parse_AddComponent_ReadsNameAndComponent()
        {
            bool ok = ToolInvocation.TryParse(
                Call("add_component", "{\"name\":\"Cube\",\"component\":\"Rigidbody\"}"),
                out ToolInvocation invocation,
                out string error);

            Assert.IsTrue(ok, error);
            Assert.AreEqual(ToolKind.AddComponent, invocation.Kind);
            Assert.AreEqual("Cube", invocation.ObjectName);
            Assert.AreEqual("Rigidbody", invocation.Component);
        }

        [Test]
        public void Parse_TrimsWhitespaceAroundTextParameters()
        {
            bool ok = ToolInvocation.TryParse(
                Call("rename_objects", "{\"keyword\":\"  Cube \",\"prefix\":\" Prop_ \"}"),
                out ToolInvocation invocation,
                out string error);

            Assert.IsTrue(ok, error);
            Assert.AreEqual("Cube", invocation.Keyword);
            Assert.AreEqual("Prop_", invocation.Prefix);
        }

        [Test]
        public void Parse_IgnoresUnknownExtraParameters()
        {
            bool ok = ToolInvocation.TryParse(
                Call("rename_objects", "{\"keyword\":\"Cube\",\"prefix\":\"Prop_\",\"extra\":123}"),
                out ToolInvocation invocation,
                out string error);

            Assert.IsTrue(ok, error);
            Assert.AreEqual("Cube", invocation.Keyword);
        }

        [Test]
        public void Parse_HandlesEscapedCharactersInStrings()
        {
            bool ok = ToolInvocation.TryParse(
                Call("rename_objects", "{\"keyword\":\"A\\\"B\\nC\",\"prefix\":\"X\\\\Y\"}"),
                out ToolInvocation invocation,
                out string error);

            Assert.IsTrue(ok, error);
            Assert.AreEqual("A\"B\nC", invocation.Keyword);
            Assert.AreEqual("X\\Y", invocation.Prefix);
        }

        // ---------- 解析 / 校验失败 ----------

        [Test]
        public void Parse_NullCall_FailsWithClearMessage()
        {
            Assert.IsFalse(ToolInvocation.TryParse(null, out ToolInvocation invocation, out string error));
            Assert.IsNull(invocation);
            Assert.AreEqual("工具调用为空。", error);
        }

        [Test]
        public void Parse_UnknownTool_ListsSupportedTools()
        {
            Assert.IsFalse(ToolInvocation.TryParse(Call("delete_everything", "{}"), out _, out string error));
            Assert.AreEqual(
                "未知工具：delete_everything（只支持 create_object / rename_objects / set_property / add_component）。",
                error);
        }

        [Test]
        public void Parse_EmptyToolName_ShowsPlaceholder()
        {
            Assert.IsFalse(ToolInvocation.TryParse(Call(string.Empty, "{}"), out _, out string error));
            StringAssert.Contains("未知工具：（空）", error);
        }

        [Test]
        public void Parse_EmptyArguments_FailsAsEmptyArguments()
        {
            Assert.IsFalse(ToolInvocation.TryParse(Call("rename_objects", string.Empty), out _, out string error));
            StringAssert.StartsWith("参数为空", error);
        }

        [Test]
        public void Parse_InvalidJson_FailsWithJsonError()
        {
            Assert.IsFalse(ToolInvocation.TryParse(Call("rename_objects", "{\"keyword\":\"Cube\""), out _, out string error));
            StringAssert.StartsWith("参数不是合法 JSON：", error);
        }

        [Test]
        public void Parse_ArgumentsNotObject_Fails()
        {
            Assert.IsFalse(ToolInvocation.TryParse(Call("rename_objects", "[\"Cube\",\"Prop_\"]"), out _, out string error));
            Assert.AreEqual("参数应为 JSON 对象（以 { 开头）。", error);
        }

        [Test]
        public void Parse_TrailingContent_Fails()
        {
            Assert.IsFalse(
                ToolInvocation.TryParse(Call("rename_objects", "{\"keyword\":\"Cube\",\"prefix\":\"P\"} extra"), out _, out string error));
            StringAssert.Contains("末尾有多余内容", error);
        }

        [Test]
        public void Parse_MissingRequiredParameter_NamesParameter()
        {
            Assert.IsFalse(
                ToolInvocation.TryParse(Call("rename_objects", "{\"keyword\":\"Cube\"}"), out _, out string error));
            Assert.AreEqual("缺少必填参数：prefix。", error);
        }

        [Test]
        public void Parse_EmptyRequiredText_Fails()
        {
            Assert.IsFalse(
                ToolInvocation.TryParse(Call("rename_objects", "{\"keyword\":\"Cube\",\"prefix\":\"   \"}"), out _, out string error));
            Assert.AreEqual("参数 prefix 不能为空。", error);
        }

        [Test]
        public void Parse_NullRequiredValue_Fails()
        {
            Assert.IsFalse(
                ToolInvocation.TryParse(Call("rename_objects", "{\"keyword\":\"Cube\",\"prefix\":null}"), out _, out string error));
            Assert.AreEqual("参数 prefix 不能为空。", error);
        }

        [Test]
        public void Parse_ObjectWhereStringExpected_FailsWithTypeName()
        {
            Assert.IsFalse(
                ToolInvocation.TryParse(Call("rename_objects", "{\"keyword\":{\"a\":1},\"prefix\":\"P\"}"), out _, out string error));
            Assert.AreEqual("参数 keyword 应为字符串（收到 对象）。", error);
        }

        [Test]
        public void Parse_PositionWrongLength_FailsWithActualCount()
        {
            Assert.IsFalse(
                ToolInvocation.TryParse(
                    Call("create_object", "{\"prefabName\":\"Cube\",\"name\":\"A\",\"position\":[0,1]}"),
                    out _,
                    out string error));
            Assert.AreEqual("参数 position 应为 3 个数字的数组（实际 2 个）。", error);
        }

        [Test]
        public void Parse_PositionNotArray_Fails()
        {
            Assert.IsFalse(
                ToolInvocation.TryParse(
                    Call("create_object", "{\"prefabName\":\"Cube\",\"name\":\"A\",\"position\":\"0,1,0\"}"),
                    out _,
                    out string error));
            StringAssert.Contains("参数 position 应为 3 个数字的数组", error);
            StringAssert.Contains("收到 字符串", error);
        }

        [Test]
        public void Parse_PositionElementNotNumber_FailsWithIndex()
        {
            Assert.IsFalse(
                ToolInvocation.TryParse(
                    Call("create_object", "{\"prefabName\":\"Cube\",\"name\":\"A\",\"position\":[0,\"x\",2]}"),
                    out _,
                    out string error));
            Assert.AreEqual("参数 position 的第 2 个元素不是数字。", error);
        }

        [Test]
        public void Parse_SetPropertyInvalidEnum_FailsListingAllowedValues()
        {
            Assert.IsFalse(
                ToolInvocation.TryParse(
                    Call("set_property", "{\"name\":\"Cube\",\"property\":\"color\",\"value\":\"red\"}"),
                    out _,
                    out string error));
            StringAssert.Contains("参数 property 只能是：", error);
            StringAssert.Contains("position.x", error);
            StringAssert.Contains("收到「color」", error);
        }

        [Test]
        public void Parse_AddComponentEmptyComponent_Fails()
        {
            Assert.IsFalse(
                ToolInvocation.TryParse(Call("add_component", "{\"name\":\"Cube\",\"component\":\"\"}"), out _, out string error));
            Assert.AreEqual("参数 component 不能为空。", error);
        }
    }
}
