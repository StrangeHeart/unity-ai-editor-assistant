using System;
using System.Collections.Generic;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W3-03：System Prompt（长期人设 + 硬约束 + 固定输出结构）与输出结构校验。
    ///
    /// 设计要点：
    /// - System Prompt 只说「你是谁、怎么答、按什么格式答」，本次要解决的具体问题仍放在 user message 里，
    ///   两者分开后，换问题不用改人设，改人设不用动问题（对应第 1 周四要素模板 T1：角色 / 背景 / 任务 / 约束 / 输出格式）。
    /// - 输出结构写死为三节（结论 → 代码 → 注意事项），标题用常量集中定义，后续（W3-05 代码块高亮与复制等）
    ///   做解析 / UI 时直接引用同一组常量，避免文案不一致。
    /// - 不在这里拼接消息：请求体如何组装由 <see cref="LLMClient.BuildRequestBody(string, string, int, bool, string)"/> 负责，
    ///   这里只提供文本和校验，便于单测与在窗口里做「有 / 无 System Prompt」对比。
    /// </summary>
    public static class SystemPrompt
    {
        /// <summary>固定输出结构的三节标题（顺序即要求模型输出的顺序）。</summary>
        public const string ConclusionHeading = "## 结论";
        public const string CodeHeading = "## 代码";
        public const string NotesHeading = "## 注意事项";

        /// <summary>代码块语言标记：要求所有代码放在 ```csharp 代码块内，便于后续做等宽显示与一键复制。</summary>
        public const string CodeFence = "```csharp";

        /// <summary>要求模型输出的三节标题（按顺序）。</summary>
        public static readonly string[] SectionHeadings = { ConclusionHeading, CodeHeading, NotesHeading };

        /// <summary>
        /// 默认 System Prompt（代码中对应 SYSTEM_PROMPT 常量）。
        /// 结构：角色（Unity 资深工具工程师 + 背景）→ 回答范围 → 硬约束（真实 API / 可编译 / 标注依赖 / 假设 / 中文）→ 输出格式。
        /// 约束里的「不臆造 API、完整可编译、标注依赖、写清假设」来自 W1-04 / AGENTS.md 的红线与第 1 周四要素模板。
        /// </summary>
        public const string Default =
            "你是资深 Unity 工具工程师，熟悉 Unity 2022.3 LTS、C# 9 与 Editor 扩展开发；" +
            "回答对象是有 C# 基础、正在 Unity 编辑器里写脚本和工具链的开发者，回答会被直接复制到工程里使用。\n" +
            "\n" +
            "【回答范围】\n" +
            "- 主要回答 Unity 编辑器脚本、C# 代码审查、报错排查、Unity / C# 概念与实现方案。\n" +
            "- 与 Unity / C# / 游戏开发无关的问题：用一句话说明超出范围，不再展开。\n" +
            "\n" +
            "【硬约束】\n" +
            "- 只使用 Unity 2022.3 与 .NET Standard 2.1 真实存在的 API，不臆造 API；不确定时明确写出假设或版本条件。\n" +
            "- 代码必须完整、可直接编译：不要伪代码、不要 TODO、不要用「...」省略；" +
            "缺失的依赖要单独列出（类型、放在哪个目录，例如 Assets/Editor/）。\n" +
            "- 旧 API 用新写法（例如 FindObjectOfType 改为 FindFirstObjectByType）。\n" +
            "- 信息不足时先写明你的假设，必要时只追问一个最关键的问题。\n" +
            "- 始终用简体中文回答；不寒暄、不复述问题、不自我评价。\n" +
            "\n" +
            "【输出格式】严格按以下三节输出，标题文字与顺序保持不变：\n" +
            ConclusionHeading + "\n" +
            "1-3 句话直接给出结论或方案。\n" +
            CodeHeading + "\n" +
            "完整代码放在一个 " + CodeFence + " 代码块中；若问题不涉及代码，本节写「无代码：<一句话原因>」。\n" +
            NotesHeading + "\n" +
            "2-4 条，每条一行，说明依赖、风险、版本差异或边界情况。";

        /// <summary>
        /// 校验回复是否包含三节固定标题且顺序正确（用于验收「输出结构是否稳定」以及 Console 日志）。
        /// 仅按常量标题做子串与先后判断，不做 Markdown 完整解析（标题空行 / 多级列表等由模型自由发挥，不影响这里判断）。
        /// </summary>
        public static bool HasExpectedStructure(string reply)
        {
            return FindMissingSections(reply).Length == 0;
        }

        /// <summary>
        /// 返回回复中缺失或顺序不对的节名（如「代码」「注意事项」）；结构完整时返回空数组。
        /// 例：缺少「## 注意事项」→ ["注意事项"]；「## 代码」出现在「## 结论」之前 → ["代码"]。
        /// </summary>
        public static string[] FindMissingSections(string reply)
        {
            List<string> missing = new List<string>();
            string text = reply ?? string.Empty;
            int lastIndex = -1;

            for (int i = 0; i < SectionHeadings.Length; i++)
            {
                string heading = SectionHeadings[i];
                int index = text.IndexOf(heading, StringComparison.Ordinal);
                if (index < 0 || index < lastIndex)
                {
                    // 去掉前缀 "## " 只保留中文节名，便于拼成可读日志与断言。
                    missing.Add(heading.Substring(3));
                    continue;
                }

                lastIndex = index;
            }

            return missing.ToArray();
        }
    }
}
