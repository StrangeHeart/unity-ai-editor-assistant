using System;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityAiAssistant.Editor.Core;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>
    /// W5-02：生成脚本落盘（GeneratedScriptWriter）测试——在临时项目根目录下验证：
    /// 目录护栏（只允许 Assets/Editor/Generated/{合法类名}.cs，越界 / 绝对路径 / 子目录 / 非法文件名全部拒绝）、
    /// 新建保存（自动建目录、UTF-8 无 BOM、末尾换行）、同名文件不覆盖拒绝、显式允许覆盖后替换、
    /// 解析失败结果拒绝，以及确认框 / 状态 / Console 日志文案。
    /// </summary>
    public class GeneratedScriptWriterTests
    {
        private const string GoodCode =
            "using UnityEngine;\n" +
            "using UnityEditor;\n" +
            "public static class BatchRenameTool\n" +
            "{\n" +
            "    [MenuItem(\"Tools/批量加前缀\")]\n" +
            "    public static void Run()\n" +
            "    {\n" +
            "        Debug.Log(\"done\");\n" +
            "    }\n" +
            "}";

        private const string GoodSavePath = "Assets/Editor/Generated/BatchRenameTool.cs";

        private static GeneratedScriptResult ParseGood()
        {
            return GeneratedScriptParser.Parse("```csharp\n" + GoodCode + "\n```");
        }

        private static string CreateTempRoot()
        {
            string root = Path.GetFullPath(
                Path.Combine(Path.GetTempPath(), "UnityAiAssistantTests", Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(root);
            return root;
        }

        private static void DeleteTempRoot(string root)
        {
            try
            {
                if (!string.IsNullOrEmpty(root) && Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
            catch (Exception)
            {
                // 清理临时目录失败不影响测试结论。
            }
        }

        // ---------- 目录护栏 ----------

        [Test]
        public void InspectTarget_ValidPath_ResolvesUnderGeneratedFolder()
        {
            string root = CreateTempRoot();
            try
            {
                bool ok = GeneratedScriptWriter.InspectTarget(root, GoodSavePath, out string fullPath, out bool exists, out string error);

                Assert.IsTrue(ok, error);
                Assert.AreEqual(string.Empty, error);
                Assert.IsFalse(exists);
                Assert.AreEqual(
                    Path.GetFullPath(Path.Combine(root, "Assets", "Editor", "Generated", "BatchRenameTool.cs")),
                    fullPath);
            }
            finally
            {
                DeleteTempRoot(root);
            }
        }

        [Test]
        public void InspectTarget_ExistingFile_ReportsExistsTrue()
        {
            string root = CreateTempRoot();
            try
            {
                string dir = Path.Combine(root, "Assets", "Editor", "Generated");
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "BatchRenameTool.cs"), "old");

                bool ok = GeneratedScriptWriter.InspectTarget(root, GoodSavePath, out _, out bool exists, out string error);

                Assert.IsTrue(ok, error);
                Assert.IsTrue(exists);
            }
            finally
            {
                DeleteTempRoot(root);
            }
        }

        [Test]
        public void InspectTarget_OutsideAllowedFolder_IsRejected()
        {
            string root = CreateTempRoot();
            try
            {
                string[] rejected =
                {
                    "Assets/Editor/OtherTool.cs",
                    "Assets/Scripts/BatchRenameTool.cs",
                    "Assets/Editor/GeneratedX/BatchRenameTool.cs",
                    "Assets/Editor/Generated/Sub/BatchRenameTool.cs",
                    "Assets/Editor/Generated/../OtherTool.cs",
                    "Assets/Editor/Generated/../../Evil.cs",
                    "../Evil.cs",
                    "Evil.cs",
                    "/Assets/Editor/Generated/BatchRenameTool.cs",
                    "C:/Assets/Editor/Generated/BatchRenameTool.cs",
                    "Assets\\Editor\\Other\\BatchRenameTool.cs"
                };

                foreach (string path in rejected)
                {
                    bool ok = GeneratedScriptWriter.InspectTarget(root, path, out string fullPath, out _, out string error);

                    Assert.IsFalse(ok, "应拒绝越界路径：" + path);
                    Assert.IsNotEmpty(error, "拒绝时应给出中文原因：" + path);
                    Assert.AreEqual(string.Empty, fullPath, "拒绝时不应输出完整路径：" + path);
                }
            }
            finally
            {
                DeleteTempRoot(root);
            }
        }

        [Test]
        public void InspectTarget_InvalidFileNameOrExtension_IsRejected()
        {
            string root = CreateTempRoot();
            try
            {
                string[] rejected =
                {
                    "Assets/Editor/Generated/BatchRenameTool.txt",
                    "Assets/Editor/Generated/BatchRenameTool",
                    "Assets/Editor/Generated/Bad-Name.cs",
                    "Assets/Editor/Generated/Bad Name.cs",
                    "Assets/Editor/Generated/123Tool.cs",
                    "Assets/Editor/Generated/.cs",
                    "Assets/Editor/Generated/..cs",
                    "Assets/Editor/Generated/A.cs:stream",
                    "Assets/Editor/Generated//BatchRenameTool.cs",
                    "Assets/Editor/Generated/./BatchRenameTool.cs"
                };

                foreach (string path in rejected)
                {
                    bool ok = GeneratedScriptWriter.InspectTarget(root, path, out _, out _, out string error);

                    Assert.IsFalse(ok, "应拒绝非法文件名：" + path);
                    Assert.IsNotEmpty(error);
                }
            }
            finally
            {
                DeleteTempRoot(root);
            }
        }

        [Test]
        public void InspectTarget_EmptyInputs_AreRejected()
        {
            string root = CreateTempRoot();
            try
            {
                Assert.IsFalse(GeneratedScriptWriter.InspectTarget(null, GoodSavePath, out _, out _, out string error1));
                StringAssert.Contains("项目根目录为空", error1);
                Assert.IsFalse(GeneratedScriptWriter.InspectTarget("   ", GoodSavePath, out _, out _, out string error2));
                StringAssert.Contains("项目根目录为空", error2);
                Assert.IsFalse(GeneratedScriptWriter.InspectTarget(root, null, out _, out _, out string error3));
                StringAssert.Contains("保存路径为空", error3);
                Assert.IsFalse(GeneratedScriptWriter.InspectTarget(root, "   ", out _, out _, out string error4));
                StringAssert.Contains("保存路径为空", error4);
            }
            finally
            {
                DeleteTempRoot(root);
            }
        }

        [Test]
        public void InspectTarget_BackslashSeparators_AreNormalizedWithinAllowedFolder()
        {
            string root = CreateTempRoot();
            try
            {
                bool ok = GeneratedScriptWriter.InspectTarget(
                    root,
                    "Assets\\Editor\\Generated\\BatchRenameTool.cs",
                    out string fullPath,
                    out _,
                    out string error);

                Assert.IsTrue(ok, error);
                Assert.AreEqual(
                    Path.GetFullPath(Path.Combine(root, "Assets", "Editor", "Generated", "BatchRenameTool.cs")),
                    fullPath);
            }
            finally
            {
                DeleteTempRoot(root);
            }
        }

        // ---------- 写盘 ----------

        [Test]
        public void TrySave_NewFile_CreatesDirectoryAndWritesUtf8NoBomWithTrailingNewline()
        {
            string root = CreateTempRoot();
            try
            {
                GeneratedScriptResult result = ParseGood();

                bool saved = GeneratedScriptWriter.TrySave(root, result, false, out string fullPath, out string error);

                Assert.IsTrue(saved, error);
                Assert.AreEqual(string.Empty, error);
                Assert.AreEqual(
                    Path.GetFullPath(Path.Combine(root, "Assets", "Editor", "Generated", "BatchRenameTool.cs")),
                    fullPath);
                Assert.IsTrue(File.Exists(fullPath));

                string written = File.ReadAllText(fullPath, Encoding.UTF8);
                Assert.AreEqual(GoodCode + "\n", written);

                byte[] bytes = File.ReadAllBytes(fullPath);
                bool hasBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
                Assert.IsFalse(hasBom, "生成的 .cs 应为 UTF-8 无 BOM，避免编译器 / 编辑器误读首字符。");
            }
            finally
            {
                DeleteTempRoot(root);
            }
        }

        [Test]
        public void TrySave_ExistingFileWithoutOverwrite_IsRejectedAndContentKept()
        {
            string root = CreateTempRoot();
            try
            {
                string dir = Path.Combine(root, "Assets", "Editor", "Generated");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "BatchRenameTool.cs");
                File.WriteAllText(path, "// 原有内容\n");

                bool saved = GeneratedScriptWriter.TrySave(root, ParseGood(), false, out string fullPath, out string error);

                Assert.IsFalse(saved);
                Assert.AreEqual(string.Empty, fullPath);
                StringAssert.Contains("目标文件已存在", error);
                Assert.AreEqual("// 原有内容\n", File.ReadAllText(path));
            }
            finally
            {
                DeleteTempRoot(root);
            }
        }

        [Test]
        public void TrySave_ExistingFileWithOverwrite_ReplacesContent()
        {
            string root = CreateTempRoot();
            try
            {
                string dir = Path.Combine(root, "Assets", "Editor", "Generated");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "BatchRenameTool.cs");
                File.WriteAllText(path, "// 原有内容\n");

                bool saved = GeneratedScriptWriter.TrySave(root, ParseGood(), true, out string fullPath, out string error);

                Assert.IsTrue(saved, error);
                Assert.AreEqual(Path.GetFullPath(path), fullPath);
                Assert.AreEqual(GoodCode + "\n", File.ReadAllText(path));
            }
            finally
            {
                DeleteTempRoot(root);
            }
        }

        [Test]
        public void TrySave_OutsideFolder_IsRejectedAndNothingWritten()
        {
            string root = CreateTempRoot();
            try
            {
                string outside = Path.Combine(root, "Assets", "Evil.cs");

                bool saved = GeneratedScriptWriter.TrySave(root, "Assets/Evil.cs", GoodCode, true, out string fullPath, out string error);

                Assert.IsFalse(saved);
                Assert.AreEqual(string.Empty, fullPath);
                StringAssert.Contains("只允许保存到", error);
                Assert.IsFalse(File.Exists(outside));
                Assert.IsFalse(Directory.Exists(Path.Combine(root, "Assets", "Editor", "Generated")));
            }
            finally
            {
                DeleteTempRoot(root);
            }
        }

        [Test]
        public void TrySave_ParseFailureOrNullResult_IsRejected()
        {
            string root = CreateTempRoot();
            try
            {
                GeneratedScriptResult failure = GeneratedScriptParser.Parse("抱歉，无法实现。");

                Assert.IsFalse(GeneratedScriptWriter.TrySave(root, failure, true, out _, out string error1));
                StringAssert.Contains("解析失败", error1);
                StringAssert.Contains(failure.Error, error1);

                Assert.IsFalse(GeneratedScriptWriter.TrySave(root, (GeneratedScriptResult)null, true, out _, out string error2));
                StringAssert.Contains("没有可保存的脚本", error2);
            }
            finally
            {
                DeleteTempRoot(root);
            }
        }

        [Test]
        public void TrySave_EmptyCodeOrEmptyRoot_IsRejected()
        {
            string root = CreateTempRoot();
            try
            {
                Assert.IsFalse(GeneratedScriptWriter.TrySave(root, GoodSavePath, "   ", true, out _, out string error1));
                StringAssert.Contains("脚本内容为空", error1);

                Assert.IsFalse(GeneratedScriptWriter.TrySave(string.Empty, GoodSavePath, GoodCode, true, out _, out string error2));
                StringAssert.Contains("项目根目录为空", error2);
            }
            finally
            {
                DeleteTempRoot(root);
            }
        }

        [Test]
        public void BuildFileContent_NormalizesCrlfAndTrailingNewlines()
        {
            Assert.AreEqual("a\nb\n", GeneratedScriptWriter.BuildFileContent("a\r\nb\r\n\r\n"));
            Assert.AreEqual("a\nb\n", GeneratedScriptWriter.BuildFileContent("a\nb"));
            Assert.AreEqual("a\n\nb\n", GeneratedScriptWriter.BuildFileContent("a\n\nb"));
            Assert.AreEqual(string.Empty, GeneratedScriptWriter.BuildFileContent(string.Empty));
            Assert.AreEqual(string.Empty, GeneratedScriptWriter.BuildFileContent(null));
        }

        // ---------- 确认框 / 状态 / 日志文案 ----------

        [Test]
        public void FormatConfirmMessage_NewFile_ContainsPathStatsAndNoAutoRunWarning()
        {
            string message = GeneratedScriptWriter.FormatConfirmMessage(ParseGood(), false);

            StringAssert.Contains("将把生成的脚本保存到：", message);
            StringAssert.Contains(GoodSavePath, message);
            StringAssert.Contains("类名：BatchRenameTool", message);
            StringAssert.Contains("10 行 / " + GoodCode.Length + " 字符", message);
            StringAssert.Contains("不会自动执行脚本", message);
            StringAssert.Contains("确认保存吗？", message);
            Assert.IsFalse(message.Contains("覆盖"));
            Assert.AreEqual("保存", GeneratedScriptWriter.FormatConfirmOkButton(false));
        }

        [Test]
        public void FormatConfirmMessage_ExistingFile_WarnsOverwriteIrreversible()
        {
            string message = GeneratedScriptWriter.FormatConfirmMessage(ParseGood(), true);

            StringAssert.Contains("目标文件已存在：", message);
            StringAssert.Contains(GoodSavePath, message);
            StringAssert.Contains("覆盖原有文件", message);
            StringAssert.Contains("不可撤销", message);
            StringAssert.Contains("不会自动执行脚本", message);
            StringAssert.Contains("确认覆盖吗？", message);
            Assert.AreEqual("覆盖保存", GeneratedScriptWriter.FormatConfirmOkButton(true));
        }

        [Test]
        public void FormatConfirmMessage_WithFailedChecks_MentionsFailedCount()
        {
            string code = "public static class Bare\n{\n    public static void Run() {}\n}";
            GeneratedScriptResult result = GeneratedScriptParser.Parse(code);

            string message = GeneratedScriptWriter.FormatConfirmMessage(result, false);

            StringAssert.Contains("检查有 4 项未通过", message);
            StringAssert.Contains("请先核对下方检查清单再保存", message);
        }

        [Test]
        public void FormatConfirmMessage_NullOrFailure_ReturnsNoScriptHint()
        {
            Assert.AreEqual("没有可保存的脚本。", GeneratedScriptWriter.FormatConfirmMessage(null, false));
            Assert.AreEqual(
                "没有可保存的脚本。",
                GeneratedScriptWriter.FormatConfirmMessage(GeneratedScriptParser.Parse(string.Empty), true));
        }

        [Test]
        public void FormatSavedStatusAndLog_ContainPathClassAndNoAutoRun()
        {
            GeneratedScriptResult result = ParseGood();

            string status = GeneratedScriptWriter.FormatSavedStatus(result, GoodSavePath);
            StringAssert.Contains("已保存到 " + GoodSavePath, status);
            StringAssert.Contains("10 行", status);
            StringAssert.Contains("Unity 已刷新并编译", status);
            StringAssert.Contains("未自动执行", status);

            string log = GeneratedScriptWriter.FormatSavedLog(result, GoodSavePath);
            StringAssert.Contains("[AI 助手] 已保存生成的脚本：" + GoodSavePath, log);
            StringAssert.Contains("类名 BatchRenameTool", log);
            StringAssert.Contains("10 行 / " + GoodCode.Length + " 字符", log);
            StringAssert.Contains("AssetDatabase.Refresh", log);
            StringAssert.Contains("未自动执行脚本", log);
        }

        [Test]
        public void FormatCancelledRefusedAndFailedMessages_ContainContext()
        {
            StringAssert.Contains("已取消保存", GeneratedScriptWriter.FormatCancelledStatus(GoodSavePath));
            StringAssert.Contains(GoodSavePath, GeneratedScriptWriter.FormatCancelledStatus(GoodSavePath));
            StringAssert.Contains("未写入文件", GeneratedScriptWriter.FormatCancelledLog(GoodSavePath));

            string refused = GeneratedScriptWriter.FormatRefusedLog("Assets/Evil.cs", "只允许保存到 Assets/Editor/Generated/ 目录内");
            StringAssert.Contains("拒绝保存生成的脚本", refused);
            StringAssert.Contains("Assets/Evil.cs", refused);
            StringAssert.Contains("只允许保存到", refused);

            StringAssert.Contains("（无路径）", GeneratedScriptWriter.FormatRefusedLog(string.Empty, "路径为空"));

            string failed = GeneratedScriptWriter.FormatSaveFailedLog("写入脚本文件失败：磁盘已满");
            StringAssert.Contains("保存生成的脚本失败", failed);
            StringAssert.Contains("磁盘已满", failed);
        }
    }
}
