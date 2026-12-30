using System.Collections.Generic;
using NUnit.Framework;
using UnityAiAssistant.Editor.Core;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>
    /// W5-01：生成脚本解析器（GeneratedScriptParser）与结果类型（GeneratedScriptResult）的纯逻辑测试——
    /// 代码提取（围栏 / 裸代码 / 多代码块 / 空回复）、类名识别、保存路径计算、五项检查（using / UnityEngine /
    /// UnityEditor / [MenuItem] / 无占位符）、以及窗口与 Console 的摘要 / 检查清单 / 日志 / 复制文案。
    /// 生成的脚本能否在 Unity 里真正编译需人工保存后验收（W5-02 起）；本类只覆盖解析与文案。
    /// </summary>
    public class GeneratedScriptParserTests
    {
        private const string GoodScript =
            "using System.Collections.Generic;\n" +
            "using UnityEditor;\n" +
            "using UnityEngine;\n" +
            "\n" +
            "public static class BatchRenameTool\n" +
            "{\n" +
            "    [MenuItem(\"Tools/批量给选中物体加前缀\")]\n" +
            "    public static void RenameSelected()\n" +
            "    {\n" +
            "        Debug.Log(\"done\");\n" +
            "    }\n" +
            "}";

        private static GeneratedScriptResult ParseGood()
        {
            return GeneratedScriptParser.Parse("```csharp\n" + GoodScript + "\n```");
        }

        // ---------- 解析成功路径 ----------

        [Test]
        public void Parse_GoodFencedScript_ExtractsClassSavePathAndChecks()
        {
            string reply = "下面是可以直接使用的编辑脚本：\n\n```csharp\n" + GoodScript + "\n```\n\n说明：菜单在 Tools 下。";

            GeneratedScriptResult result = GeneratedScriptParser.Parse(reply);

            Assert.IsTrue(result.IsSuccess, "应解析成功，失败原因：" + result.Error);
            Assert.AreEqual("BatchRenameTool", result.ClassName);
            Assert.AreEqual("Assets/Editor/Generated/BatchRenameTool.cs", result.SavePath);
            Assert.AreEqual(GoodScript, result.Code);
            Assert.AreEqual(12, result.LineCount);
            Assert.AreEqual(GoodScript.Length, result.CharCount);
            Assert.IsTrue(result.HasUsing);
            Assert.IsTrue(result.HasUnityEngineUsing);
            Assert.IsTrue(result.HasUnityEditorUsing);
            Assert.IsTrue(result.HasMenuItem);
            Assert.IsFalse(result.HasPlaceholder);
            Assert.AreEqual(0, result.PlaceholderHits.Count);
            Assert.IsTrue(result.PassesChecks);
            Assert.AreEqual(0, result.FailedCheckCount);
            Assert.AreEqual(reply, result.RawText);
        }

        [Test]
        public void Parse_CSharpLanguageAliases_AreAccepted()
        {
            GeneratedScriptResult cs = GeneratedScriptParser.Parse("```cs\n" + GoodScript + "\n```");
            GeneratedScriptResult csharp = GeneratedScriptParser.Parse("```C#\n" + GoodScript + "\n```");

            Assert.AreEqual("BatchRenameTool", cs.ClassName);
            Assert.AreEqual("BatchRenameTool", csharp.ClassName);
        }

        [Test]
        public void Parse_BareCodeWithoutFence_StillParses()
        {
            GeneratedScriptResult result = GeneratedScriptParser.Parse(GoodScript);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.AreEqual("BatchRenameTool", result.ClassName);
            Assert.AreEqual(GoodScript, result.Code);
        }

        [Test]
        public void Parse_PrefersCSharpBlockContainingClassAmongMultipleFences()
        {
            string reply = "目录结构先看一眼：\n\n```bash\necho hello\n```\n\n脚本如下：\n\n```csharp\n" + GoodScript + "\n```";

            GeneratedScriptResult result = GeneratedScriptParser.Parse(reply);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.AreEqual(GoodScript, result.Code);
            Assert.IsFalse(result.Code.Contains("echo hello"));
        }

        [Test]
        public void Parse_HandlesCrlfAndTrimsBlankLines()
        {
            string reply = "```csharp\r\n\r\n" + GoodScript.Replace("\n", "\r\n") + "\r\n\r\n```";

            GeneratedScriptResult result = GeneratedScriptParser.Parse(reply);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.AreEqual(GoodScript, result.Code);
            Assert.IsFalse(result.Code.Contains("\r"));
            Assert.AreEqual(12, result.LineCount);
        }

        [Test]
        public void Parse_ExtractsPublicClassWithModifiersAndBaseList()
        {
            string code =
                "using UnityEngine;\nusing UnityEditor;\npublic sealed class MyTool : EditorWindow\n{\n" +
                "    [MenuItem(\"Tools/My Tool\")]\n    private static void Open() {}\n}";

            GeneratedScriptResult result = GeneratedScriptParser.Parse(code);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.AreEqual("MyTool", result.ClassName);
            Assert.AreEqual("Assets/Editor/Generated/MyTool.cs", result.SavePath);
        }

        [Test]
        public void Parse_ExtractsNonPublicClass_WhenNoPublicClassFound()
        {
            string code =
                "using UnityEngine;\nusing UnityEditor;\ninternal static class Helper\n{\n" +
                "    [MenuItem(\"Tools/Helper\")]\n    public static void Run() {}\n}";

            GeneratedScriptResult result = GeneratedScriptParser.Parse(code);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.AreEqual("Helper", result.ClassName);
            Assert.AreEqual("Assets/Editor/Generated/Helper.cs", result.SavePath);
        }

        [Test]
        public void Parse_GenericClass_CapturesNameWithoutTypeParameters()
        {
            string code =
                "using UnityEngine;\nusing UnityEditor;\npublic class Box<T>\n{\n" +
                "    [MenuItem(\"Tools/Box\")]\n    public static void Run() {}\n}";

            GeneratedScriptResult result = GeneratedScriptParser.Parse(code);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.AreEqual("Box", result.ClassName);
            Assert.AreEqual("Assets/Editor/Generated/Box.cs", result.SavePath);
        }

        // ---------- 解析失败 / 降级 ----------

        [Test]
        public void Parse_EmptyNullOrWhitespace_ReturnsNoContentFailure()
        {
            GeneratedScriptResult empty = GeneratedScriptParser.Parse(string.Empty);
            GeneratedScriptResult nullReply = GeneratedScriptParser.Parse(null);
            GeneratedScriptResult whitespace = GeneratedScriptParser.Parse("   \n\t  ");

            Assert.IsFalse(empty.IsSuccess);
            Assert.IsFalse(nullReply.IsSuccess);
            Assert.IsFalse(whitespace.IsSuccess);
            Assert.AreEqual("模型没有返回可用的脚本内容", empty.Error);
            Assert.AreEqual("模型没有返回可用的脚本内容", nullReply.Error);
            Assert.AreEqual(string.Empty, nullReply.RawText);
            Assert.AreEqual(string.Empty, empty.SavePath);
            Assert.IsFalse(empty.PassesChecks);
        }

        [Test]
        public void Parse_EmptyCodeBlock_ReturnsNoContentFailure()
        {
            GeneratedScriptResult result = GeneratedScriptParser.Parse("```csharp\n```\n");

            Assert.IsFalse(result.IsSuccess);
            Assert.AreEqual("模型没有返回可用的脚本内容", result.Error);
        }

        [Test]
        public void Parse_ReplyWithoutFenceOrClass_ReturnsNoContentFailure()
        {
            GeneratedScriptResult result = GeneratedScriptParser.Parse("抱歉，这个需求无法实现。");

            Assert.IsFalse(result.IsSuccess);
            Assert.AreEqual("模型没有返回可用的脚本内容", result.Error);
            Assert.AreEqual("抱歉，这个需求无法实现。", result.RawText);
        }

        [Test]
        public void Parse_FencedCodeWithoutClass_ReturnsClassNotFoundFailure()
        {
            GeneratedScriptResult result = GeneratedScriptParser.Parse("```csharp\nusing UnityEngine;\nDebug.Log(\"hi\");\n```");

            Assert.IsFalse(result.IsSuccess);
            StringAssert.Contains("class 声明", result.Error);
            StringAssert.Contains("无法确定类名与保存路径", result.Error);
            Assert.AreEqual(string.Empty, result.ClassName);
            Assert.AreEqual(string.Empty, result.SavePath);
        }

        // ---------- 检查项 ----------

        [Test]
        public void Parse_MissingUnityEditorUsing_FailsOneCheck()
        {
            string code =
                "using UnityEngine;\npublic static class X\n{\n" +
                "    [MenuItem(\"Tools/X\")]\n    public static void Run() {}\n}";

            GeneratedScriptResult result = GeneratedScriptParser.Parse(code);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.IsTrue(result.HasUsing);
            Assert.IsTrue(result.HasUnityEngineUsing);
            Assert.IsFalse(result.HasUnityEditorUsing);
            Assert.IsTrue(result.HasMenuItem);
            Assert.IsFalse(result.PassesChecks);
            Assert.AreEqual(1, result.FailedCheckCount);
            StringAssert.Contains("✗ 缺少 using UnityEditor;", GeneratedScriptParser.FormatChecklist(result));
        }

        [Test]
        public void Parse_MissingMenuItem_FailsOneCheck()
        {
            string code =
                "using UnityEditor;\nusing UnityEngine;\npublic static class NoMenu\n{\n" +
                "    public static void Run() {}\n}";

            GeneratedScriptResult result = GeneratedScriptParser.Parse(code);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.IsFalse(result.HasMenuItem);
            Assert.IsFalse(result.PassesChecks);
            Assert.AreEqual(1, result.FailedCheckCount);
        }

        [Test]
        public void Parse_NoUsing_FailsFourChecks()
        {
            string code = "public static class Bare\n{\n    public static void Run() {}\n}";

            GeneratedScriptResult result = GeneratedScriptParser.Parse(code);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.IsFalse(result.HasUsing);
            Assert.IsFalse(result.HasUnityEngineUsing);
            Assert.IsFalse(result.HasUnityEditorUsing);
            Assert.IsFalse(result.HasMenuItem);
            Assert.IsFalse(result.HasPlaceholder);
            Assert.AreEqual(4, result.FailedCheckCount);
            Assert.IsFalse(result.PassesChecks);
        }

        [Test]
        public void Parse_DetectsTodoPlaceholder()
        {
            string code =
                "using UnityEngine;\nusing UnityEditor;\npublic static class TodoTool\n{\n" +
                "    // TODO: 实现\n    [MenuItem(\"Tools/Todo\")]\n    public static void Run() {}\n}";

            GeneratedScriptResult result = GeneratedScriptParser.Parse(code);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.IsTrue(result.HasPlaceholder);
            Assert.AreEqual(1, result.PlaceholderHits.Count);
            StringAssert.Contains("TODO ×1", result.PlaceholderHits[0]);
            Assert.IsFalse(result.PassesChecks);
            Assert.AreEqual(1, result.FailedCheckCount);
        }

        [Test]
        public void Parse_DetectsNotImplementedExceptionPlaceholder()
        {
            string code =
                "using UnityEngine;\nusing UnityEditor;\npublic static class StubTool\n{\n" +
                "    [MenuItem(\"Tools/Stub\")]\n    public static void Run()\n    {\n" +
                "        throw new NotImplementedException();\n    }\n}";

            GeneratedScriptResult result = GeneratedScriptParser.Parse(code);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.IsTrue(result.HasPlaceholder);
            Assert.AreEqual(1, result.PlaceholderHits.Count);
            StringAssert.Contains("NotImplementedException ×1", result.PlaceholderHits[0]);
        }

        [Test]
        public void Parse_DetectsEllipsisCommentPlaceholder()
        {
            string code =
                "using UnityEngine;\nusing UnityEditor;\npublic static class EllipsisTool\n{\n" +
                "    [MenuItem(\"Tools/E\")]\n    public static void Run()\n    {\n        // ...\n    }\n}";

            GeneratedScriptResult result = GeneratedScriptParser.Parse(code);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.IsTrue(result.HasPlaceholder);
            Assert.AreEqual(1, result.PlaceholderHits.Count);
            StringAssert.Contains("省略占位 ×1", result.PlaceholderHits[0]);
        }

        [Test]
        public void Parse_DetectsPlaceholderComment()
        {
            string code =
                "using UnityEngine;\nusing UnityEditor;\npublic static class PlaceholderTool\n{\n" +
                "    [MenuItem(\"Tools/P\")]\n    public static void Run()\n    {\n        // 占位\n    }\n}";

            GeneratedScriptResult result = GeneratedScriptParser.Parse(code);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.IsTrue(result.HasPlaceholder);
            Assert.AreEqual(1, result.PlaceholderHits.Count);
            StringAssert.Contains("占位注释 ×1", result.PlaceholderHits[0]);
        }

        [Test]
        public void Parse_MultiplePlaceholders_CountsAllHits()
        {
            string code =
                "using UnityEngine;\nusing UnityEditor;\npublic static class ManyTool\n{\n" +
                "    // TODO: 补全\n    // ...\n    [MenuItem(\"Tools/Many\")]\n    public static void Run()\n    {\n" +
                "        throw new NotImplementedException(); // 占位\n    }\n}";

            GeneratedScriptResult result = GeneratedScriptParser.Parse(code);

            Assert.IsTrue(result.IsSuccess, result.Error);
            Assert.IsTrue(result.HasPlaceholder);
            Assert.AreEqual(4, result.PlaceholderHits.Count);
            string joined = string.Join("、", new List<string>(result.PlaceholderHits).ToArray());
            StringAssert.Contains("TODO ×1", joined);
            StringAssert.Contains("NotImplementedException ×1", joined);
            StringAssert.Contains("省略占位 ×1", joined);
            StringAssert.Contains("占位注释 ×1", joined);
            Assert.AreEqual(1, result.FailedCheckCount);

            string checklist = GeneratedScriptParser.FormatChecklist(result);
            StringAssert.Contains("✗ 发现占位符：", checklist);
            StringAssert.Contains("TODO ×1", checklist);
        }

        // ---------- 保存路径 ----------

        [Test]
        public void BuildSavePath_ValidClassName_ReturnsEditorGeneratedPath()
        {
            Assert.AreEqual("Assets/Editor/Generated/BatchRenameTool.cs", GeneratedScriptParser.BuildSavePath("BatchRenameTool"));
            Assert.AreEqual("Assets/Editor/Generated/_Tool2.cs", GeneratedScriptParser.BuildSavePath("_Tool2"));
        }

        [Test]
        public void BuildSavePath_InvalidOrUnsafeClassName_ReturnsEmpty()
        {
            Assert.AreEqual(string.Empty, GeneratedScriptParser.BuildSavePath(null));
            Assert.AreEqual(string.Empty, GeneratedScriptParser.BuildSavePath("   "));
            Assert.AreEqual(string.Empty, GeneratedScriptParser.BuildSavePath("../Evil"));
            Assert.AreEqual(string.Empty, GeneratedScriptParser.BuildSavePath("Bad-Name"));
            Assert.AreEqual(string.Empty, GeneratedScriptParser.BuildSavePath("123Tool"));
            Assert.AreEqual(string.Empty, GeneratedScriptParser.BuildSavePath("Bad Name"));
        }

        // ---------- 窗口 / 日志文案 ----------

        [Test]
        public void FormatChecklist_AllPassed_ListsFivePassedItems()
        {
            string checklist = GeneratedScriptParser.FormatChecklist(ParseGood());
            string[] lines = checklist.Split('\n');

            Assert.AreEqual(5, lines.Length);
            foreach (string line in lines)
            {
                StringAssert.StartsWith("✓ ", line);
            }

            StringAssert.Contains("含 using 语句", checklist);
            StringAssert.Contains("含 using UnityEngine;", checklist);
            StringAssert.Contains("含 using UnityEditor;", checklist);
            StringAssert.Contains("含 [MenuItem] 菜单入口", checklist);
            StringAssert.Contains("无占位符", checklist);
        }

        [Test]
        public void FormatChecklist_WithIssues_MarksFailedItems()
        {
            string code =
                "using UnityEngine;\nusing UnityEditor;\npublic static class TodoTool\n{\n" +
                "    // TODO: 实现\n    public static void Run() {}\n}";
            GeneratedScriptResult result = GeneratedScriptParser.Parse(code);

            string checklist = GeneratedScriptParser.FormatChecklist(result);

            Assert.AreEqual(2, result.FailedCheckCount);
            StringAssert.Contains("✓ 含 using 语句", checklist);
            StringAssert.Contains("✗ 未找到 [MenuItem] 菜单入口（无法从菜单调用）", checklist);
            StringAssert.Contains("✗ 发现占位符：TODO ×1", checklist);
        }

        [Test]
        public void FormatChecklist_NullOrFailure_ReturnsEmpty()
        {
            Assert.AreEqual(string.Empty, GeneratedScriptParser.FormatChecklist(null));
            Assert.AreEqual(string.Empty, GeneratedScriptParser.FormatChecklist(GeneratedScriptParser.Parse(string.Empty)));
        }

        [Test]
        public void FormatSummary_Success_ContainsClassPathStatsAndPassStatus()
        {
            string summary = GeneratedScriptParser.FormatSummary(ParseGood());

            StringAssert.Contains("类名：BatchRenameTool", summary);
            StringAssert.Contains("保存路径（W5-02 起才写入，当前不保存）：Assets/Editor/Generated/BatchRenameTool.cs", summary);
            StringAssert.Contains("12 行 / " + GoodScript.Length + " 字符", summary);
            StringAssert.Contains("检查全部通过", summary);
        }

        [Test]
        public void FormatSummary_WithFailedChecks_ReportsFailedCount()
        {
            string code = "public static class Bare\n{\n    public static void Run() {}\n}";

            string summary = GeneratedScriptParser.FormatSummary(GeneratedScriptParser.Parse(code));

            StringAssert.Contains("检查有 4 项未通过（见下方清单）", summary);
        }

        [Test]
        public void FormatSummary_NullAndFailure_ReturnPlaceholders()
        {
            Assert.AreEqual("（尚无生成结果）", GeneratedScriptParser.FormatSummary(null));

            GeneratedScriptResult failure = GeneratedScriptParser.Parse(string.Empty);
            StringAssert.StartsWith("解析失败：", GeneratedScriptParser.FormatSummary(failure));
            StringAssert.Contains(failure.Error, GeneratedScriptParser.FormatSummary(failure));
        }

        [Test]
        public void FormatExistingFileNote_ExistingAndMissing()
        {
            string note = GeneratedScriptParser.FormatExistingFileNote("Assets/Editor/Generated/BatchRenameTool.cs", true);

            StringAssert.Contains("项目中已存在同名脚本", note);
            StringAssert.Contains("Assets/Editor/Generated/BatchRenameTool.cs", note);
            StringAssert.Contains("W5-02 保存时会提示覆盖", note);
            Assert.AreEqual(string.Empty, GeneratedScriptParser.FormatExistingFileNote("Assets/Editor/Generated/BatchRenameTool.cs", false));
            Assert.AreEqual(string.Empty, GeneratedScriptParser.FormatExistingFileNote(string.Empty, true));
        }

        [Test]
        public void FormatParseLog_Success_ContainsClassSavePathAndNotSavedHint()
        {
            string log = GeneratedScriptParser.FormatParseLog(ParseGood());

            StringAssert.Contains("[AI 助手] 生成结果：解析成功", log);
            StringAssert.Contains("类名 BatchRenameTool", log);
            StringAssert.Contains("保存路径 Assets/Editor/Generated/BatchRenameTool.cs（仅显示，未保存）", log);
            StringAssert.Contains("检查全部通过", log);
            StringAssert.Contains("原始回复", log);
        }

        [Test]
        public void FormatParseLog_WithFailedChecks_ReportsFailedCountAndRawLength()
        {
            string code = "public static class Bare\n{\n    public static void Run() {}\n}";
            GeneratedScriptResult result = GeneratedScriptParser.Parse(code);

            string log = GeneratedScriptParser.FormatParseLog(result);

            StringAssert.Contains("检查未通过 4 项", log);
            StringAssert.Contains("原始回复 " + code.Length + " 字符", log);
        }

        [Test]
        public void FormatParseLog_Failure_ContainsReasonAndNoSavePath()
        {
            GeneratedScriptResult failure = GeneratedScriptParser.Parse(string.Empty);

            string log = GeneratedScriptParser.FormatParseLog(failure);

            StringAssert.Contains("脚本解析失败", log);
            StringAssert.Contains(failure.Error, log);
            StringAssert.Contains("未生成保存路径", log);
        }

        [Test]
        public void FormatParseLog_Null_ReturnsNotParsed()
        {
            Assert.AreEqual("[AI 助手] 生成结果：未解析。", GeneratedScriptParser.FormatParseLog(null));
        }

        [Test]
        public void FormatFallbackLog_ContainsErrorAndRawLength()
        {
            GeneratedScriptResult failure = GeneratedScriptParser.Parse("抱歉，无法实现。");

            string log = GeneratedScriptParser.FormatFallbackLog(failure);

            StringAssert.Contains("脚本解析失败（" + failure.Error + "）", log);
            StringAssert.Contains("未生成保存路径", log);
            StringAssert.Contains("原始回复 8 字符", log);
        }

        [Test]
        public void FormatOutputNotice_Success_ContainsSavePathAndResultAreaHint()
        {
            string notice = GeneratedScriptParser.FormatOutputNotice(ParseGood());

            StringAssert.Contains("[生成结果] 解析成功：类名 BatchRenameTool", notice);
            StringAssert.Contains("保存路径（W5-02 起才写入，当前不保存）Assets/Editor/Generated/BatchRenameTool.cs", notice);
            StringAssert.Contains("检查全部通过", notice);
            StringAssert.Contains("「脚本生成」区", notice);
        }

        [Test]
        public void FormatOutputNotice_WithFailedChecks_ListsFailedNames()
        {
            string code =
                "using UnityEngine;\npublic static class X\n{\n" +
                "    [MenuItem(\"Tools/X\")]\n    public static void Run() {}\n}";
            GeneratedScriptResult result = GeneratedScriptParser.Parse(code);

            string notice = GeneratedScriptParser.FormatOutputNotice(result);

            StringAssert.Contains("检查有 1 项未通过：缺少 using UnityEditor;", notice);
        }

        [Test]
        public void FormatOutputNotice_Failure_ContainsFallbackAndError()
        {
            GeneratedScriptResult failure = GeneratedScriptParser.Parse("抱歉，无法实现。");

            string notice = GeneratedScriptParser.FormatOutputNotice(failure);

            StringAssert.StartsWith("[降级显示] 生成的脚本解析失败", notice);
            StringAssert.Contains(failure.Error, notice);
            StringAssert.Contains("未生成保存路径", notice);
            StringAssert.Contains("可重试或手动检查", notice);
        }

        [Test]
        public void FormatOutputNotice_Null_ReturnsNotParsed()
        {
            Assert.AreEqual("[生成结果] 未解析。", GeneratedScriptParser.FormatOutputNotice(null));
        }

        [Test]
        public void FormatCopyScriptLog_SuccessAndFailure()
        {
            Assert.AreEqual(
                "[AI 助手] 已复制生成的脚本：BatchRenameTool（" + GoodScript.Length + " 字符）到剪贴板。",
                GeneratedScriptParser.FormatCopyScriptLog(ParseGood()));

            string failureLog = GeneratedScriptParser.FormatCopyScriptLog(GeneratedScriptParser.Parse(string.Empty));
            Assert.AreEqual("[AI 助手] 复制生成脚本失败：没有可复制的脚本。", failureLog);
            Assert.AreEqual("[AI 助手] 复制生成脚本失败：没有可复制的脚本。", GeneratedScriptParser.FormatCopyScriptLog(null));
        }

        [Test]
        public void FormatCopyStatus_SuccessAndFailure()
        {
            Assert.AreEqual(
                "已复制脚本 BatchRenameTool 到剪贴板（" + GoodScript.Length + " 字符）。",
                GeneratedScriptParser.FormatCopyStatus(ParseGood()));
            Assert.AreEqual("复制失败：没有可复制的脚本。", GeneratedScriptParser.FormatCopyStatus(null));
        }

        [Test]
        public void FormatGenerateRequestLog_ContainsRequirementCharsPromptCharsAndEstimate()
        {
            string requirement = "创建常用文件夹";
            string userMessage = ScriptGenerationPrompt.BuildUserMessage(requirement);

            string log = GeneratedScriptParser.FormatGenerateRequestLog("  " + requirement + "  ", userMessage);

            StringAssert.Contains("需求 7 字符", log);
            StringAssert.Contains("生成 System Prompt " + ScriptGenerationPrompt.System.Length.ToString("N0") + " 字符", log);
            StringAssert.Contains("user message " + userMessage.Length + " 字符", log);
            StringAssert.Contains("整条请求估算约", log);
        }

        [Test]
        public void FormatGenerateRequestLog_EmptyOrNullRequirement_ReportsNotSent()
        {
            string expected = "[AI 助手] 生成请求：需求为空，未发起请求。";

            Assert.AreEqual(expected, GeneratedScriptParser.FormatGenerateRequestLog("   ", "x"));
            Assert.AreEqual(expected, GeneratedScriptParser.FormatGenerateRequestLog(null, "x"));
        }

        [Test]
        public void FormatEmptyRequirementMessages_ContainInputBoxHints()
        {
            StringAssert.Contains("输入框", GeneratedScriptParser.FormatEmptyRequirementStatus());
            StringAssert.Contains("生成脚本", GeneratedScriptParser.FormatEmptyRequirementStatus());
            StringAssert.Contains("无法生成脚本", GeneratedScriptParser.FormatEmptyRequirementLog());
            StringAssert.Contains("输入框为空", GeneratedScriptParser.FormatEmptyRequirementLog());
        }

        // ---------- W5-01 修正：截断与代码完整性 ----------

        [Test]
        public void Parse_TruncatedByMaxTokens_ReturnsFailureAndKeepsRawText()
        {
            string reply = "```csharp\n" + GoodScript + "\n```";

            GeneratedScriptResult result = GeneratedScriptParser.Parse(reply, truncated: true);

            Assert.IsFalse(result.IsSuccess);
            StringAssert.Contains("max_tokens", result.Error);
            StringAssert.Contains("截断", result.Error);
            Assert.AreEqual(string.Empty, result.Code);
            Assert.AreEqual(string.Empty, result.SavePath);
            Assert.AreEqual(reply, result.RawText);
        }

        [Test]
        public void Parse_UnbalancedBraces_ReturnsIncompleteFailure()
        {
            string incomplete = GoodScript.Substring(0, GoodScript.Length - 1); // 去掉类结尾的 }

            GeneratedScriptResult result = GeneratedScriptParser.Parse("```csharp\n" + incomplete + "\n```");

            Assert.IsFalse(result.IsSuccess);
            StringAssert.Contains("大括号不匹配", result.Error);
            Assert.AreEqual(string.Empty, result.Code);
            Assert.AreEqual(string.Empty, result.SavePath);
        }

        [Test]
        public void Parse_BracesInsideStringsAndComments_DoNotBreakBalanceCheck()
        {
            string script =
                "using UnityEngine;\n" +
                "using UnityEditor;\n" +
                "public static class BraceTool\n" +
                "{\n" +
                "    [MenuItem(\"Tools/括号测试\")]\n" +
                "    public static void Run()\n" +
                "    {\n" +
                "        string open = \"{\";\n" +
                "        string close = \"}\";\n" +
                "        char c = '{';\n" +
                "        // 注释里的 { 和 } 不影响括号配对\n" +
                "        /* 块注释 } { */\n" +
                "        Debug.Log(open + close + c);\n" +
                "    }\n" +
                "}";

            GeneratedScriptResult result = GeneratedScriptParser.Parse(script);

            Assert.IsTrue(result.IsSuccess, "应解析成功，失败原因：" + result.Error);
            Assert.AreEqual("BraceTool", result.ClassName);
        }

        [Test]
        public void HasBalancedBraces_DetectsUnbalancedAndNegativeDepth()
        {
            Assert.IsTrue(GeneratedScriptParser.HasBalancedBraces("class A { void M() { } }"));
            Assert.IsFalse(GeneratedScriptParser.HasBalancedBraces("class A { void M() { }"));
            Assert.IsFalse(GeneratedScriptParser.HasBalancedBraces("class A { } }"));
            Assert.IsFalse(GeneratedScriptParser.HasBalancedBraces(string.Empty));
        }
    }
}
