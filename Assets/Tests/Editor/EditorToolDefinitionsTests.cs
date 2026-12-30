using System;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityAiAssistant.Editor.Core;
using UnityEngine;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>
    /// W5-03：4 个编辑器工具的 Function Calling Schema（EditorToolDefinitions）测试——
    /// 工具名与顺序、每个工具的参数名 / 类型 / required、set_property 的属性枚举、position 数组约束、
    /// 紧凑与缩进 JSON 输出、JSON 转义、以及仓库根目录 tools.json 与代码定义逐字符一致。
    /// </summary>
    public class EditorToolDefinitionsTests
    {
        private static int CountOccurrences(string text, string value)
        {
            int count = 0;
            int index = 0;
            while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
            {
                count++;
                index += value.Length;
            }

            return count;
        }

        [Test]
        public void All_HasFourToolsInExpectedOrder()
        {
            Assert.AreEqual(4, EditorToolDefinitions.All.Length);
            Assert.AreEqual(EditorToolDefinitions.CreateObject, EditorToolDefinitions.All[0].Name);
            Assert.AreEqual(EditorToolDefinitions.RenameObjects, EditorToolDefinitions.All[1].Name);
            Assert.AreEqual(EditorToolDefinitions.SetProperty, EditorToolDefinitions.All[2].Name);
            Assert.AreEqual(EditorToolDefinitions.AddComponent, EditorToolDefinitions.All[3].Name);
        }

        [Test]
        public void ToolNames_AreSnakeCaseAsPlanned()
        {
            Assert.AreEqual("create_object", EditorToolDefinitions.CreateObject);
            Assert.AreEqual("rename_objects", EditorToolDefinitions.RenameObjects);
            Assert.AreEqual("set_property", EditorToolDefinitions.SetProperty);
            Assert.AreEqual("add_component", EditorToolDefinitions.AddComponent);
        }

        [Test]
        public void Find_ReturnsDefinitionByName()
        {
            EditorToolDefinition definition = EditorToolDefinitions.Find("rename_objects");

            Assert.IsNotNull(definition);
            Assert.AreEqual("rename_objects", definition.Name);
            Assert.AreSame(EditorToolDefinitions.All[1], definition);
        }

        [Test]
        public void Find_UnknownOrEmpty_ReturnsNull()
        {
            Assert.IsNull(EditorToolDefinitions.Find("delete_object"));
            Assert.IsNull(EditorToolDefinitions.Find("Rename_Objects"));
            Assert.IsNull(EditorToolDefinitions.Find(null));
            Assert.IsNull(EditorToolDefinitions.Find(string.Empty));
        }

        [Test]
        public void NamesText_JoinsAllToolNamesWithSlash()
        {
            Assert.AreEqual(
                "create_object / rename_objects / set_property / add_component",
                EditorToolDefinitions.NamesText);
        }

        [Test]
        public void SystemPrompt_IsNonEmptyAndMentionsTools()
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(EditorToolDefinitions.SystemPrompt));
            StringAssert.Contains("工具", EditorToolDefinitions.SystemPrompt);
            StringAssert.Contains("不要编造", EditorToolDefinitions.SystemPrompt);
        }

        [Test]
        public void CreateObject_HasPrefabNameNamePosition()
        {
            EditorToolDefinition tool = EditorToolDefinitions.Find(EditorToolDefinitions.CreateObject);

            Assert.AreEqual(3, tool.Parameters.Count);
            Assert.AreEqual("prefabName", tool.Parameters[0].Name);
            Assert.AreEqual("string", tool.Parameters[0].Type);
            Assert.IsTrue(tool.Parameters[0].Required);
            Assert.AreEqual("name", tool.Parameters[1].Name);
            Assert.AreEqual("string", tool.Parameters[1].Type);
            Assert.IsTrue(tool.Parameters[1].Required);

            ToolParameter position = tool.FindParameter("position");
            Assert.IsNotNull(position);
            Assert.AreEqual("array", position.Type);
            Assert.AreEqual("number", position.ItemType);
            Assert.AreEqual(3, position.MinItems);
            Assert.AreEqual(3, position.MaxItems);
            Assert.IsTrue(position.Required);

            CollectionAssert.AreEqual(new[] { "prefabName", "name", "position" }, tool.GetRequiredParameterNames());
        }

        [Test]
        public void RenameObjects_HasKeywordAndPrefix()
        {
            EditorToolDefinition tool = EditorToolDefinitions.Find(EditorToolDefinitions.RenameObjects);

            Assert.AreEqual(2, tool.Parameters.Count);
            Assert.AreEqual("keyword", tool.Parameters[0].Name);
            Assert.AreEqual("string", tool.Parameters[0].Type);
            Assert.AreEqual("prefix", tool.Parameters[1].Name);
            Assert.AreEqual("string", tool.Parameters[1].Type);
            CollectionAssert.AreEqual(new[] { "keyword", "prefix" }, tool.GetRequiredParameterNames());
        }

        [Test]
        public void SetProperty_HasNamePropertyValue_WithPropertyEnum()
        {
            EditorToolDefinition tool = EditorToolDefinitions.Find(EditorToolDefinitions.SetProperty);

            Assert.AreEqual(3, tool.Parameters.Count);
            Assert.AreEqual("name", tool.Parameters[0].Name);
            Assert.AreEqual("string", tool.Parameters[0].Type);
            Assert.AreEqual("property", tool.Parameters[1].Name);
            Assert.AreEqual("string", tool.Parameters[1].Type);
            Assert.AreEqual("value", tool.Parameters[2].Name);
            Assert.AreEqual("string", tool.Parameters[2].Type);

            ToolParameter property = tool.FindParameter("property");
            CollectionAssert.AreEqual(EditorToolDefinitions.SetPropertyNames, property.EnumValues);
            Assert.AreEqual(13, property.EnumValues.Length);
            CollectionAssert.Contains(property.EnumValues, "active");
            CollectionAssert.Contains(property.EnumValues, "static");
            CollectionAssert.Contains(property.EnumValues, "position.x");
            CollectionAssert.Contains(property.EnumValues, "localScale.z");
            CollectionAssert.AreEqual(new[] { "name", "property", "value" }, tool.GetRequiredParameterNames());
        }

        [Test]
        public void AddComponent_HasNameAndComponent()
        {
            EditorToolDefinition tool = EditorToolDefinitions.Find(EditorToolDefinitions.AddComponent);

            Assert.AreEqual(2, tool.Parameters.Count);
            Assert.AreEqual("name", tool.Parameters[0].Name);
            Assert.AreEqual("string", tool.Parameters[0].Type);
            Assert.AreEqual("component", tool.Parameters[1].Name);
            Assert.AreEqual("string", tool.Parameters[1].Type);
            CollectionAssert.AreEqual(new[] { "name", "component" }, tool.GetRequiredParameterNames());
        }

        [Test]
        public void Descriptions_AreClearEnoughForModelSelection()
        {
            EditorToolDefinition create = EditorToolDefinitions.Find(EditorToolDefinitions.CreateObject);
            EditorToolDefinition rename = EditorToolDefinitions.Find(EditorToolDefinitions.RenameObjects);
            EditorToolDefinition setProperty = EditorToolDefinitions.Find(EditorToolDefinitions.SetProperty);
            EditorToolDefinition addComponent = EditorToolDefinitions.Find(EditorToolDefinitions.AddComponent);

            Assert.GreaterOrEqual(create.Description.Length, 40);
            Assert.GreaterOrEqual(rename.Description.Length, 40);
            Assert.GreaterOrEqual(setProperty.Description.Length, 40);
            Assert.GreaterOrEqual(addComponent.Description.Length, 40);

            StringAssert.Contains("场景", create.Description);
            StringAssert.Contains("Cube", create.Description);
            StringAssert.Contains("前缀", rename.Description);
            StringAssert.Contains("Cube", rename.Description);
            StringAssert.Contains("static", setProperty.Description);
            StringAssert.Contains("组件", addComponent.Description);
            StringAssert.Contains("Rigidbody", addComponent.Description);
        }

        [Test]
        public void AllParameters_HaveNonEmptyDescriptions()
        {
            for (int i = 0; i < EditorToolDefinitions.All.Length; i++)
            {
                EditorToolDefinition tool = EditorToolDefinitions.All[i];
                Assert.IsFalse(string.IsNullOrWhiteSpace(tool.Description), tool.Name + " 缺少工具说明");
                for (int j = 0; j < tool.Parameters.Count; j++)
                {
                    ToolParameter parameter = tool.Parameters[j];
                    Assert.IsFalse(
                        string.IsNullOrWhiteSpace(parameter.Description),
                        tool.Name + "." + parameter.Name + " 缺少参数说明");
                }
            }
        }

        [Test]
        public void BuildToolsJson_IsCompactSingleLineWithFourFunctions()
        {
            string json = EditorToolDefinitions.BuildToolsJson();

            Assert.IsTrue(json.StartsWith("[", StringComparison.Ordinal));
            Assert.IsTrue(json.EndsWith("]", StringComparison.Ordinal));
            Assert.IsFalse(json.Contains("\n"), "紧凑版不应包含换行");
            Assert.AreEqual(4, CountOccurrences(json, "\"type\":\"function\""));
            Assert.AreEqual(4, CountOccurrences(json, "\"parameters\":{"));
            Assert.AreEqual(0, CountOccurrences(json, "\\n"), "说明文字里不应有未转义换行");
        }

        [Test]
        public void BuildToolsJson_ContainsExpectedNamesAndRequiredArrays()
        {
            string json = EditorToolDefinitions.BuildToolsJson();

            StringAssert.Contains("\"name\":\"create_object\"", json);
            StringAssert.Contains("\"name\":\"rename_objects\"", json);
            StringAssert.Contains("\"name\":\"set_property\"", json);
            StringAssert.Contains("\"name\":\"add_component\"", json);

            StringAssert.Contains("\"required\":[\"prefabName\",\"name\",\"position\"]", json);
            StringAssert.Contains("\"required\":[\"keyword\",\"prefix\"]", json);
            StringAssert.Contains("\"required\":[\"name\",\"property\",\"value\"]", json);
            StringAssert.Contains("\"required\":[\"name\",\"component\"]", json);
        }

        [Test]
        public void BuildToolsJson_ContainsPositionArrayConstraints()
        {
            string json = EditorToolDefinitions.BuildToolsJson();

            StringAssert.Contains("\"position\":{\"type\":\"array\"", json);
            StringAssert.Contains("\"items\":{\"type\":\"number\"}", json);
            StringAssert.Contains("\"minItems\":3", json);
            StringAssert.Contains("\"maxItems\":3", json);
        }

        [Test]
        public void BuildToolsJson_ContainsPropertyEnumValues()
        {
            string json = EditorToolDefinitions.BuildToolsJson();

            StringAssert.Contains(
                "\"enum\":[\"active\",\"static\",\"tag\",\"layer\",\"position.x\",\"position.y\",\"position.z\"," +
                "\"rotation.x\",\"rotation.y\",\"rotation.z\",\"localScale.x\",\"localScale.y\",\"localScale.z\"]",
                json);
        }

        [Test]
        public void BuildToolsJsonPretty_HasIndentationAndNewlines()
        {
            string pretty = EditorToolDefinitions.BuildToolsJson(pretty: true);

            StringAssert.Contains("\n  {\n    \"type\": \"function\",\n    \"function\": {\n      \"name\": \"create_object\",", pretty);
            StringAssert.Contains("\n      \"parameters\": {\n        \"type\": \"object\",", pretty);
            StringAssert.Contains("\n        \"required\": [\n          \"keyword\",\n          \"prefix\"\n        ]\n      }\n    }\n  }", pretty);
            StringAssert.Contains("\"name\": \"add_component\"", pretty);
            Assert.IsFalse(pretty.EndsWith("\n", StringComparison.Ordinal), "缩进版本身不带末尾换行（文件版才补）");
        }

        [Test]
        public void BuildToolsJsonFileContent_EndsWithSingleNewline()
        {
            string content = EditorToolDefinitions.BuildToolsJsonFileContent();

            Assert.IsTrue(content.EndsWith("]\n", StringComparison.Ordinal));
            Assert.IsFalse(content.EndsWith("\n\n", StringComparison.Ordinal));
            Assert.AreEqual(EditorToolDefinitions.BuildToolsJson(pretty: true) + "\n", content);
        }

        [Test]
        public void EscapeJsonString_EscapesQuotesBackslashesAndControlChars()
        {
            Assert.AreEqual(string.Empty, EditorToolDefinitions.EscapeJsonString(null));
            Assert.AreEqual(string.Empty, EditorToolDefinitions.EscapeJsonString(string.Empty));
            Assert.AreEqual("a\\\"b\\\\c\\nd\\te", EditorToolDefinitions.EscapeJsonString("a\"b\\c\nd\te"));
            Assert.AreEqual("\\u0001", EditorToolDefinitions.EscapeJsonString("\u0001"));
            Assert.AreEqual("中文「引号」", EditorToolDefinitions.EscapeJsonString("中文「引号」"));
        }

        [Test]
        public void ToolsJsonFile_MatchesDefinitions()
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string path = Path.Combine(projectRoot, "tools.json");

            Assert.IsTrue(File.Exists(path), "仓库根目录缺少 tools.json：" + path);
            string actual = File.ReadAllText(path, Encoding.UTF8);
            Assert.AreEqual(EditorToolDefinitions.BuildToolsJsonFileContent(), actual);
        }

        [Test]
        public void EditorToolDefinition_RejectsEmptyNameOrDescription()
        {
            Assert.Throws<ArgumentException>(() => new EditorToolDefinition(string.Empty, "说明"));
            Assert.Throws<ArgumentException>(() => new EditorToolDefinition("tool", "  "));
        }

        [Test]
        public void EditorToolDefinition_RejectsDuplicateParameterNames()
        {
            Assert.Throws<ArgumentException>(() => new EditorToolDefinition(
                "tool",
                "说明",
                ToolParameter.String("name", "第一个"),
                ToolParameter.String("name", "第二个")));
        }

        [Test]
        public void ToolParameter_FactoriesValidateInputs()
        {
            Assert.Throws<ArgumentException>(() => ToolParameter.String("x", "  "));
            Assert.Throws<ArgumentException>(() => ToolParameter.EnumString("x", "说明", null));
            Assert.Throws<ArgumentException>(() => ToolParameter.EnumString("x", "说明", Array.Empty<string>()));
            Assert.Throws<ArgumentOutOfRangeException>(() => ToolParameter.NumberArray("x", "说明", 0));
        }
    }
}
