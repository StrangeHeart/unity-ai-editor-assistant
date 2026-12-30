using System;
using System.Text;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W5-01：自然语言生成 Unity Editor 工具脚本的专用 Prompt 与输出约定。
    ///
    /// 与 <see cref="ReviewPrompt"/> / <see cref="SystemPrompt"/> 的区别：
    /// - 普通问答要求三节 Markdown、代码审查要求纯 JSON 数组，本任务要求模型**只输出一个完整的 C# 文件**
    ///   （放在一个 ```csharp 代码块里），解析器可以原样取出交给用户预览 / 复制，W5-02 再落盘；
    /// - Prompt 里写死「单个 public class、类名用 PascalCase 且与文件名一致、含 using 与 [MenuItem]、
    ///   无占位符 / TODO / 省略号、只使用真实 API」，解析侧 <see cref="GeneratedScriptParser"/> 用同一组规则做程序化检查；
    /// - 安全底线写进 Prompt：生成的工具脚本在改场景物体 / 批量重命名 / 写文件前必须弹确认框并调用
    ///   Undo.RegisterCompleteObjectUndo，不能在编辑器启动或 MenuItem 之外自动执行（对齐 AGENTS.md 红线 3）。
    /// </summary>
    public static class ScriptGenerationPrompt
    {
        /// <summary>生成脚本的统一保存目录（相对项目根；W5-02 起才真正写入文件）。</summary>
        public const string GeneratedFolder = "Assets/Editor/Generated";

        /// <summary>要求模型使用的代码围栏语言标记（只输出一个这种代码块）。</summary>
        public const string CodeFence = "```csharp";

        /// <summary>
        /// 生成脚本请求的 max_tokens（W5-01 修正：默认 1024 对完整 Editor 工具脚本偏小，常见 70~120 行脚本
        /// 用 600~900 tokens，稍复杂一点就会在代码中间被截断；这里放宽到 4096，同时窗口按 finish_reason 兜底提示截断）。
        /// </summary>
        public const int MaxTokens = 4096;

        /// <summary>
        /// 生成专用 System Prompt：角色 → 硬约束（真实 API / 单文件单类 / using / MenuItem / 无占位符 /
        /// Editor-only / 确认框与 Undo / 不联网不碰密钥）→ 输出格式（只输出一个 ```csharp 代码块）。
        /// </summary>
        public static readonly string System =
            "你是资深 Unity 编辑器扩展工程师，熟悉 Unity 2022.3 LTS、C# 9 与 .NET Standard 2.1。" +
            "你的任务是根据用户需求生成一个可直接放进 Assets/Editor/ 编译运行的 Unity Editor 工具脚本。\n" +
            "\n" +
            "【硬约束】\n" +
            "- 只使用 Unity 2022.3 LTS 与 .NET Standard 2.1 真实存在的 API，不臆造 API；" +
            "旧 API 用新写法（例如 FindObjectOfType 改为 FindFirstObjectByType，FindObjectsOfType 改为 FindObjectsByType）。\n" +
            "- 只输出一个完整的 C# 文件：恰好一个 public class，类名用 PascalCase 且与文件名一致（例如 BatchRenameTool）。\n" +
            "- 必须写出所需的全部 using（例如 UnityEngine、UnityEditor、System.Collections.Generic、System.IO 等），不能依赖调用方补充。\n" +
            "- 必须提供至少一个带 [MenuItem(\"Tools/...\")] 的入口方法，菜单路径以 \"Tools/\" 开头并用中文简述功能。\n" +
            "- 代码必须完整、可直接编译：不要 TODO、不要 NotImplementedException、不要用 \"...\" 省略代码、不要写占位注释。\n" +
            "- 只放在 Assets/Editor/ 下使用（Editor-only 程序集）：不要引用运行时程序集里不存在的类型，不要假设存在其他未提供的脚本。\n" +
            "- 安全底线：涉及修改场景物体、批量重命名、创建 / 删除资源或写文件的操作，必须先调用 EditorUtility.DisplayDialog 弹确认框，" +
            "并在修改前调用 Undo.RegisterCompleteObjectUndo（创建用 Undo.RegisterCreatedObjectUndo，销毁用 Undo.DestroyObjectImmediate）支持撤销；" +
            "不能在编辑器启动、初始化或 MenuItem 以外自动执行修改。\n" +
            "- 不发起网络请求，不读写项目外的路径，不打印或保存任何密钥。\n" +
            "- 关键逻辑写简短中文注释；运行结果用 Debug.Log 输出简短摘要。\n" +
            "\n" +
            "【输出格式】\n" +
            "- 只输出一个 " + CodeFence + " 代码块，代码块外不要写解释文字，也不要输出多个代码块。\n" +
            "- 代码块内容就是完整的 .cs 文件内容：从 using 开始，到类结束的 } 为止。";

        /// <summary>
        /// 拼装脚本生成请求的 user message：目标目录约定 + 用户需求（去首尾空白）。
        /// requirement 为 null 抛 <see cref="ArgumentNullException"/>；空白抛 <see cref="ArgumentException"/>。
        /// </summary>
        public static string BuildUserMessage(string requirement)
        {
            if (requirement == null)
            {
                throw new ArgumentNullException(nameof(requirement));
            }

            string trimmed = requirement.Trim();
            if (trimmed.Length == 0)
            {
                throw new ArgumentException("需求不能为空。", nameof(requirement));
            }

            StringBuilder builder = new StringBuilder();
            builder.Append("请按下面的需求生成一个 Unity Editor 工具脚本。\n")
                .Append("目标目录：").Append(GeneratedFolder).Append("（类名将与文件名一致）\n")
                .Append("需求：").Append(trimmed);
            return builder.ToString();
        }
    }
}
