using System;
using NUnit.Framework;
using UnityAiAssistant.Editor.Core;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>
    /// W5-01：脚本生成 Prompt（ScriptGenerationPrompt）的纯逻辑测试——
    /// 角色与平台约束、单文件单类 / using / [MenuItem] / 无占位符要求、安全底线（确认框 + Undo + 不自动执行）、
    /// 只输出一个 csharp 代码块、user message 拼接与参数校验。
    /// 真实模型输出质量（是否稳定输出可编译的单文件）需在 Unity 窗口点「生成脚本」手工验收。
    /// </summary>
    public class ScriptGenerationPromptTests
    {
        [Test]
        public void System_ContainsRolePlatformAndSections()
        {
            string prompt = ScriptGenerationPrompt.System;

            StringAssert.Contains("资深 Unity 编辑器扩展工程师", prompt);
            StringAssert.Contains("Unity 2022.3 LTS", prompt);
            StringAssert.Contains("C# 9", prompt);
            StringAssert.Contains(".NET Standard 2.1", prompt);
            StringAssert.Contains("【硬约束】", prompt);
            StringAssert.Contains("【输出格式】", prompt);
        }

        [Test]
        public void System_RequiresSingleFileClassUsingAndMenuItem()
        {
            string prompt = ScriptGenerationPrompt.System;

            StringAssert.Contains("只输出一个完整的 C# 文件", prompt);
            StringAssert.Contains("恰好一个 public class", prompt);
            StringAssert.Contains("类名用 PascalCase 且与文件名一致", prompt);
            StringAssert.Contains("必须写出所需的全部 using", prompt);
            StringAssert.Contains("[MenuItem(\"Tools/...\")]", prompt);
            StringAssert.Contains("Assets/Editor/", prompt);
            StringAssert.Contains("Editor-only 程序集", prompt);
        }

        [Test]
        public void System_ForbidsPlaceholders()
        {
            string prompt = ScriptGenerationPrompt.System;

            StringAssert.Contains("不要 TODO", prompt);
            StringAssert.Contains("NotImplementedException", prompt);
            StringAssert.Contains("不要用 \"...\" 省略代码", prompt);
            StringAssert.Contains("占位注释", prompt);
            StringAssert.Contains("代码必须完整、可直接编译", prompt);
        }

        [Test]
        public void System_RequiresConfirmationUndoAndNoAutoRun()
        {
            string prompt = ScriptGenerationPrompt.System;

            StringAssert.Contains("EditorUtility.DisplayDialog", prompt);
            StringAssert.Contains("Undo.RegisterCompleteObjectUndo", prompt);
            StringAssert.Contains("Undo.RegisterCreatedObjectUndo", prompt);
            StringAssert.Contains("Undo.DestroyObjectImmediate", prompt);
            StringAssert.Contains("不能在编辑器启动、初始化或 MenuItem 以外自动执行修改", prompt);
        }

        [Test]
        public void System_RequiresRealApisAndNoNetworkOrSecrets()
        {
            string prompt = ScriptGenerationPrompt.System;

            StringAssert.Contains("不臆造 API", prompt);
            StringAssert.Contains("FindFirstObjectByType", prompt);
            StringAssert.Contains("FindObjectsByType", prompt);
            StringAssert.Contains("不发起网络请求", prompt);
            StringAssert.Contains("不打印或保存任何密钥", prompt);
        }

        [Test]
        public void System_RequiresSingleCSharpCodeBlockOnly()
        {
            string prompt = ScriptGenerationPrompt.System;

            StringAssert.Contains("只输出一个 " + ScriptGenerationPrompt.CodeFence + " 代码块", prompt);
            StringAssert.Contains("代码块外不要写解释文字", prompt);
            StringAssert.Contains("不要输出多个代码块", prompt);
            StringAssert.Contains("从 using 开始", prompt);
        }

        [Test]
        public void GeneratedFolderAndCodeFence_AreExpected()
        {
            Assert.AreEqual("Assets/Editor/Generated", ScriptGenerationPrompt.GeneratedFolder);
            Assert.AreEqual("```csharp", ScriptGenerationPrompt.CodeFence);
        }

        [Test]
        public void BuildUserMessage_ContainsRequirementAndTargetFolder()
        {
            string message = ScriptGenerationPrompt.BuildUserMessage("批量给选中的 Cube 加 Prop_ 前缀");

            StringAssert.Contains("请按下面的需求生成一个 Unity Editor 工具脚本", message);
            StringAssert.Contains("目标目录：Assets/Editor/Generated（类名将与文件名一致）", message);
            StringAssert.Contains("需求：批量给选中的 Cube 加 Prop_ 前缀", message);
        }

        [Test]
        public void BuildUserMessage_TrimsRequirementWhitespace()
        {
            string message = ScriptGenerationPrompt.BuildUserMessage("  创建常用文件夹  ");

            StringAssert.Contains("需求：创建常用文件夹", message);
            Assert.IsFalse(message.Contains("需求： 创建"), "需求前不应残留空格");
        }

        [Test]
        public void BuildUserMessage_Null_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => ScriptGenerationPrompt.BuildUserMessage(null));
        }

        [Test]
        public void BuildUserMessage_EmptyOrWhitespace_ThrowsArgumentException()
        {
            Assert.Throws<ArgumentException>(() => ScriptGenerationPrompt.BuildUserMessage(string.Empty));
            Assert.Throws<ArgumentException>(() => ScriptGenerationPrompt.BuildUserMessage("   \n\t "));
        }

        [Test]
        public void MaxTokens_IsRaisedAboveDefaultForLongScripts()
        {
            Assert.GreaterOrEqual(ScriptGenerationPrompt.MaxTokens, 2048, "生成完整脚本的 max_tokens 应明显高于默认 1024，避免代码被截断");
        }
    }
}
