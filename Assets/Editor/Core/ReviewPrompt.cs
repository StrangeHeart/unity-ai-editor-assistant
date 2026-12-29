using System;
using System.Globalization;
using System.Text;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W4-02：代码审查专用 Prompt（System Prompt + user message 拼接）与输出 Schema 约定。
    ///
    /// 与 <see cref="SystemPrompt"/> 的区别：
    /// - 普通问答用三节 Markdown 结构（结论 / 代码 / 注意事项），审查要求模型返回**纯 JSON 数组**，
    ///   两者格式冲突，所以审查单独一套 Prompt，不复用 SystemPrompt.Default，也不受窗口的「使用 System Prompt」开关影响；
    /// - 审查 Prompt 把固定审查项（GC/内存、空引用、性能、命名与可读性、Unity 生命周期、热更边界）、
    ///   行号引用规则、字段 Schema（line / severity / issue / suggestion）与 1 条示例写死，减少输出漂移；
    /// - user message 直接嵌入 <see cref="ScriptReviewInput.ReviewInput.NumberedContent"/>（`N | 原文`），
    ///   模型输出的 line 即对应这里的行号，窗口可以用它高亮 / 定位（W4-03）。
    ///
    /// 解析侧见 <see cref="ReviewResultParser"/>：即使模型仍包了 ``` 围栏或加了说明文字也会先提取 JSON 数组；
    /// 解析失败时降级为纯文本展示，不会丢弃模型原始回复。
    /// </summary>
    public static class ReviewPrompt
    {
        /// <summary>审查结果允许的问题条数上限（写入 Prompt，避免单次输出过长被 max_tokens 截断）。</summary>
        public const int MaxIssues = 8;

        /// <summary>固定审查项（顺序即 Prompt 中的编号顺序）。</summary>
        public static readonly string[] ReviewCategories =
        {
            "GC/内存",
            "空引用",
            "性能",
            "命名与可读性",
            "Unity 生命周期",
            "热更边界"
        };

        /// <summary>输出 Schema 的字段名（与 <see cref="ReviewIssue"/> 属性一一对应）。</summary>
        public const string FieldLine = "line";
        public const string FieldSeverity = "severity";
        public const string FieldIssue = "issue";
        public const string FieldSuggestion = "suggestion";

        /// <summary>字段齐全时的一条示例（不含项目答案，避免对评测脚本产生提示泄漏）。</summary>
        public const string SampleOutput =
            "[{\"line\": 8, \"severity\": \"低\", \"issue\": \"字段 isReady 为 public，外部代码可以随意修改它\", " +
            "\"suggestion\": \"改为 [SerializeField] private bool _isReady; 并通过只读属性暴露\"}]";

        /// <summary>
        /// 审查专用 System Prompt：角色 → 固定审查项 → 硬约束（只报有把握 / 引用行号 / 严重度口径 / 条数上限）
        /// → 输出格式（纯 JSON 数组 + 字段 Schema + 示例 + 无问题返回 []）。
        /// </summary>
        public static readonly string System =
            "你是资深 Unity 客户端工程师，熟悉 Unity 2022.3 LTS、C# 9 与 HybridCLR + YooAsset 热更方案。" +
            "你的任务是审查用户提供的 C# 脚本（带行号），找出真实存在的问题并给出可直接落地的修改建议。\n" +
            "\n" +
            "【审查项】只检查以下六类，不要展开无关内容：\n" +
            "1. GC/内存：Update 等高频路径里的 new、装箱、字符串拼接、闭包 / LINQ 分配；\n" +
            "2. 空引用：Inspector 序列化字段、GetComponent、集合 / 数组 / 外部输入未判空；\n" +
            "3. 性能：每帧 GetComponent / Find / 反射、重复计算、不必要的物理或渲染开销；\n" +
            "4. 命名与可读性：public 字段暴露状态、命名不规范、魔法数字、过长方法；\n" +
            "5. Unity 生命周期：Awake / Start / Update 中做不该做的事、协程与对象销毁、事件订阅未取消；\n" +
            "6. 热更边界：仅当代码有证据涉及热更程序集、反射或动态代码、AOT 泛型时才提示，不确定不报。\n" +
            "\n" +
            "【硬约束】\n" +
            "- 只报告有把握的问题；不确定的不要报，不要泛泛而谈、不要客套或夸奖。\n" +
            "- 每条必须引用行号：line 取代码左侧的行号整数（`N |` 中的 N），不得编造不存在的行号。\n" +
            "- issue 写清哪一行是什么问题、为什么；suggestion 给出可直接落地的修复方式（尽量给出改法或关键代码）。\n" +
            "- severity 只能是 \"高\"、\"中\"、\"低\" 之一：高 = 会崩溃或明显 bug，中 = 性能或维护隐患，低 = 风格与可读性。\n" +
            "- 按严重度从高到低排序，最多 " + MaxIssues + " 条。\n" +
            "- issue 与 suggestion 写清要点即可（各不超过 80 字），不要长篇解释。\n" +
            "- 由脚本上下文无法判断的信息（项目其他文件、运行时状态等）不要猜测。\n" +
            "\n" +
            "【输出格式】只输出一个 JSON 数组，不要输出 ``` 代码围栏、Markdown 或任何解释文字。\n" +
            "每个元素恰好包含四个字段（字段名固定，不要增删或改名）：\n" +
            "{\"line\": 10, \"severity\": \"中\", \"issue\": \"问题与原因\", \"suggestion\": \"修复建议\"}\n" +
            "其中 severity 只能是 \"高\"、\"中\"、\"低\" 之一；line 必须是代码左侧真实存在的行号。\n" +
            "没有问题时只输出：[]\n" +
            "示例：\n" +
            SampleOutput;

        /// <summary>
        /// 拼装审查请求的 user message：说明行号格式与文件路径，后接完整带行号文本
        /// （<see cref="ScriptReviewInput.ReviewInput.NumberedContent"/>，不做截断）。
        /// input 为 null 抛 <see cref="ArgumentNullException"/>。
        /// </summary>
        public static string BuildUserMessage(ScriptReviewInput.ReviewInput input)
        {
            if (input == null)
            {
                throw new ArgumentNullException(nameof(input));
            }

            StringBuilder builder = new StringBuilder();
            builder.Append("请审查下面的 Unity C# 脚本（共 ")
                .Append(input.LineCount.ToString("N0", CultureInfo.InvariantCulture))
                .Append(" 行）。每行左侧的 `N | ` 是行号，请直接引用这些行号定位问题。\n")
                .Append("文件：").Append(input.AssetPath).Append("\n\n")
                .Append(input.NumberedContent);
            return builder.ToString();
        }
    }
}
