using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityAiAssistant.Editor.Core;
using UnityEditor;
using UnityEngine;

namespace UnityAiAssistant.Editor.UI
{
    /// <summary>
    /// AI 助手编辑器窗口。
    /// 通过菜单 Window/AI 助手 打开，包含输入框、发送/取消/清空按钮与输出区域。
    /// W2-02 起「发送」会调用 <see cref="LLMClient"/> 向 DeepSeek（OpenAI 兼容接口）发起真实请求并显示回复；
    /// W2-03 起失败时显示可读中文原因（超时 / 鉴权 / 余额 / 限流 / 5xx / 网络），输入保留可再次发送。
    /// W3-01 起改为流式输出：回复逐块追加显示（逐字出现），30 秒没有新内容才算超时，收到内容后失败不再重试。
    /// W3-02 起「发送 / 停止」合并为同一个主按钮：空闲显示「发送」，请求中切换为「停止」，点击后下一帧中止
    /// UnityWebRequest 并保留已输出内容；点击停止到请求结束的耗时打印到 Console 便于验收，结束后按钮恢复可再次发送。
    /// W3-03 起请求默认带上 System Prompt（角色「Unity 资深工具工程师」+ 固定输出结构「结论 / 代码 / 注意事项」）；
    /// 窗口可关闭该开关做「有 / 无 System Prompt」对比，成功后 Console 会打印结构检查结果（`[AI 助手] System Prompt：…`）。
    /// W3-04 起可勾选「附上选中的 .cs 脚本」（默认开）：发送时读取 Project 窗口当前选中的脚本，按单文件 ≤ 8,000 字符
    /// 截断后拼到 user message 前，窗口实时显示路径 / 字符 / token 估算 / 截断提示，Console 打印实际 usage.prompt_tokens 对照。
    /// W3-05 起输出区按 ``` 围栏把回复切成「普通文本 / 代码块」分别渲染：代码块用系统等宽字体（长行自动折行）、
    /// 带标题栏与「复制代码」按钮，点击写入 `EditorGUIUtility.systemCopyBuffer`（不含围栏，按钮短暂显示「已复制 ✓」并打 Console 日志）；
    /// 流式中未闭合的代码块同样实时显示与复制。
    /// W4-01 起新增「审查输入」区：随 Project 窗口选中自动展示当前 .cs 的文件名 / 总行数 / 字符数 / 带行号后的 token 估算，
    /// 可通过窗口按钮或菜单 Tools/AI 助手/审查选中脚本 读取全文并生成带行号文本，同时在 Console 打印路径与行数。
    /// W4-02 起「审查选中脚本」按钮 / 菜单会真正发起审查请求：使用审查专用 Prompt（固定六类审查项 + 纯 JSON 数组 Schema），
    /// 流式显示原始回复后由 <see cref="ReviewResultParser"/> 解析为结构化问题列表——成功在输出区与 Console 给出统计，
    /// 失败保留原始回复并标注「降级显示」；结构化结果缓存在窗口里供 W4-03 的列表 UI 与点击定位使用。
    /// W4-03 起新增「审查结果」区：把最近一次解析成功的问题按严重度排序（高 → 中 → 低、同行号升序）显示为可点击卡片，
    /// 点击卡片或「定位」用 <see cref="AssetDatabase.OpenAsset(UnityEngine.Object, int)"/> 打开脚本并跳到对应行
    /// （行号越界钳制到最后一行并提示，打开失败把位置写入剪贴板兜底），「复制」把「路径:行号 + 问题 + 建议」写入剪贴板；
    /// 解析失败 / 0 条 / 审查中给出对应提示。
    /// W4-05 起「审查结果」下方新增报告导出：「导出报告 (.md)」把问题清单 + 修复前后对比建议写入项目根目录
    /// （`review-report-yyyyMMdd-HHmmss.md` 并同步刷新 `review-report.md`），「复制报告」/「复制问题清单」把
    /// Markdown 写入剪贴板；文案与拼装由 <see cref="ReviewReportBuilder"/> 纯函数生成，落盘由
    /// <see cref="ReviewReportWriter"/> 负责，导出成功 / 失败在窗口状态行与 Console 给出结果。
    /// W5-01 起新增「脚本生成」：输入框填写需求后点操作栏「生成脚本」，用脚本生成专用 Prompt
    /// （<see cref="ScriptGenerationPrompt.System"/>）流式请求模型，要求只输出一个完整 C# 文件；
    /// 回复由 <see cref="GeneratedScriptParser"/> 提取代码、识别类名并计算建议保存路径
    /// （`Assets/Editor/Generated/{类名}.cs`）与检查清单（using / [MenuItem] / 占位符），
    /// 「脚本生成」区显示类名、保存路径、检查清单与代码预览，并提供「复制脚本」；W5-02 起新增
    /// 「保存到 Assets/Editor/Generated」：写盘前必弹确认框（同名文件提示覆盖），由 <see cref="GeneratedScriptWriter"/>
    /// 校验目录护栏（只允许该目录内形如 `{类名}.cs` 的文件）并落盘，成功后触发 `AssetDatabase.Refresh` 刷新编译，
    /// 不自动执行生成的脚本。
    /// W5-03 起新增「工具调用」区：点「仅测试选择」把输入框指令与 4 个工具 Schema
    /// （<see cref="EditorToolDefinitions"/>：create_object / rename_objects / set_property / add_component）发给模型，
    /// 只展示模型返回的 tool call（工具名 + 参数 JSON），不执行任何场景操作。
    /// W5-04 起同一区新增「执行 AI 操作」：模型返回 tool_calls 后先弹确认框（列出工具名与参数），确认后由
    /// <see cref="ToolExecutor"/> 调用 Unity Editor API 执行（每个调用一个 Undo 组，可 Ctrl+Z 撤销；找不到对象只报错不硬改），
    /// 再把执行结果作为 role = "tool" 消息经 <see cref="ToolConversation"/> 回传给模型总结；
    /// 任务未完成时模型可继续请求工具（最多 <see cref="ToolAgentPrompt.MaxToolRounds"/> 轮，之后不带 tools 强制总结）。
    /// W6-01 起窗口顶部显示状态条（就绪 / 请求中…（当前操作）/ 出错：原因）与当前生效参数（模型 · 温度 · 最大 token · 超时）；
    /// 所有请求改为通过 <see cref="LLMRequestSettings.CreateClient"/> 创建客户端，改设置后下一次请求立即生效；
    /// 生成脚本请求的 max_tokens 取「设置的最大 token」与 <see cref="ScriptGenerationPrompt.MaxTokens"/> 的较大值，避免长脚本被截断。
    /// W6-02 起每次请求（对话 / 审查 / 生成脚本 / 工具选择 / AI 操作的每一轮）结束后记录用量：模型、输入 / 输出 token
    /// （优先用服务端 usage，缺失时按字符粗估）、耗时（<see cref="LLMResult.DurationMilliseconds"/>）、尝试次数与费用估算；
    /// 窗口底部固定显示最近一次请求的摘要（耗时 / token / 费用估算），Console 打印同一摘要，并把每条记录追加到
    /// `Logs/ai-assistant-requests.jsonl`（只含统计字段，不记录 API Key 与请求头）。
    /// </summary>
    public class AIAssistantWindow : EditorWindow
    {
        /// <summary>主按钮（发送 / 停止）当前应执行的动作。</summary>
        internal enum PrimaryButtonAction
        {
            None,
            Send,
            Stop
        }

        /// <summary>主按钮的显示状态（文案 + 是否可点 + 点击动作）；抽成只读结构，纯逻辑可直接单测。</summary>
        internal readonly struct PrimaryButtonState
        {
            public readonly string Label;
            public readonly bool Enabled;
            public readonly PrimaryButtonAction Action;

            public PrimaryButtonState(string label, bool enabled, PrimaryButtonAction action)
            {
                Label = label;
                Enabled = enabled;
                Action = action;
            }
        }

        /// <summary>W6-01：窗口顶部状态条（就绪 / 请求中 / 出错）。</summary>
        internal enum HeaderStatusKind
        {
            Ready = 0,
            Busy,
            Error
        }

        private const string WindowTitle = "AI 助手";
        private const string MenuPath = "Window/AI 助手";
        private const string ReviewMenuPath = "Tools/AI 助手/审查选中脚本";
        private const string UseSystemPromptPrefKey = "UnityAiAssistant.UseSystemPrompt";
        private const string AttachSelectedScriptPrefKey = "UnityAiAssistant.AttachSelectedScript";

        private string _inputText = string.Empty;
        private string _outputText = string.Empty;
        private Vector2 _outputScroll;

        /// <summary>W5-02 修正：窗口整体的纵向滚动位置（各区块总高度超过窗口时，可滚动窗口查看底部的「输出」区）。</summary>
        private Vector2 _windowScroll;
        private bool _isSending;
        private bool _stopRequested;
        private CancellationTokenSource _requestCts;

        /// <summary>W3-03：是否在请求里带上 System Prompt（默认开启，开关状态存 EditorPrefs，跨窗口会话保留）。</summary>
        private bool _useSystemPrompt = true;

        /// <summary>W3-04：是否把 Project 窗口当前选中的 .cs 脚本附到问题前（默认开启，状态存 EditorPrefs）。</summary>
        private bool _attachSelectedScript = true;

        /// <summary>W3-04：当前选中脚本的缓存（随 Selection.selectionChanged 刷新，仅用于窗口展示；发送时会重新读取最新内容）。</summary>
        private ContextPacker.PackedScript _selectedScript;

        /// <summary>W3-04：当前选不中可用脚本时的原因（展示在窗口提示里；发送时重新检测）。</summary>
        private string _selectionError;

        /// <summary>W4-01：最新准备的审查输入（选中脚本的全文 + 带行号文本 + 行数 / 字符统计）；选不中时为 null。</summary>
        private ScriptReviewInput.ReviewInput _reviewInput;

        /// <summary>W4-01：准备审查输入失败时的中文原因（未选中 / 文件夹 / 非 .cs / 读取失败）。</summary>
        private string _reviewError;

        /// <summary>W4-01：审查输入区「预览带行号文本」折叠状态（默认收起，避免每次都占用窗口高度）。</summary>
        /// <summary>W4-01：审查输入区「预览带行号文本」折叠状态。</summary>
        private bool _showReviewPreview;

        /// <summary>
        /// W5-02 修正：顶部使用说明是否展开（默认折叠）。
        /// 原因：说明文本约 1,200 字符，在 440 宽的窗口里会折成几十行（高度 500px+），把下方「脚本生成」区
        /// （含「保存到 Assets/Editor/Generated」按钮）挤出可见区域，导致看不到保存按钮；折叠后顶部只占一行。
        /// </summary>
        private bool _showHeaderHelp;

        /// <summary>W4-02：最近一次审查的解析结果（成功为结构化问题列表，失败为降级纯文本；供 W4-03 列表 UI 与定位使用）。</summary>
        private CodeReviewResult _lastReviewResult;

        /// <summary>W4-02：最近一次审查对应的输入快照（脚本路径 / 总行数），与 <see cref="_lastReviewResult"/> 配对。</summary>
        private ScriptReviewInput.ReviewInput _lastReviewedInput;

        /// <summary>W4-03：最近一次审查的问题列表（已按严重度 → 行号排序并缓存，避免 OnGUI 每帧重新排序分配）。</summary>
        private List<ReviewIssue> _sortedReviewIssues = new List<ReviewIssue>();

        /// <summary>W4-03：审查结果列表的滚动位置（新一次审查 / 清空时回到顶部）。</summary>
        private Vector2 _reviewIssueScroll;

        /// <summary>W4-03：最近一次定位的结果提示（显示在问题列表下方；新一次审查 / 清空时清掉）。</summary>
        private string _lastLocateStatus;

        /// <summary>W4-03：是否正在执行审查请求（用于问题列表区显示「正在审查…」而不是「尚无审查结果」）。</summary>
        private bool _isReviewing;

        /// <summary>W4-03：刚点击「复制」的问题在排序后列表中的下标（0 起；-1 表示无），用于按钮短暂显示「已复制 ✓」。</summary>
        private int _copiedIssueIndex = -1;

        /// <summary>W4-03：「已复制 ✓」提示的截止时间（EditorApplication.timeSinceStartup 秒）。</summary>
        private double _copiedIssueFlashUntil;

        /// <summary>W4-03：问题卡片按钮样式（首次绘制时基于 GUI.skin.button 创建并缓存，保留按钮悬停 / 点击反馈）。</summary>
        private GUIStyle _issueCardStyle;

        /// <summary>W4-05：最近一次审查使用的模型名（来自本次请求的配置，写进报告元信息；与审查结果配对，清空 / 新审查时重置）。</summary>
        private string _lastReviewModel;

        /// <summary>W4-05：最近一次报告导出 / 复制的状态提示（显示在导出按钮下方；新审查 / 清空时清掉）。</summary>
        private string _lastReviewExportStatus;

        /// <summary>W4-05：刚点击的导出类按钮（0 无 / 1 复制报告 / 2 复制问题清单），用于按钮短暂显示「已复制 ✓」。</summary>
        private int _copiedExportKind;

        /// <summary>W4-05：「已复制 ✓」提示的截止时间（EditorApplication.timeSinceStartup 秒）。</summary>
        private double _copiedExportFlashUntil;

        private const int CopiedExportNone = 0;
        private const int CopiedExportReport = 1;
        private const int CopiedExportIssueList = 2;

        /// <summary>W5-01：最近一次「生成脚本」的解析结果（成功含类名 / 保存路径 / 检查项 / 代码；失败保留原因与原始回复）。</summary>
        private GeneratedScriptResult _lastGeneratedScript;

        /// <summary>W5-01：是否正在执行脚本生成请求（结果区显示「正在生成…」而不是「尚无生成结果」）。</summary>
        private bool _isGenerating;

        /// <summary>W5-01：生成代码预览的滚动位置（新一次生成 / 清空时回到顶部）。</summary>
        private Vector2 _generatedCodeScroll;

        /// <summary>W5-01：脚本生成区的状态提示（复制成功 / 输入为空等；新一次生成 / 清空时清掉）。</summary>
        private string _lastGenerateStatus;

        /// <summary>W5-01：刚点击「复制脚本」后按钮短暂显示「已复制 ✓」的标记与截止时间。</summary>
        private bool _copiedGeneratedScript;

        /// <summary>W5-01：「已复制 ✓」提示的截止时间（EditorApplication.timeSinceStartup 秒）。</summary>
        private double _copiedGeneratedFlashUntil;

        /// <summary>W5-03 / W5-04：最近一轮模型返回的 tool call 列表（W5-04 起与 _lastToolResults 一一对应）。</summary>
        private List<ToolCall> _lastToolCalls = new List<ToolCall>();

        /// <summary>W5-04：最近一轮工具调用的执行结果（与 _lastToolCalls 一一对应；「仅测试选择」时为空）。</summary>
        private List<ToolExecutionResult> _lastToolResults = new List<ToolExecutionResult>();

        /// <summary>W5-03 / W5-04：工具区的状态提示（空指令 / 等待确认 / 执行完成 / 失败 / 已取消等）。</summary>
        private string _lastToolCallStatus;

        /// <summary>W5-03：是否正在「仅测试选择」请求中（结果区显示「正在请求模型选择工具…」）。</summary>
        private bool _isSelectingTool;

        /// <summary>W5-04：是否正在执行 AI 操作（请求 → 确认 → 执行 → 回传结果 → 总结）。</summary>
        private bool _isRunningToolAgent;

        /// <summary>W6-01：窗口顶部状态条（就绪 / 请求中 / 出错），由各请求链路在开始 / 结束 / 失败时切换。</summary>
        private HeaderStatusKind _headerStatusKind = HeaderStatusKind.Ready;

        /// <summary>W6-01：状态条附加说明（请求中显示当前操作名，出错时显示原因）。</summary>
        private string _headerStatusDetail = string.Empty;

        /// <summary>W6-01：顶部参数摘要（模型 · 温度 · 最大 token · 超时）；在 OnEnable / OnFocus 刷新，避免 OnGUI 每帧读配置。</summary>
        private string _headerConfigSummary = string.Empty;

        /// <summary>W6-02：最近一次请求的用量摘要（耗时 · 输入 / 输出 token · 费用估算），显示在窗口底部；空表示尚无请求。</summary>
        private string _lastUsageSummary = string.Empty;

        /// <summary>「点击停止 → 请求真正结束」的计时器，仅用于 Console 日志验证 1 秒内结束。</summary>
        private System.Diagnostics.Stopwatch _stopStopwatch;

        /// <summary>W3-05：输出区分段缓存（普通文本段 / 代码块段），随 AppendOutput / Clear 重新解析。</summary>
        private List<CodeBlockParser.OutputSegment> _outputSegments = new List<CodeBlockParser.OutputSegment>();

        /// <summary>W3-05：等宽代码样式（首次绘制时基于系统等宽字体创建并缓存）。</summary>
        private GUIStyle _codeStyle;

        /// <summary>W3-05：进程级缓存的系统等宽字体（Consolas / Menlo 等），避免重开窗口反复创建字体资源。</summary>
        private static Font _monospaceFont;

        /// <summary>W3-05：刚点击「复制代码」的代码块编号（1 起；-1 表示无），用于按钮短暂显示「已复制 ✓」。</summary>
        private int _copiedCodeIndex = -1;

        /// <summary>W3-05：「已复制 ✓」提示的截止时间（EditorApplication.timeSinceStartup 秒）。</summary>
        private double _copiedFlashUntil;

        /// <summary>菜单入口：打开或聚焦 AI 助手窗口。</summary>
        [MenuItem(MenuPath)]
        public static void Open()
        {
            OpenWindow();
        }

        /// <summary>W4-02：菜单入口「Tools/AI 助手/审查选中脚本」——打开窗口并对当前选中的 .cs 发起审查请求（先打印审查输入日志）。</summary>
        [MenuItem(ReviewMenuPath)]
        public static void ReviewSelectedScriptFromMenu()
        {
            OpenWindow().ReviewSelectedScript();
        }

        /// <summary>打开 / 聚焦 AI 助手窗口并返回实例（供菜单入口复用，避免重复写 GetWindow 参数）。</summary>
        internal static AIAssistantWindow OpenWindow()
        {
            AIAssistantWindow window = GetWindow<AIAssistantWindow>(WindowTitle);
            // W4-01 起窗口多了「审查输入」区、W4-03 起多了「审查结果」列表、W4-05 起多了报告导出按钮行、
            // W5-01 起又多了「脚本生成」结果区（保存路径 + 检查清单 + 代码预览），最小高度相应调高，避免输出区被挤得只剩一条缝。
            window.minSize = new Vector2(440f, 640f);
            window.Show();
            return window;
        }

        private void OnGUI()
        {
            // W5-02 修正：整个窗口套一层纵向滚动。此前各区块直接堆在窗口里，当「脚本生成」预览 / 审查结果较高时，
            // 底部「输出」区会被 IMGUI 挤压到接近 0 高（看不到代码或只能看到一两行）；外层滚动保证每个区块都有完整高度。
            _windowScroll = EditorGUILayout.BeginScrollView(_windowScroll);

            DrawHeader();
            DrawInputArea();
            DrawReviewInputArea();
            DrawActionBar();
            DrawToolCallArea();
            DrawGenerateResultArea();
            DrawReviewResultArea();
            DrawOutputArea();

            EditorGUILayout.EndScrollView();

            // W6-02：窗口底部固定显示最近一次请求的耗时 / token / 费用估算（放在外层滚动之外，始终可见）。
            DrawUsageFooter();
        }

        private void OnEnable()
        {
            // W3-03：读取上次的 System Prompt 开关（默认开启）。
            _useSystemPrompt = EditorPrefs.GetBool(UseSystemPromptPrefKey, true);

            // W3-04：读取「附上选中脚本」开关，并监听 Project 窗口的选中变化实时刷新状态提示。
            _attachSelectedScript = EditorPrefs.GetBool(AttachSelectedScriptPrefKey, true);
            Selection.selectionChanged -= OnSelectionChanged;
            Selection.selectionChanged += OnSelectionChanged;
            RefreshSelectedScript();

            // W3-05：输出片段缓存与「已复制 ✓」回退计时；update 只在复制提示未过期时做一次清理重绘。
            _outputSegments = CodeBlockParser.Parse(_outputText);
            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.update += OnEditorUpdate;

            // W6-01：缓存顶部参数摘要（只在打开 / 获得焦点时读一次配置，不在 OnGUI 每帧读文件）。
            RefreshHeaderSummary();
        }

        /// <summary>W6-01：窗口重新获得焦点时刷新顶部参数摘要（例如刚在设置页改了模型 / 温度 / 超时）。</summary>
        private void OnFocus()
        {
            RefreshHeaderSummary();
        }

        /// <summary>W6-01：重新读取当前配置与请求参数，生成顶部参数摘要（用于确认「改设置后无需重启即生效」）。</summary>
        private void RefreshHeaderSummary()
        {
            LLMConfig config = LLMConfig.Load();
            string requestText = LLMRequestSettings.FormatSummary();
            _headerConfigSummary = config.IsValid
                ? $"当前参数：模型 {config.Model} · {requestText}（在「设置…」中修改，下一次请求立即生效）"
                : $"当前参数：{requestText}；配置不可用：{config.ValidationError}";
        }

        /// <summary>W6-01：切换顶部状态条并重绘。</summary>
        private void SetHeaderStatus(HeaderStatusKind kind, string detail)
        {
            _headerStatusKind = kind;
            _headerStatusDetail = detail ?? string.Empty;
            Repaint();
        }

        /// <summary>W6-01：请求结束时若仍停留在「请求中」则恢复为「就绪」（finally 调用，由调用方统一 Repaint）。</summary>
        private void ResetBusyHeaderStatus()
        {
            if (_headerStatusKind == HeaderStatusKind.Busy)
            {
                _headerStatusKind = HeaderStatusKind.Ready;
                _headerStatusDetail = string.Empty;
            }
        }

        /// <summary>W6-01：按请求结果切换状态条——成功 / 用户主动停止回到「就绪」，失败显示「出错：原因」。</summary>
        private void ApplyResultHeaderStatus(LLMResult result)
        {
            if (result.IsSuccess || result.Kind == LLMResult.ErrorKind.Cancelled)
            {
                SetHeaderStatus(HeaderStatusKind.Ready, null);
            }
            else
            {
                SetHeaderStatus(HeaderStatusKind.Error, result.ErrorMessage);
            }
        }

        /// <summary>W6-01：状态条文案（纯函数，便于单测）：就绪 / 请求中…（操作）/ 出错：原因。</summary>
        internal static string FormatHeaderStatus(HeaderStatusKind kind, string detail)
        {
            switch (kind)
            {
                case HeaderStatusKind.Busy:
                    return string.IsNullOrWhiteSpace(detail) ? "请求中…" : $"请求中…（{detail.Trim()}）";
                case HeaderStatusKind.Error:
                    return $"出错：{(string.IsNullOrWhiteSpace(detail) ? "未知错误" : detail.Trim())}";
                default:
                    return "就绪";
            }
        }

        /// <summary>W6-01：状态条颜色类型（就绪中性 / 请求中信息 / 出错红色）。</summary>
        internal static MessageType GetHeaderStatusMessageType(HeaderStatusKind kind)
        {
            switch (kind)
            {
                case HeaderStatusKind.Busy:
                    return MessageType.Info;
                case HeaderStatusKind.Error:
                    return MessageType.Error;
                default:
                    return MessageType.None;
            }
        }

        private void OnDisable()
        {
            // 窗口关闭时取消进行中的请求，避免请求完成后回写已销毁的窗口；同时取消选中事件与 update 订阅。
            Selection.selectionChanged -= OnSelectionChanged;
            EditorApplication.update -= OnEditorUpdate;
            _requestCts?.Cancel();
        }

        /// <summary>W3-04：Project 窗口选中项变化时重新读取脚本信息并重绘状态区。</summary>
        private void OnSelectionChanged()
        {
            RefreshSelectedScript();
            Repaint();
        }

        /// <summary>
        /// W3-04：刷新窗口中显示的选中脚本缓存（路径、字符数、token 估算、是否截断）。
        /// 只读一次文件用于展示；真正发送时 SendAsync 会再读一次，保证发送的是磁盘上的最新内容。
        /// </summary>
        private void RefreshSelectedScript()
        {
            if (ContextPacker.TryReadSelectedScript(out ContextPacker.PackedScript script, out string error))
            {
                _selectedScript = script;
                _selectionError = null;
            }
            else
            {
                _selectedScript = null;
                _selectionError = error;
            }

            // W4-01：审查输入与上下文打包读的是同一个选中脚本，但审查要全文 + 带行号（不截断），所以单独刷新一份。
            RefreshReviewInput();
        }

        /// <summary>
        /// W4-01：刷新审查输入缓存（读取选中 .cs 全文并生成带行号文本与统计）；选不中时记录中文原因。
        /// 不打印 Console 日志——只有点击按钮或菜单入口 <see cref="ReviewSelectedScript"/> 发起审查时才验收式打印。
        /// </summary>
        private void RefreshReviewInput()
        {
            if (ScriptReviewInput.TryReadSelectedScript(out ScriptReviewInput.ReviewInput review, out string error))
            {
                _reviewInput = review;
                _reviewError = null;
            }
            else
            {
                _reviewInput = null;
                _reviewError = error;
            }
        }

        /// <summary>
        /// W4-02：点击「审查选中脚本」/ 菜单入口——重新读盘拿最新选中脚本并发起审查请求
        /// （不等待，结果由 <see cref="ReviewSelectedScriptAsync"/> 回写界面）。请求进行中忽略重复点击。
        /// </summary>
        private void ReviewSelectedScript()
        {
            if (_isSending)
            {
                return;
            }

            _ = ReviewSelectedScriptAsync();
        }

        /// <summary>
        /// W4-02：审查选中脚本的主链路：
        /// 刷新审查输入（失败打 Warning 并中止，不发请求）→ 读配置 → 拼审查 user message（带行号全文）
        /// → 用审查专用 System Prompt（<see cref="ReviewPrompt.System"/>）流式请求 LLMClient（原始回复实时显示）
        /// → 成功后用 <see cref="ReviewResultParser.Parse"/> 解析 JSON 数组：
        ///   成功：缓存结构化结果，输出区与 Console 给出条数 / 严重度统计（含跳过与行号越界提示）；
        ///   失败：保留原始回复并追加「降级显示」说明，Console 打解析失败原因；
        /// 取消 / 失败与普通发送一致（保留已输出内容、按钮恢复「发送」）。
        /// 审查请求固定使用审查 Prompt，不受「使用 System Prompt」开关影响（普通问答的三节结构与 JSON 数组冲突）。
        /// </summary>
        private async Task ReviewSelectedScriptAsync()
        {
            RefreshReviewInput();
            if (_reviewInput == null)
            {
                Debug.LogWarning($"[AI 助手] 无法审查选中脚本：{_reviewError}");
                SetHeaderStatus(HeaderStatusKind.Error, _reviewError ?? "未选中可审查的 .cs 脚本");
                return;
            }

            // W4-03：新一次审查开始（含配置校验失败）先清掉上一次的问题列表 / 定位提示，避免旧脚本的问题残留造成误解。
            ResetReviewResultState();

            LLMConfig config = LLMConfig.Load();
            ScriptReviewInput.ReviewInput input = _reviewInput;
            if (!config.IsValid)
            {
                AppendOutput($"> [审查] {input.AssetPath}\n[配置错误] {config.ValidationError}\n\n");
                SetHeaderStatus(HeaderStatusKind.Error, config.ValidationError);
                return;
            }

            string userMessage = ReviewPrompt.BuildUserMessage(input);

            _isSending = true;
            _isReviewing = true;
            SetHeaderStatus(HeaderStatusKind.Busy, "审查");
            _stopRequested = false;
            _stopStopwatch = null;
            _lastReviewedInput = input;
            // W4-05：记录本次审查的模型名，导出报告时写进元信息（配置在请求发出前已校验有效）。
            _lastReviewModel = config.Model;
            _requestCts = new CancellationTokenSource();

            // 验收依据：先打印审查输入日志（与 W4-01 同口径），再打印本次审查请求的 Prompt 与 token 粗估。
            Debug.Log(ScriptReviewInput.FormatLog(input));
            Debug.Log(FormatReviewRequestLog(input, userMessage));

            AppendOutput($"> [审查] {input.AssetPath}（{input.LineCount:N0} 行）\n");
            AppendOutput(
                $"[审查] 使用审查 System Prompt（{ReviewPrompt.System.Length:N0} 字符），要求返回 JSON 数组：" +
                $"{ReviewPrompt.FieldLine} / {ReviewPrompt.FieldSeverity} / {ReviewPrompt.FieldIssue} / {ReviewPrompt.FieldSuggestion}。\n");
            Repaint();

            bool receivedAnyDelta = false;
            int receivedChars = 0;

            try
            {
                LLMClient client = LLMRequestSettings.CreateClient(config);
                LLMResult result = await client.SendChatStreamAsync(
                    userMessage,
                    delta =>
                    {
                        if (this == null)
                        {
                            return; // 窗口在等待期间被关闭
                        }

                        receivedAnyDelta = true;
                        receivedChars += delta.Length;
                        AppendOutput(delta);
                    },
                    _requestCts.Token,
                    ReviewPrompt.System);

                if (this == null)
                {
                    return; // 窗口在等待期间被关闭
                }

                // W6-02：先记录本次请求的用量（耗时 / token / 费用估算 + 追加日志），再更新状态条与输出区。
                RecordRequestUsage(UsageScenario.Review, config.Model, result, userMessage, result.Content);
                ApplyResultHeaderStatus(result);
                string separator = receivedAnyDelta ? "\n" : string.Empty;

                if (result.IsSuccess)
                {
                    // W4-02 验收依据：模型原始回复能解析成结构化问题列表；失败时保留原文并标注降级。
                    CodeReviewResult review = ReviewResultParser.Parse(result.Content, input.LineCount);
                    _lastReviewResult = review;
                    // W4-03：排序结果缓存一次（高 → 中 → 低、同行号升序），列表 UI 直接遍历，不在 OnGUI 每帧重新排序。
                    _sortedReviewIssues = review.IsSuccess ? review.GetSortedIssues() : new List<ReviewIssue>();
                    Debug.Log(FormatReviewResultLog(review));

                    AppendOutput($"{separator}{FormatReviewOutputNotice(review)}\n");
                    AppendOutput(
                        $"（tokens: prompt={result.PromptTokens}, completion={result.CompletionTokens}, total={result.TotalTokens}）\n\n");
                }
                else if (result.Kind == LLMResult.ErrorKind.Cancelled)
                {
                    AppendOutput($"{separator}[已停止] {FormatStoppedMessage(receivedChars)}\n\n");
                }
                else
                {
                    // 重试过才标注尝试次数，避免首次失败时输出显得啰嗦。
                    string attemptsText = result.Attempts > 1 ? $"（共尝试 {result.Attempts} 次）" : string.Empty;
                    AppendOutput($"{separator}[请求失败] {result.ErrorMessage}{attemptsText}\n\n");
                }
            }
            catch (Exception ex)
            {
                // LLMClient 已把网络/解析问题转成 LLMResult；这里兜底处理未预期异常，避免静默丢失。
                Debug.LogError($"[AI 助手] 审查时发生未预期异常：{ex}");
                if (this != null)
                {
                    SetHeaderStatus(HeaderStatusKind.Error, ex.Message);
                    string separator = receivedAnyDelta ? "\n" : string.Empty;
                    AppendOutput($"{separator}[请求失败] 未预期异常：{ex.Message}\n\n");
                }
            }
            finally
            {
                bool stopRequestedByUser = _stopRequested;
                long stopElapsedMilliseconds = _stopStopwatch != null ? _stopStopwatch.ElapsedMilliseconds : 0;

                CancellationTokenSource cts = _requestCts;
                _requestCts = null;
                _isSending = false;
                ResetBusyHeaderStatus();
                _isReviewing = false;
                _stopRequested = false;
                _stopStopwatch = null;
                cts?.Dispose();

                if (stopRequestedByUser)
                {
                    Debug.Log(
                        $"[AI 助手] 审查请求已停止：点击停止到结束耗时 {stopElapsedMilliseconds} ms，已保留 {receivedChars} 字符，按钮已恢复为「发送」。");
                }

                if (this != null)
                {
                    Repaint();
                }
            }
        }

        private void DrawHeader()
        {
            EditorGUILayout.LabelField("向大模型提问", EditorStyles.boldLabel);
            // W6-01：状态条（就绪 / 请求中…（操作）/ 出错：原因）+ 当前生效参数（模型 · 温度 · 最大 token · 超时）。
            EditorGUILayout.HelpBox(
                FormatHeaderStatus(_headerStatusKind, _headerStatusDetail),
                GetHeaderStatusMessageType(_headerStatusKind));
            if (!string.IsNullOrEmpty(_headerConfigSummary))
            {
                EditorGUILayout.LabelField(_headerConfigSummary, EditorStyles.wordWrappedMiniLabel);
            }
            // W5-02 修正：长说明默认折叠成一行，否则在窄窗口里会占据大半屏，把「脚本生成」区与保存按钮挤出可见范围。
            EditorGUILayout.LabelField(
                "流程：输入需求 → 点「生成脚本」→ 在「脚本生成」区点「保存到 Assets/Editor/Generated」→ 弹确认框 → 保存并刷新编译。",
                EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.LabelField(
                "工具调用（W5-04）：输入框写指令（如「给所有 Cube 加 Prop_ 前缀并标记 static」）→ 点「执行 AI 操作」→ 确认框点「执行」→ 自动改场景（Ctrl+Z 可撤销）→ 模型总结。",
                EditorStyles.wordWrappedMiniLabel);
            _showHeaderHelp = EditorGUILayout.Foldout(_showHeaderHelp, "使用说明（点击展开 / 收起）", true);
            if (!_showHeaderHelp)
            {
                EditorGUILayout.Space(4f);
                return;
            }

            EditorGUILayout.HelpBox(
                $"流式输出：回复逐块显示（逐字出现）。超过设置的超时时间（默认 {LLMClient.DefaultTimeoutSeconds} 秒，可在「设置…」修改）没有收到新内容视为超时；" +
                $"在输出任何内容前失败会自动重试最多 {LLMClient.DefaultMaxRetries} 次（已输出后不重试，避免重复）。\n" +
                "请求中主按钮会变成「停止」：点击后立即中止请求并保留已输出内容，结束后可再次发送。\n" +
                "默认使用 System Prompt（Unity 资深工具工程师 + 固定输出「结论 / 代码 / 注意事项」）；可取消勾选做「有无 System Prompt」对比，Console 会打印结构检查结果。\n" +
                $"勾选「附上选中的 .cs 脚本」后，会把 Project 窗口选中的脚本拼到问题前（单文件最多 {ContextPacker.MaxScriptChars:N0} 字符，超出截断并在窗口与输出区提示）。\n" +
                "回复里的 ``` 代码块会自动用等宽字体单独显示，并带「复制代码」按钮（复制内容不含围栏，流式输出中未闭合的代码块也可复制）。\n" +
                "「审查输入」区（W4-01）：显示选中 .cs 的文件名 / 总行数 / 字符数，可展开预览带行号文本（`N | 原文`）。\n" +
                "点「审查选中脚本」或菜单 Tools/AI 助手/审查选中脚本 会用审查专用 Prompt 发起请求（固定六类审查项，要求返回 JSON 数组 " +
                "line / severity / issue / suggestion）；解析成功在输出区与 Console 给出统计，解析失败保留原始回复并标注「降级显示」。\n" +
                "「审查结果」区（W4-03）：把解析出的问题按严重度（高 → 中 → 低、同行号升序）显示为可点击列表；点击条目或「定位」用 " +
                "AssetDatabase.OpenAsset 打开脚本并跳到对应行（行号越界时定位到最后一行并提示；打开失败把位置写入剪贴板兜底），" +
                "右侧「复制」把 `路径:行号 + 问题 + 建议` 写入剪贴板；解析失败 / 0 条时给出对应说明。\n" +
                "报告导出（W4-05）：审查结果下方「导出报告 (.md)」把问题清单 + 修复前后对比写入项目根目录" +
                "（review-report-时间戳.md 并同步刷新 review-report.md）；「复制报告」/「复制问题清单」把 Markdown 写入剪贴板" +
                "（「修复后」是模型建议方向，需人工核对后再改代码）。\n" +
                "脚本生成（W5-01）：在上方输入框写需求（如「批量给选中的物体加前缀」「创建常用文件夹」「检查缺失 Script 的物体」），" +
                "点操作栏「生成脚本」——模型只输出一个完整 C# 文件（单个 public class、含 using 与 [MenuItem]、无占位符），" +
                "窗口「脚本生成」区显示类名、建议保存路径 Assets/Editor/Generated/{类名}.cs、检查清单与代码预览并可「复制脚本」；" +
                "保存脚本（W5-02）：点「保存到 Assets/Editor/Generated」会先弹确认框（同名文件提示将覆盖），" +
                "只允许写入该目录、保存后触发 Unity 刷新编译，不会自动执行生成的脚本。\n" +
                "工具调用（W5-03）：在输入框写指令（如「把 Cube 改名」），点「工具调用」区「仅测试选择」——" +
                "请求附带 4 个工具 Schema（create_object / rename_objects / set_property / add_component），" +
                "模型只返回要调用的工具名与参数 JSON，窗口只展示不执行。\n" +
                "工具执行（W5-04）：点「执行 AI 操作」——模型返回 tool call 后先弹确认框（列出将要执行的工具与参数），" +
                "点「执行」后由 ToolExecutor 调用 Unity Editor API 改场景（全部注册 Undo，可用 Ctrl+Z 撤销；" +
                "找不到对象 / 组件只报错不硬改）；执行结果作为 role = \"tool\" 消息回传给模型，由模型用中文总结。" +
                $"若任务未完成，模型可继续请求工具（最多 {ToolAgentPrompt.MaxToolRounds} 轮工具调用，之后不带 tools 再请求一次强制总结）。\n" +
                "请求参数与状态（W6-01）：窗口顶部显示「就绪 / 请求中 / 出错」状态与当前参数（模型 · 温度 · 最大 token · 超时）；"
                + "在「设置…」里修改温度 / 最大 token / 超时并点「应用请求参数」，下一次请求立即生效，无需重启或重新编译。"
                + "\nKey 来源（环境变量 / 临时输入 / 仓库外本地配置）见左侧「设置…」；请求体与结果打印到 Console。",
                MessageType.Info);
            EditorGUILayout.Space(4f);
        }

        private void DrawInputArea()
        {
            EditorGUILayout.LabelField("输入", EditorStyles.boldLabel);
            _inputText = EditorGUILayout.TextArea(_inputText, GUILayout.Height(80f), GUILayout.ExpandWidth(true));
            EditorGUILayout.LabelField($"{_inputText.Length} 字", EditorStyles.miniLabel);

            // W3-03：System Prompt 开关（请求进行中禁用，避免误解「改开关能影响已发出的请求」）。
            using (new EditorGUI.DisabledScope(_isSending))
            {
                bool useSystemPrompt = EditorGUILayout.ToggleLeft(
                    "使用 System Prompt（Unity 资深工具工程师 + 固定输出：结论 / 代码 / 注意事项）",
                    _useSystemPrompt);
                if (useSystemPrompt != _useSystemPrompt)
                {
                    _useSystemPrompt = useSystemPrompt;
                    EditorPrefs.SetBool(UseSystemPromptPrefKey, _useSystemPrompt);
                }

                // W3-04：「附上选中脚本」开关；切换后立刻刷新一次状态，避免沿用切换前的缓存。
                bool attachSelectedScript = EditorGUILayout.ToggleLeft(
                    $"附上选中的 .cs 脚本（拼到问题前，单文件最多 {ContextPacker.MaxScriptChars:N0} 字符，超出截断）",
                    _attachSelectedScript);
                if (attachSelectedScript != _attachSelectedScript)
                {
                    _attachSelectedScript = attachSelectedScript;
                    EditorPrefs.SetBool(AttachSelectedScriptPrefKey, _attachSelectedScript);
                    RefreshSelectedScript();
                }
            }

            if (_attachSelectedScript)
            {
                DrawContextStatus();
            }
        }

        /// <summary>
        /// W3-04：在输入区下方显示当前选中脚本的打包预览——路径、已用字符 / token 估算、截断提示。
        /// 选不中可用脚本时只提示原因（仍可发送，只是本次不带脚本上下文），不弹阻塞对话框。
        /// </summary>
        private void DrawContextStatus()
        {
            if (_selectedScript != null)
            {
                ContextPacker.PackedScript script = _selectedScript;
                int systemPromptChars = _useSystemPrompt ? SystemPrompt.Default.Length : 0;
                int inputTokensEstimate = ContextPacker.EstimateInputTokens(systemPromptChars, script, _inputText.Trim());

                string message =
                    $"已选脚本：{script.AssetPath}\n" +
                    $"脚本用量：{ContextPacker.FormatUsage(script)}\n";
                if (script.Truncated)
                {
                    message += $"已超出单文件预算：只发送前 {script.UsedChars:N0} 字符，剩余 {script.OmittedChars:N0} 字符不会发给模型。\n";
                }

                message +=
                    $"本次输入估算：约 {inputTokensEstimate:N0} tokens" +
                    $"（System Prompt {systemPromptChars:N0} 字符 + 脚本 {script.UsedChars:N0} 字符 + 问题 {_inputText.Trim().Length:N0} 字符；" +
                    "实际以回复里的 prompt_tokens 为准）";

                EditorGUILayout.HelpBox(message, script.Truncated ? MessageType.Warning : MessageType.Info);
            }
            else
            {
                string reason = string.IsNullOrEmpty(_selectionError)
                    ? "请先在 Project 窗口选中一个 .cs 脚本"
                    : _selectionError;
                EditorGUILayout.HelpBox(
                    $"未附带脚本：{reason}\n（仍可直接发送，本次不会带上脚本内容；关闭上方开关可隐藏此提示）",
                    MessageType.Warning);
            }
        }

        /// <summary>
        /// W4-01：审查输入区——显示当前选中脚本的文件名 / 总行数 / 字符数 / 带行号后估算，
        /// 可折叠预览前 10 行带行号文本；选不中 .cs 时给出黄色提示（未选中 / 场景对象 / 文件夹 / 非 .cs / 读取失败）。
        /// </summary>
        private void DrawReviewInputArea()
        {
            EditorGUILayout.LabelField("审查输入（W4-01）", EditorStyles.boldLabel);
            if (_reviewInput != null)
            {
                EditorGUILayout.HelpBox(
                    ScriptReviewInput.FormatSummary(_reviewInput),
                    _reviewInput.ExceedsBudget ? MessageType.Warning : MessageType.Info);

                _showReviewPreview = EditorGUILayout.Foldout(
                    _showReviewPreview,
                    $"预览带行号文本（前 {ScriptReviewInput.DefaultPreviewLines} 行）",
                    true);
                if (_showReviewPreview)
                {
                    EditorGUILayout.LabelField(
                        ScriptReviewInput.BuildPreview(_reviewInput),
                        EditorStyles.wordWrappedMiniLabel);
                }
            }
            else
            {
                string reason = string.IsNullOrEmpty(_reviewError)
                    ? "请先在 Project 窗口选中一个 .cs 脚本"
                    : _reviewError;
                EditorGUILayout.HelpBox($"审查输入：{reason}", MessageType.Warning);
            }

            EditorGUILayout.Space(4f);
        }

        private void DrawActionBar()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("设置…", GUILayout.Width(64f), GUILayout.Height(24f)))
                {
                    AIAssistantSettingsWindow.Open();
                }

                // W4-02：读取选中 .cs 全文并发起审查请求（审查专用 Prompt，结果解析为 JSON 问题列表，失败降级纯文本）。
                using (new EditorGUI.DisabledScope(_isSending))
                {
                    if (GUILayout.Button("审查选中脚本", GUILayout.Width(96f), GUILayout.Height(24f)))
                    {
                        ReviewSelectedScript();
                    }
                }

                // W5-01：按输入框需求生成一个完整的 Editor 工具脚本（只生成并显示，保存由「脚本生成」区的按钮确认后落盘）。
                using (new EditorGUI.DisabledScope(_isSending))
                {
                    if (GUILayout.Button("生成脚本", GUILayout.Width(78f), GUILayout.Height(24f)))
                    {
                        GenerateScript();
                    }
                }

                GUILayout.FlexibleSpace();

                // W3-02：主按钮在「发送 / 停止 / 正在停止…」之间切换，不再另设「取消」小按钮。
                PrimaryButtonState primary = GetPrimaryButtonState(
                    _isSending,
                    _stopRequested,
                    hasInput: !string.IsNullOrWhiteSpace(_inputText));

                using (new EditorGUI.DisabledScope(!primary.Enabled))
                {
                    if (GUILayout.Button(primary.Label, GUILayout.Width(84f), GUILayout.Height(24f)))
                    {
                        if (primary.Action == PrimaryButtonAction.Stop)
                        {
                            RequestStop();
                        }
                        else if (primary.Action == PrimaryButtonAction.Send)
                        {
                            Send();
                        }
                    }
                }

                using (new EditorGUI.DisabledScope(_isSending))
                {
                    if (GUILayout.Button("清空", GUILayout.Width(70f), GUILayout.Height(24f)))
                    {
                        Clear();
                    }
                }
            }

            EditorGUILayout.Space(4f);
        }

        /// <summary>
        /// W5-03 / W5-04：工具调用区——两个入口：
        /// - 「执行 AI 操作」：请求模型（附带 4 个工具定义）→ 模型返回 tool call → 弹确认框 → 执行（ToolExecutor，注册 Undo）
        ///   → 把结果作为 tool 消息回传 → 模型总结；任务未完成时最多允许 <see cref="ToolAgentPrompt.MaxToolRounds"/> 轮工具调用；
        /// - 「仅测试选择」：只展示模型返回的 tool call（工具名 + 参数 JSON），不弹确认框、不执行任何场景操作。
        /// 有执行结果时在每条调用下方显示 ✓ / ✗ 结果行。
        /// </summary>
        private void DrawToolCallArea()
        {
            EditorGUILayout.LabelField("工具调用（W5-04：确认后执行 + 结果回传）", EditorStyles.boldLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(_isSending))
                {
                    if (GUILayout.Button(
                            new GUIContent(
                                "执行 AI 操作",
                                "用输入框的指令请求模型（附带 4 个工具定义）：模型返回 tool call 后先弹确认框，确认后调用 Unity Editor API 执行" +
                                "（自动注册 Undo，可用 Ctrl+Z 撤销），再把执行结果回传给模型总结；最多 " +
                                ToolAgentPrompt.MaxToolRounds + " 轮工具调用。"),
                            GUILayout.Height(22f),
                            GUILayout.Width(112f)))
                    {
                        RunToolAgent();
                    }

                    if (GUILayout.Button(
                            new GUIContent(
                                "仅测试选择",
                                "只让模型返回 tool call（工具名 + 参数 JSON），不弹确认框、不执行任何场景操作。"),
                            GUILayout.Height(22f),
                            GUILayout.Width(88f)))
                    {
                        SelectTool();
                    }
                }

                EditorGUILayout.LabelField(
                    "写「给所有 Cube 加 Prop_ 前缀并标记 static」→ 点「执行 AI 操作」",
                    EditorStyles.wordWrappedMiniLabel);
            }

            if (_isRunningToolAgent)
            {
                EditorGUILayout.LabelField("（正在执行 AI 操作：请求 → 确认 → 执行 → 回传结果…）", EditorStyles.wordWrappedMiniLabel);
            }
            else if (_isSelectingTool)
            {
                EditorGUILayout.LabelField("（正在请求模型选择工具…）", EditorStyles.wordWrappedMiniLabel);
            }
            else if (_lastToolCalls.Count > 0)
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    for (int i = 0; i < _lastToolCalls.Count; i++)
                    {
                        ToolCall call = _lastToolCalls[i];
                        EditorGUILayout.LabelField($"{i + 1}. {call.Name}", EditorStyles.boldLabel);
                        EditorGUILayout.LabelField(
                            string.IsNullOrEmpty(call.ArgumentsJson) ? "（无参数）" : call.ArgumentsJson,
                            EditorStyles.wordWrappedMiniLabel);
                        if (_lastToolResults != null && i < _lastToolResults.Count && _lastToolResults[i] != null)
                        {
                            EditorGUILayout.LabelField(_lastToolResults[i].FormatLine(), EditorStyles.wordWrappedMiniLabel);
                        }
                    }
                }
            }
            else if (string.IsNullOrEmpty(_lastToolCallStatus))
            {
                EditorGUILayout.LabelField(
                    "（尚无工具调用：在上方输入框写指令后点「执行 AI 操作」；执行前会弹确认框，改动可用 Ctrl+Z 撤销）",
                    EditorStyles.wordWrappedMiniLabel);
            }

            if (!string.IsNullOrEmpty(_lastToolCallStatus))
            {
                EditorGUILayout.LabelField(_lastToolCallStatus, EditorStyles.wordWrappedMiniLabel);
            }

            EditorGUILayout.Space(4f);
        }

        /// <summary>
        /// W4-03：审查结果区——把最近一次审查解析出的问题按严重度排序展示为可点击列表。
        /// 五种状态：尚无结果 / 正在审查 / 解析降级（提示看下方原文）/ 0 条问题 / 有 N 条问题。
        /// 有结果时：每条卡片显示「严重度 + 行号 + 问题 + 建议」，点击卡片或「定位」调用
        /// <see cref="ReviewIssueLocator.TryOpenAtLine"/>（AssetDatabase.OpenAsset）打开脚本并跳到对应行，
        /// 「复制」把「路径:行号 + 问题 + 建议」写入剪贴板；行号越界 / 打开失败的结果提示显示在列表下方。
        /// W4-05 起列表下方增加「导出报告 (.md)」「复制报告」「复制问题清单」：
        /// 导出把问题清单 + 修复前后对比写入项目根目录（时间戳文件 + 固定名 review-report.md），复制写入剪贴板。
        /// </summary>
        private void DrawReviewResultArea()
        {
            EditorGUILayout.LabelField("审查结果（W4-03）", EditorStyles.boldLabel);

            if (_lastReviewResult == null)
            {
                string hint = _isReviewing
                    ? "（正在审查，完成后在此显示问题列表…）"
                    : "（尚无审查结果：选中 .cs 后点击「审查选中脚本」，问题列表会按严重度显示在这里）";
                EditorGUILayout.LabelField(hint, EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.Space(4f);
                return;
            }

            if (_lastReviewResult.IsFallback)
            {
                EditorGUILayout.HelpBox(
                    $"结构化解析失败（{_lastReviewResult.Error}），已按纯文本显示在下方输出区；无法生成可点击问题列表，可重试或直接看原文。",
                    MessageType.Warning);
                EditorGUILayout.Space(4f);
                return;
            }

            if (_sortedReviewIssues.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    $"审查完成：{GetReviewedFileName()} 未发现问题（模型返回空数组 []）。",
                    MessageType.Info);
                EditorGUILayout.Space(4f);
                return;
            }

            EditorGUILayout.LabelField(
                $"{GetReviewedFileName()}：共 {_sortedReviewIssues.Count} 条问题，按严重度（高 → 中 → 低、同行号升序）排序。" +
                "点击条目或「定位」打开脚本并跳到对应行；「复制」写入剪贴板；下方可导出或复制完整报告。",
                EditorStyles.wordWrappedMiniLabel);

            // 问题条数上限 8（Prompt 约束），高度随条数自适应并封顶，超出在列表内滚动，避免挤压下方输出区。
            float listHeight = Mathf.Clamp(_sortedReviewIssues.Count * 84f + 8f, 100f, 260f);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                // 使用默认样式滚动（不传自定义滚动条样式），避免 DarkSkin 下 horizontalscrollbardownbutton 找不到的警告。
                _reviewIssueScroll = EditorGUILayout.BeginScrollView(_reviewIssueScroll, GUILayout.Height(listHeight));
                for (int i = 0; i < _sortedReviewIssues.Count; i++)
                {
                    DrawReviewIssueItem(i, _sortedReviewIssues[i]);
                }

                EditorGUILayout.EndScrollView();
            }

            if (!string.IsNullOrEmpty(_lastLocateStatus))
            {
                EditorGUILayout.LabelField(_lastLocateStatus, EditorStyles.wordWrappedMiniLabel);
            }

            // W4-05：报告导出 / 复制入口（只有解析成功且有 N 条问题时才显示——无问题时没有可导出的报告）。
            DrawReviewExportBar();

            EditorGUILayout.Space(4f);
        }

        /// <summary>
        /// W4-05：审查结果下方的导出按钮行——「导出报告 (.md)」「复制报告」「复制问题清单」。
        /// 导出常驻显示，复制按钮在点击后 1.5 秒内短暂显示「已复制 ✓」；结果显示在按钮下方状态行。
        /// </summary>
        private void DrawReviewExportBar()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("导出报告 (.md)", GUILayout.Height(22f), GUILayout.ExpandWidth(true)))
                {
                    ExportReviewReport();
                }

                bool reportCopied = _copiedExportKind == CopiedExportReport &&
                                    EditorApplication.timeSinceStartup < _copiedExportFlashUntil;
                if (GUILayout.Button(reportCopied ? "已复制 ✓" : "复制报告", GUILayout.Height(22f), GUILayout.Width(82f)))
                {
                    CopyReviewReport();
                }

                bool listCopied = _copiedExportKind == CopiedExportIssueList &&
                                  EditorApplication.timeSinceStartup < _copiedExportFlashUntil;
                if (GUILayout.Button(listCopied ? "已复制 ✓" : "复制问题清单", GUILayout.Height(22f), GUILayout.Width(96f)))
                {
                    CopyReviewIssueList();
                }
            }

            if (!string.IsNullOrEmpty(_lastReviewExportStatus))
            {
                EditorGUILayout.LabelField(_lastReviewExportStatus, EditorStyles.wordWrappedMiniLabel);
            }
        }

        /// <summary>最近一次审查对应的脚本文件名（供结果区标题与提示使用，不随 Project 窗口选中项变化）。</summary>
        private string GetReviewedFileName()
        {
            if (_lastReviewedInput == null)
            {
                return "（未知脚本）";
            }

            return string.IsNullOrEmpty(_lastReviewedInput.FileName)
                ? _lastReviewedInput.AssetPath ?? "（未知脚本）"
                : _lastReviewedInput.FileName;
        }

        /// <summary>
        /// W4-03：绘制一条问题——左侧整块卡片是按钮（点击即定位，多行自动折行、高度按宽度预算），
        /// 右侧窄列是「定位」「复制」两个明确入口（复制点击后短暂显示「已复制 ✓」）。
        /// 定位用的是最近一次审查的脚本快照（<see cref="_lastReviewedInput"/>），而不是当前 Project 选中项，
        /// 避免审查后切换选中导致跳到别的文件。
        /// </summary>
        private void DrawReviewIssueItem(int index, ReviewIssue issue)
        {
            int scriptLineCount = _lastReviewedInput != null ? _lastReviewedInput.LineCount : 0;
            string cardText = ReviewIssueLocator.FormatIssueCardText(issue, scriptLineCount);
            GUIStyle cardStyle = GetIssueCardStyle();
            // 扣掉左右留白、滚动条与右侧按钮列后按略窄宽度估算高度，宁可多留一行也不裁掉建议文本。
            float availableWidth = Mathf.Max(120f, EditorGUIUtility.currentViewWidth - 160f);
            float cardHeight = Mathf.Max(48f, cardStyle.CalcHeight(new GUIContent(cardText), availableWidth) + 12f);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(cardText, cardStyle, GUILayout.Height(cardHeight), GUILayout.ExpandWidth(true)))
                {
                    LocateIssue(issue);
                }

                using (new EditorGUILayout.VerticalScope(GUILayout.Width(68f)))
                {
                    if (GUILayout.Button("定位", GUILayout.Height(22f)))
                    {
                        LocateIssue(issue);
                    }

                    bool copied = _copiedIssueIndex == index && EditorApplication.timeSinceStartup < _copiedIssueFlashUntil;
                    if (GUILayout.Button(copied ? "已复制 ✓" : "复制", GUILayout.Height(22f)))
                    {
                        CopyIssue(index, issue);
                    }
                }
            }

            EditorGUILayout.Space(2f);
        }

        /// <summary>
        /// W4-03：问题卡片按钮样式（首次绘制时基于 GUI.skin.button 创建并缓存）——多行、自动折行、左上对齐、纯文本；
        /// 基于皮肤按钮样式保留悬停 / 点击反馈，让整张卡片可见即可点。
        /// </summary>
        private GUIStyle GetIssueCardStyle()
        {
            if (_issueCardStyle != null)
            {
                return _issueCardStyle;
            }

            _issueCardStyle = new GUIStyle(GUI.skin.button)
            {
                wordWrap = true,
                richText = false,
                alignment = TextAnchor.UpperLeft,
                fontSize = 12,
                padding = new RectOffset(8, 8, 6, 6),
                margin = new RectOffset(0, 0, 2, 2),
                clipping = TextClipping.Clip,
            };
            return _issueCardStyle;
        }

        /// <summary>
        /// W4-03：点击问题条目 / 「定位」——用最近一次审查的脚本快照定位：
        /// 行号在范围内直接打开并跳转；超出脚本总行数时钳制到最后一行并提示；
        /// 打开失败（脚本被删 / 改名 / 外部编辑器未配置）把「路径:行号」写入剪贴板兜底，仍可手动跳转。
        /// </summary>
        private void LocateIssue(ReviewIssue issue)
        {
            if (_lastReviewedInput == null || issue == null)
            {
                return;
            }

            string assetPath = _lastReviewedInput.AssetPath;
            bool opened = ReviewIssueLocator.TryOpenAtLine(
                assetPath,
                issue.Line,
                _lastReviewedInput.LineCount,
                out ReviewIssueLocator.LineTarget target,
                out string error);
            if (opened)
            {
                _lastLocateStatus = ReviewIssueLocator.FormatLocateStatus(assetPath, target);
                Debug.Log(ReviewIssueLocator.FormatLocateLog(assetPath, target));
            }
            else
            {
                // 兜底位置：能钳制到有效行就用钳制后的行号，否则用模型给的原行号。
                int clipboardLine = target.CanLocate ? target.TargetLine : issue.Line;
                string location = ReviewIssueLocator.FormatLocation(assetPath, clipboardLine);
                EditorGUIUtility.systemCopyBuffer = location;
                _lastLocateStatus = $"定位失败：{error}；已把位置 {location} 复制到剪贴板。";
                Debug.LogWarning(ReviewIssueLocator.FormatLocateFailedLog(assetPath, clipboardLine, error));
            }

            Repaint();
        }

        /// <summary>
        /// W4-03：把问题（路径:行号 + 严重度 + 问题 + 建议）写入剪贴板，按钮短暂显示「已复制 ✓」并打 Console 验收日志。
        /// 位置用的是最近一次审查的脚本路径与问题行号（不依赖当前 Project 选中项）。
        /// </summary>
        private void CopyIssue(int index, ReviewIssue issue)
        {
            if (_lastReviewedInput == null || issue == null)
            {
                return;
            }

            string assetPath = _lastReviewedInput.AssetPath;
            string clipboardText = ReviewIssueLocator.FormatIssueClipboardText(assetPath, issue);
            if (clipboardText.Length == 0)
            {
                return;
            }

            EditorGUIUtility.systemCopyBuffer = clipboardText;
            _copiedIssueIndex = index;
            _copiedIssueFlashUntil = EditorApplication.timeSinceStartup + 1.5;
            Debug.Log(ReviewIssueLocator.FormatCopyIssueLog(assetPath, issue));
            Repaint();
        }

        /// <summary>
        /// W4-05：点击「导出报告 (.md)」——把最近一次成功审查的问题清单 + 修复前后对比写成 Markdown，
        /// 由 <see cref="ReviewReportWriter.TryExport"/> 写入项目根目录：带时间戳的 `review-report-yyyyMMdd-HHmmss.md`
        /// 与固定名 `review-report.md`（最新一份）。成功 / 失败都写窗口状态行与 Console，不弹阻塞对话框。
        /// 依赖 `_lastReviewResult` / `_lastReviewedInput` 快照（与当前 Project 选中项无关）。
        /// </summary>
        private void ExportReviewReport()
        {
            if (_lastReviewResult == null || _lastReviewedInput == null)
            {
                return;
            }

            DateTime now = DateTime.Now;
            string report = ReviewReportBuilder.BuildReport(_lastReviewResult, _lastReviewedInput, now, _lastReviewModel);
            if (report.Length == 0)
            {
                _lastReviewExportStatus = "导出失败：没有可导出的审查问题。";
                Debug.LogWarning(ReviewReportBuilder.FormatExportFailedLog("没有可导出的审查问题"));
                Repaint();
                return;
            }

            string projectRoot = GetProjectRoot();
            if (ReviewReportWriter.TryExport(
                    projectRoot,
                    report,
                    now,
                    out string timestampedPath,
                    out string latestPath,
                    out string error))
            {
                int issueCount = _lastReviewResult.Count;
                _lastReviewExportStatus = ReviewReportBuilder.FormatExportStatus(timestampedPath, latestPath, issueCount, report.Length);
                Debug.Log(ReviewReportBuilder.FormatExportLog(timestampedPath, latestPath, issueCount, report.Length));
            }
            else
            {
                _lastReviewExportStatus = $"导出失败：{error}";
                Debug.LogWarning(ReviewReportBuilder.FormatExportFailedLog(error));
            }

            Repaint();
        }

        /// <summary>
        /// W4-05：点击「复制报告」——把完整 Markdown 报告（与导出文件同内容）写入剪贴板，
        /// 按钮短暂显示「已复制 ✓」，状态行与 Console 给出字符数。
        /// </summary>
        private void CopyReviewReport()
        {
            if (_lastReviewResult == null || _lastReviewedInput == null)
            {
                return;
            }

            string report = ReviewReportBuilder.BuildReport(_lastReviewResult, _lastReviewedInput, DateTime.Now, _lastReviewModel);
            if (report.Length == 0)
            {
                return;
            }

            EditorGUIUtility.systemCopyBuffer = report;
            _copiedExportKind = CopiedExportReport;
            _copiedExportFlashUntil = EditorApplication.timeSinceStartup + 1.5;
            _lastReviewExportStatus = $"已复制审查报告到剪贴板（{report.Length:N0} 字符）。";
            Debug.Log(ReviewReportBuilder.FormatCopyReportLog(GetReviewedFileName(), _lastReviewResult.Count, report.Length));
            Repaint();
        }

        /// <summary>
        /// W4-05：点击「复制问题清单」——只写入紧凑问题清单（标题 + 每条「路径:行号 / 问题 / 建议」）到剪贴板，
        /// 适合贴进聊天或提交说明；完整报告用「复制报告」或「导出报告 (.md)」。
        /// </summary>
        private void CopyReviewIssueList()
        {
            if (_lastReviewResult == null || _lastReviewedInput == null)
            {
                return;
            }

            string issueList = ReviewReportBuilder.BuildIssueList(_lastReviewResult, _lastReviewedInput);
            if (issueList.Length == 0)
            {
                return;
            }

            EditorGUIUtility.systemCopyBuffer = issueList;
            _copiedExportKind = CopiedExportIssueList;
            _copiedExportFlashUntil = EditorApplication.timeSinceStartup + 1.5;
            _lastReviewExportStatus = $"已复制问题清单到剪贴板（{issueList.Length:N0} 字符）。";
            Debug.Log(ReviewReportBuilder.FormatCopyIssueListLog(GetReviewedFileName(), _lastReviewResult.Count, issueList.Length));
            Repaint();
        }

        /// <summary>
        /// W4-05：工程根目录（`Application.dataPath` 是 `&lt;项目根&gt;/Assets`，取上一级；取不到时退回 dataPath）。
        /// 报告写到根目录而不是 Assets 内：不触发 Unity 资源导入，也不会被误提交（review-report*.md 已加入 .gitignore）。
        /// </summary>
        private static string GetProjectRoot()
        {
            string dataPath = Application.dataPath;
            try
            {
                DirectoryInfo parent = Directory.GetParent(dataPath);
                return parent != null ? parent.FullName : dataPath;
            }
            catch (Exception)
            {
                return dataPath;
            }
        }

        /// <summary>
        /// W5-01 / W5-02：脚本生成区——显示最近一次「生成脚本」的结果：
        /// 五种状态：尚无结果 / 正在生成 / 解析失败（降级提示）/ 成功（类名 + 保存路径 + 检查清单 + 代码预览）/ 复制提示。
        /// 成功时 HelpBox 显示类名、保存路径（`Assets/Editor/Generated/{类名}.cs`）与行数 / 字符数；
        /// 下方是 `✓ / ✗` 检查清单（using / UnityEngine / UnityEditor / [MenuItem] / 无占位符），
        /// 按钮行：「保存到 Assets/Editor/Generated」（W5-02：先弹确认框，同名文件提示覆盖，确认后写盘并刷新编译，不自动执行）
        /// 与「复制脚本」（写入剪贴板，1.5 秒内显示「已复制 ✓」）；
        /// 代码预览按行用等宽字体完整绘制（可滚动查看全部代码）。
        /// 项目里已存在同名脚本时在 HelpBox 里追加提醒（保存时会再弹覆盖确认）。
        /// </summary>
        private void DrawGenerateResultArea()
        {
            EditorGUILayout.LabelField("脚本生成（W5-01 生成 / W5-02 保存）", EditorStyles.boldLabel);

            if (_lastGeneratedScript == null)
            {
                string hint = _isGenerating
                    ? "（正在生成脚本，完成后在此显示类名、保存路径、检查清单与代码预览…）"
                    : "（尚无生成结果：在上方输入框写需求（如「批量给选中的物体加前缀」），点操作栏「生成脚本」；生成后确认保存到 Assets/Editor/Generated）";
                EditorGUILayout.LabelField(hint, EditorStyles.wordWrappedMiniLabel);
                if (!string.IsNullOrEmpty(_lastGenerateStatus))
                {
                    EditorGUILayout.LabelField(_lastGenerateStatus, EditorStyles.wordWrappedMiniLabel);
                }

                EditorGUILayout.Space(4f);
                return;
            }

            if (!_lastGeneratedScript.IsSuccess)
            {
                EditorGUILayout.HelpBox(
                    $"脚本解析失败（{_lastGeneratedScript.Error}），原始回复已保留在下方输出区；可重试或手动检查。",
                    MessageType.Warning);
                if (!string.IsNullOrEmpty(_lastGenerateStatus))
                {
                    EditorGUILayout.LabelField(_lastGenerateStatus, EditorStyles.wordWrappedMiniLabel);
                }

                EditorGUILayout.Space(4f);
                return;
            }

            GeneratedScriptResult script = _lastGeneratedScript;
            string existingNote = GeneratedScriptParser.FormatExistingFileNote(
                script.SavePath,
                HasExistingGeneratedFile(script.SavePath));
            string summary = GeneratedScriptParser.FormatSummary(script);
            if (existingNote.Length > 0)
            {
                summary += "\n" + existingNote;
            }

            EditorGUILayout.HelpBox(
                summary,
                script.PassesChecks && existingNote.Length == 0 ? MessageType.Info : MessageType.Warning);
            EditorGUILayout.LabelField(GeneratedScriptParser.FormatChecklist(script), EditorStyles.wordWrappedMiniLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                // W5-02：保存到 Assets/Editor/Generated（先弹确认框；同名文件提示覆盖；不自动执行脚本）。
                GUIContent saveContent = new GUIContent(
                    "保存到 Assets/Editor/Generated",
                    "点击后先弹确认框（同名文件提示覆盖），确认后才写入 Assets/Editor/Generated 并触发 Unity 刷新编译；不会自动执行脚本。");
                if (GUILayout.Button(saveContent, GUILayout.Height(22f), GUILayout.Width(196f)))
                {
                    SaveGeneratedScript();
                }

                bool copied = _copiedGeneratedScript && EditorApplication.timeSinceStartup < _copiedGeneratedFlashUntil;
                if (GUILayout.Button(copied ? "已复制 ✓" : "复制脚本", GUILayout.Height(22f), GUILayout.Width(88f)))
                {
                    CopyGeneratedScript();
                }

                GUILayout.FlexibleSpace();
            }

            EditorGUILayout.LabelField(
                "保存前会弹确认框；只允许写入 Assets/Editor/Generated，保存后刷新编译，不会自动执行生成的脚本。",
                EditorStyles.wordWrappedMiniLabel);

            if (!string.IsNullOrEmpty(_lastGenerateStatus))
            {
                EditorGUILayout.LabelField(_lastGenerateStatus, EditorStyles.wordWrappedMiniLabel);
            }

            // 代码预览（W5-01 修正）：等宽字体按行绘制——每行高度由 IMGUI 按实际可用宽度自动计算，
            // 不再用「整段文字 + 预先估算的固定高度」画一个 Label（那样在窄窗口 / 中文折行时会低估高度，末尾几行被裁掉且滚不到）。
            // 外层 ScrollView 高度随窗口高度自适应（最高约半窗），内容多时可滚动查看全部代码；Tab 只按 4 空格显示，复制仍是原文。
            GUIStyle codeStyle = GetCodeStyle();
            string displayCode = script.Code.Replace("\t", "    ");
            string[] displayLines = displayCode.Split('\n');
            float estimateWidth = Mathf.Max(120f, EditorGUIUtility.currentViewWidth - 132f);
            float contentHeight = EstimateCodePreviewHeight(codeStyle, displayLines, estimateWidth);
            float maxPreviewHeight = Mathf.Max(300f, position.height * 0.55f);
            float previewHeight = Mathf.Clamp(contentHeight, 140f, maxPreviewHeight);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                _generatedCodeScroll = EditorGUILayout.BeginScrollView(_generatedCodeScroll, GUILayout.Height(previewHeight));
                for (int i = 0; i < displayLines.Length; i++)
                {
                    string line = displayLines[i].Length == 0 ? " " : displayLines[i];
                    GUILayout.Label(line, codeStyle);
                }
                EditorGUILayout.EndScrollView();
            }

            EditorGUILayout.LabelField(
                $"共 {script.LineCount} 行：上方预览区已完整绘制全部代码（可滚动查看），点「复制脚本」得到同样完整的代码。",
                EditorStyles.wordWrappedMiniLabel);

            EditorGUILayout.Space(4f);
        }

        /// <summary>W5-01：估算代码预览内容高度（只用于决定预览滚动区高度，实际绘制按行自动撑开，不会裁掉末尾）。</summary>
        private static float EstimateCodePreviewHeight(GUIStyle style, string[] lines, float width)
        {
            float height = 12f;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Length == 0 ? " " : lines[i];
                height += style.CalcHeight(new GUIContent(line), width) + style.margin.vertical;
            }

            return height;
        }

        /// <summary>
        /// W5-01：检查建议保存路径在项目里是否已有同名文件（只读判断，不写文件）；
        /// 路径为空 / 读取失败一律按「不存在」处理，不影响显示。
        /// </summary>
        private static bool HasExistingGeneratedFile(string savePath)
        {
            if (string.IsNullOrEmpty(savePath))
            {
                return false;
            }

            try
            {
                string fullPath = Path.Combine(GetProjectRoot(), savePath.Replace('/', Path.DirectorySeparatorChar));
                return File.Exists(fullPath);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// W5-01：把提取出的生成脚本代码写入剪贴板（不含 ``` 围栏），按钮短暂显示「已复制 ✓」，
        /// 状态行与 Console 给出类名与字符数。
        /// </summary>
        private void CopyGeneratedScript()
        {
            if (_lastGeneratedScript == null || !_lastGeneratedScript.IsSuccess || _lastGeneratedScript.Code.Length == 0)
            {
                return;
            }

            EditorGUIUtility.systemCopyBuffer = _lastGeneratedScript.Code;
            _copiedGeneratedScript = true;
            _copiedGeneratedFlashUntil = EditorApplication.timeSinceStartup + 1.5;
            _lastGenerateStatus = GeneratedScriptParser.FormatCopyStatus(_lastGeneratedScript);
            Debug.Log(GeneratedScriptParser.FormatCopyScriptLog(_lastGeneratedScript));
            Repaint();
        }

        /// <summary>
        /// W5-02：把最近一次生成的脚本保存到 `Assets/Editor/Generated/{类名}.cs`（整个生成流程唯一的写盘点）。
        /// 顺序固定为「护栏 → 确认 → 落盘 → 刷新」：
        /// 1. <see cref="GeneratedScriptWriter.InspectTarget"/> 校验目标路径（只允许固定目录内的合法 `{类名}.cs`），
        ///    越界直接拒绝并打 Warning，不弹确认框、不创建任何文件；
        /// 2. 用 `EditorUtility.DisplayDialog` 弹确认框（新文件「保存」/ 同名文件「覆盖保存」并明确提示不可撤销）；
        /// 3. 用户确认后 <see cref="GeneratedScriptWriter.TrySave"/> 写盘（UTF-8 无 BOM，目标已存在时必须显式允许覆盖）；
        /// 4. 保存成功才调用 `AssetDatabase.Refresh()` 让 Unity 导入并编译；**不执行生成的脚本**，需用户从菜单手动运行。
        /// 每一步结果都写到状态行与 Console，取消 / 拒绝 / 失败都不会改动磁盘。
        /// </summary>
        private void SaveGeneratedScript()
        {
            if (_lastGeneratedScript == null || !_lastGeneratedScript.IsSuccess)
            {
                return;
            }

            GeneratedScriptResult script = _lastGeneratedScript;
            string projectRoot = GetProjectRoot();
            if (!GeneratedScriptWriter.InspectTarget(projectRoot, script.SavePath, out string fullPath, out bool exists, out string error))
            {
                _lastGenerateStatus = "保存被拒绝：" + error;
                Debug.LogWarning(GeneratedScriptWriter.FormatRefusedLog(script.SavePath, error));
                Repaint();
                return;
            }

            string message = GeneratedScriptWriter.FormatConfirmMessage(script, exists);
            string okButton = GeneratedScriptWriter.FormatConfirmOkButton(exists);
            if (!EditorUtility.DisplayDialog(GeneratedScriptWriter.ConfirmTitle, message, okButton, GeneratedScriptWriter.ConfirmCancelButton))
            {
                _lastGenerateStatus = GeneratedScriptWriter.FormatCancelledStatus(script.SavePath);
                Debug.Log(GeneratedScriptWriter.FormatCancelledLog(script.SavePath));
                Repaint();
                return;
            }

            // 只有用户确认后才允许覆盖；若确认框期间文件被外部创建（exists 为 false），TrySave 会拒绝而不是静默覆盖。
            if (!GeneratedScriptWriter.TrySave(projectRoot, script, exists, out fullPath, out error))
            {
                _lastGenerateStatus = "保存失败：" + error;
                Debug.LogWarning(GeneratedScriptWriter.FormatSaveFailedLog(error));
                Repaint();
                return;
            }

            // 保存成功后刷新资源数据库，让 Unity 导入新脚本并触发编译（只刷新，不执行脚本）。
            AssetDatabase.Refresh();
            _lastGenerateStatus = GeneratedScriptWriter.FormatSavedStatus(script, script.SavePath);
            Debug.Log(GeneratedScriptWriter.FormatSavedLog(script, script.SavePath));
            Repaint();
        }

        /// <summary>W5-01：点击「生成脚本」（不等待，结果由 <see cref="GenerateScriptAsync"/> 回写界面）；请求进行中忽略重复点击。</summary>
        private void GenerateScript()
        {
            if (_isSending)
            {
                return;
            }

            _ = GenerateScriptAsync();
        }

        /// <summary>
        /// W5-01：自然语言生成 Editor 脚本的主链路：
        /// 取输入框需求（为空只提示不发请求）→ 清掉上一次生成结果 → 读配置 → 拼生成 user message
        /// → 用脚本生成专用 System Prompt（<see cref="ScriptGenerationPrompt.System"/>）流式请求 LLMClient（原始回复实时显示）
        /// → 成功后用 <see cref="GeneratedScriptParser.Parse"/> 提取代码、识别类名、计算建议保存路径与检查项：
        ///   成功：缓存结果，窗口「脚本生成」区显示类名 / 保存路径 / 检查清单 / 代码预览，输出区与 Console 给摘要；
        ///   失败：保留原始回复并标注「降级显示」，Console 打解析失败原因；
        /// 取消 / 失败与普通发送一致（保留已输出内容、按钮恢复「发送」）。**生成阶段不写任何文件**（保存由
        /// <see cref="SaveGeneratedScript"/> 在用户点「保存到 Assets/Editor/Generated」并确认后完成）。
        /// </summary>
        private async Task GenerateScriptAsync()
        {
            string requirement = _inputText.Trim();
            if (requirement.Length == 0)
            {
                _lastGenerateStatus = GeneratedScriptParser.FormatEmptyRequirementStatus();
                Debug.LogWarning(GeneratedScriptParser.FormatEmptyRequirementLog());
                Repaint();
                return;
            }

            // 新一次生成开始（含配置校验失败）先清掉上一次的脚本 / 状态，避免旧结果残留造成误解。
            ResetGeneratedScriptState();

            LLMConfig config = LLMConfig.Load();
            if (!config.IsValid)
            {
                _lastGenerateStatus = $"生成失败：{config.ValidationError}";
                AppendOutput($"> [生成脚本] {requirement}\n[配置错误] {config.ValidationError}\n\n");
                SetHeaderStatus(HeaderStatusKind.Error, config.ValidationError);
                return;
            }

            string userMessage = ScriptGenerationPrompt.BuildUserMessage(requirement);

            _isSending = true;
            _isGenerating = true;
            SetHeaderStatus(HeaderStatusKind.Busy, "生成脚本");
            // W6-01：生成完整脚本需要较大的 max_tokens——取「设置的最大 token」与脚本生成下限（4096）的较大值。
            int scriptMaxTokens = Math.Max(LLMRequestSettings.MaxTokens, ScriptGenerationPrompt.MaxTokens);
            _stopRequested = false;
            _stopStopwatch = null;
            _requestCts = new CancellationTokenSource();

            // 验收依据：先打印生成请求日志（需求 / Prompt / user message 字符数与 token 粗估）。
            Debug.Log(GeneratedScriptParser.FormatGenerateRequestLog(requirement, userMessage));

            AppendOutput($"> [生成脚本] {requirement}\n");
            AppendOutput(
                $"[生成] 使用脚本生成 System Prompt（{ScriptGenerationPrompt.System.Length:N0} 字符），" +
                $"max_tokens={scriptMaxTokens}（避免完整脚本被截断）；" +
                $"要求只输出一个 {ScriptGenerationPrompt.CodeFence} 代码块（单个 public class + using + [MenuItem] + 无占位符）；" +
                $"建议保存目录 {ScriptGenerationPrompt.GeneratedFolder}（生成后先显示，点「保存到 Assets/Editor/Generated」确认后才写入）。\n");
            Repaint();

            bool receivedAnyDelta = false;
            int receivedChars = 0;

            try
            {
                LLMClient client = LLMRequestSettings.CreateClient(config);
                LLMResult result = await client.SendChatStreamAsync(
                    userMessage,
                    delta =>
                    {
                        if (this == null)
                        {
                            return; // 窗口在等待期间被关闭
                        }

                        receivedAnyDelta = true;
                        receivedChars += delta.Length;
                        AppendOutput(delta);
                    },
                    _requestCts.Token,
                    ScriptGenerationPrompt.System,
                    scriptMaxTokens);

                if (this == null)
                {
                    return; // 窗口在等待期间被关闭
                }

                // W6-02：先记录本次请求的用量（耗时 / token / 费用估算 + 追加日志），再更新状态条与输出区。
                RecordRequestUsage(UsageScenario.GenerateScript, config.Model, result, userMessage, result.Content);
                ApplyResultHeaderStatus(result);
                string separator = receivedAnyDelta ? "\n" : string.Empty;

                if (result.IsSuccess)
                {
                    // W5-01 验收依据：模型只输出的代码块能提取出类名与保存路径，并给出 using / MenuItem / 占位符检查。
                    // W5-01 修正：finish_reason = "length" 说明回复达到 max_tokens 被截断，按解析失败处理（不展示 / 复制半截脚本）。
                    bool truncated = string.Equals(result.FinishReason, "length", StringComparison.OrdinalIgnoreCase);
                    GeneratedScriptResult generated = GeneratedScriptParser.Parse(result.Content, truncated);
                    _lastGeneratedScript = generated;
                    if (generated.IsSuccess)
                    {
                        Debug.Log(GeneratedScriptParser.FormatParseLog(generated));
                    }
                    else
                    {
                        Debug.LogWarning(GeneratedScriptParser.FormatFallbackLog(generated));
                    }

                    AppendOutput($"{separator}{GeneratedScriptParser.FormatOutputNotice(generated)}\n");
                    AppendOutput(
                        $"（tokens: prompt={result.PromptTokens}, completion={result.CompletionTokens}, total={result.TotalTokens}, finish_reason={result.FinishReason}）\n\n");
                }
                else if (result.Kind == LLMResult.ErrorKind.Cancelled)
                {
                    AppendOutput($"{separator}[已停止] {FormatStoppedMessage(receivedChars)}\n\n");
                }
                else
                {
                    // 重试过才标注尝试次数，避免首次失败时输出显得啰嗦。
                    string attemptsText = result.Attempts > 1 ? $"（共尝试 {result.Attempts} 次）" : string.Empty;
                    AppendOutput($"{separator}[请求失败] {result.ErrorMessage}{attemptsText}\n\n");
                }
            }
            catch (Exception ex)
            {
                // LLMClient 已把网络/解析问题转成 LLMResult；这里兜底处理未预期异常，避免静默丢失。
                Debug.LogError($"[AI 助手] 生成脚本时发生未预期异常：{ex}");
                if (this != null)
                {
                    SetHeaderStatus(HeaderStatusKind.Error, ex.Message);
                    string separator = receivedAnyDelta ? "\n" : string.Empty;
                    AppendOutput($"{separator}[请求失败] 未预期异常：{ex.Message}\n\n");
                }
            }
            finally
            {
                bool stopRequestedByUser = _stopRequested;
                long stopElapsedMilliseconds = _stopStopwatch != null ? _stopStopwatch.ElapsedMilliseconds : 0;

                CancellationTokenSource cts = _requestCts;
                _requestCts = null;
                _isSending = false;
                ResetBusyHeaderStatus();
                _isGenerating = false;
                _stopRequested = false;
                _stopStopwatch = null;
                cts?.Dispose();

                if (stopRequestedByUser)
                {
                    Debug.Log(
                        $"[AI 助手] 生成请求已停止：点击停止到结束耗时 {stopElapsedMilliseconds} ms，已保留 {receivedChars} 字符，按钮已恢复为「发送」。");
                }

                if (this != null)
                {
                    Repaint();
                }
            }
        }

        /// <summary>W5-01：清空脚本生成相关缓存（结果、滚动、状态提示、复制提示），供新一次生成与「清空」复用。</summary>
        private void ResetGeneratedScriptState()
        {
            _lastGeneratedScript = null;
            _generatedCodeScroll = Vector2.zero;
            _lastGenerateStatus = null;
            _copiedGeneratedScript = false;
            _copiedGeneratedFlashUntil = 0;
        }

        /// <summary>W5-03：点击「测试工具选择」（不等待，结果由 <see cref="SelectToolAsync"/> 回写界面）；请求进行中忽略重复点击。</summary>
        private void SelectTool()
        {
            if (_isSending)
            {
                return;
            }

            _ = SelectToolAsync();
        }

        /// <summary>
        /// W5-03：工具选择主链路：取输入框指令（为空只提示）→ 清掉上一次工具选择结果 → 读配置 →
        /// 用 <see cref="EditorToolDefinitions.SystemPrompt"/> 与 <see cref="EditorToolDefinitions.BuildToolsJson()"/> 非流式请求模型 →
        /// 展示 <see cref="LLMResult.ToolCalls"/>（工具名 + 参数 JSON）与 Console / 输出区摘要；
        /// **不执行任何工具 / 场景操作**（执行器与两轮回调在 W5-04）。
        /// 取消 / 失败与普通发送一致（保留已输出内容、按钮恢复「发送」）。
        /// </summary>
        private async Task SelectToolAsync()
        {
            string instruction = _inputText.Trim();
            if (instruction.Length == 0)
            {
                _lastToolCallStatus = ToolCall.FormatEmptyInstructionStatus();
                Debug.LogWarning(ToolCall.FormatEmptyInstructionLog());
                Repaint();
                return;
            }

            ResetToolCallState();

            LLMConfig config = LLMConfig.Load();
            if (!config.IsValid)
            {
                _lastToolCallStatus = $"工具选择失败：{config.ValidationError}";
                AppendOutput($"> [工具选择] {instruction}\n[配置错误] {config.ValidationError}\n\n");
                SetHeaderStatus(HeaderStatusKind.Error, config.ValidationError);
                return;
            }

            string toolsJson = EditorToolDefinitions.BuildToolsJson();
            _isSending = true;
            _isSelectingTool = true;
            SetHeaderStatus(HeaderStatusKind.Busy, "工具选择");
            _stopRequested = false;
            _stopStopwatch = null;
            _requestCts = new CancellationTokenSource();

            // 验收依据：Console 打印附带几个工具定义、tools JSON 长度与指令原文。
            Debug.Log(ToolCall.FormatSelectionRequestLog(instruction, EditorToolDefinitions.All.Length, toolsJson.Length));
            AppendOutput($"> [工具选择] {instruction}\n");
            AppendOutput(
                $"[工具] 附带 {EditorToolDefinitions.All.Length} 个工具定义（{EditorToolDefinitions.NamesText}）；" +
                "只让模型返回要调用的工具与参数，不执行任何场景操作。\n");
            Repaint();

            try
            {
                LLMClient client = LLMRequestSettings.CreateClient(config);
                LLMResult result = await client.SendChatAsync(
                    instruction,
                    _requestCts.Token,
                    EditorToolDefinitions.SystemPrompt,
                    toolsJson);

                if (this == null)
                {
                    return; // 窗口在等待期间被关闭
                }

                // W6-02：先记录本次请求的用量（耗时 / token / 费用估算 + 追加日志），再更新状态条与结果区。
                RecordRequestUsage(UsageScenario.ToolSelect, config.Model, result, instruction, result.Content);
                ApplyResultHeaderStatus(result);
                if (result.IsSuccess)
                {
                    _lastToolCalls = new List<ToolCall>(result.ToolCalls);
                    if (_lastToolCalls.Count > 0)
                    {
                        _lastToolCallStatus = ToolCall.FormatSelectionStatus(_lastToolCalls);
                        Debug.Log(ToolCall.FormatSelectionLog(_lastToolCalls));
                        AppendOutput($"{ToolCall.FormatSelectionOutputNotice(_lastToolCalls)}\n");
                    }
                    else
                    {
                        _lastToolCallStatus = ToolCall.FormatNoToolCallStatus(result.FinishReason);
                        Debug.LogWarning(ToolCall.FormatNoToolCallLog(result.FinishReason));
                        AppendOutput($"{ToolCall.FormatNoToolCallOutputNotice(result.FinishReason)}\n");
                        if (!string.IsNullOrWhiteSpace(result.Content))
                        {
                            AppendOutput($"{result.Content.TrimEnd()}\n");
                        }
                    }

                    AppendOutput(
                        $"（tokens: prompt={result.PromptTokens}, completion={result.CompletionTokens}, total={result.TotalTokens}, finish_reason={result.FinishReason}）\n\n");
                }
                else if (result.Kind == LLMResult.ErrorKind.Cancelled)
                {
                    _lastToolCallStatus = "工具选择请求已停止。";
                    AppendOutput("[已停止] 工具选择请求已取消，按钮已恢复为「发送」。\n\n");
                }
                else
                {
                    string attemptsText = result.Attempts > 1 ? $"（共尝试 {result.Attempts} 次）" : string.Empty;
                    _lastToolCallStatus = $"工具选择失败：{result.ErrorMessage}{attemptsText}";
                    AppendOutput($"[请求失败] {result.ErrorMessage}{attemptsText}\n\n");
                }
            }
            catch (Exception ex)
            {
                // LLMClient 已把网络/解析问题转成 LLMResult；这里兜底处理未预期异常，避免静默丢失。
                Debug.LogError($"[AI 助手] 工具选择时发生未预期异常：{ex}");
                if (this != null)
                {
                    SetHeaderStatus(HeaderStatusKind.Error, ex.Message);
                    _lastToolCallStatus = $"工具选择失败：未预期异常：{ex.Message}";
                    AppendOutput($"[请求失败] 未预期异常：{ex.Message}\n\n");
                }
            }
            finally
            {
                bool stopRequestedByUser = _stopRequested;
                CancellationTokenSource cts = _requestCts;
                _requestCts = null;
                _isSending = false;
                ResetBusyHeaderStatus();
                _isSelectingTool = false;
                _stopRequested = false;
                _stopStopwatch = null;
                cts?.Dispose();

                if (stopRequestedByUser)
                {
                    Debug.Log("[AI 助手] 工具选择请求已停止，按钮已恢复为「发送」。");
                }

                if (this != null)
                {
                    Repaint();
                }
            }
        }

        /// <summary>W5-04：点击「执行 AI 操作」（不等待，结果由 <see cref="RunToolAgentAsync"/> 回写界面）；请求进行中忽略重复点击。</summary>
        private void RunToolAgent()
        {
            if (_isSending)
            {
                return;
            }

            _ = RunToolAgentAsync();
        }

        /// <summary>
        /// W5-04：AI 操作主链路（工具执行 + 两轮回调）：
        /// 输入框指令 + 4 个工具定义 → 非流式请求模型（<see cref="ToolConversation"/> 维护完整 messages）→
        /// 模型返回 tool_calls → 弹确认框（列出工具名与参数，取消则场景不变）→ <see cref="ToolExecutor.Execute"/> 逐个执行
        /// （注册 Undo）→ 执行结果作为 role = "tool" 消息回传 → 下一轮让模型总结。
        /// 任务未完成时模型可继续请求工具，最多 <see cref="ToolAgentPrompt.MaxToolRounds"/> 轮；达到上限后不带 tools
        /// 再请求一次强制总结。取消 / 失败与普通发送一致（保留已执行改动与已输出内容，按钮恢复「发送」）。
        /// </summary>
        private async Task RunToolAgentAsync()
        {
            string instruction = _inputText.Trim();
            if (instruction.Length == 0)
            {
                _lastToolCallStatus = ToolAgentPrompt.FormatEmptyInstructionStatus();
                Debug.LogWarning(ToolAgentPrompt.FormatEmptyInstructionLog());
                Repaint();
                return;
            }

            ResetToolCallState();

            LLMConfig config = LLMConfig.Load();
            if (!config.IsValid)
            {
                _lastToolCallStatus = $"AI 操作失败：{config.ValidationError}";
                AppendOutput($"> [AI 操作] {instruction}\n[配置错误] {config.ValidationError}\n\n");
                SetHeaderStatus(HeaderStatusKind.Error, config.ValidationError);
                return;
            }

            string toolsJson = EditorToolDefinitions.BuildToolsJson();
            ToolConversation conversation = new ToolConversation(ToolAgentPrompt.SystemPrompt, instruction);
            int executedCount = 0;
            int failedCount = 0;
            int round = 0;
            bool finished = false;

            _isSending = true;
            _isRunningToolAgent = true;
            SetHeaderStatus(HeaderStatusKind.Busy, "AI 操作");
            _stopRequested = false;
            _stopStopwatch = null;
            _requestCts = new CancellationTokenSource();

            // 验收依据：Console 打印附带几个工具定义、tools JSON 长度与指令原文。
            Debug.Log(ToolAgentPrompt.FormatRequestLog(instruction, EditorToolDefinitions.All.Length, toolsJson.Length));
            AppendOutput($"> [AI 操作] {instruction}\n");
            AppendOutput(
                $"[工具] 附带 {EditorToolDefinitions.All.Length} 个工具定义（{EditorToolDefinitions.NamesText}）；" +
                "模型返回 tool call 后先确认再执行（可 Ctrl+Z 撤销），执行结果回传给模型总结。\n");
            Repaint();

            try
            {
                LLMClient client = LLMRequestSettings.CreateClient(config);
                while (round < ToolAgentPrompt.MaxToolRounds)
                {
                    round++;
                    _lastToolCallStatus = $"正在请求模型（第 {round} 轮）…";
                    Debug.Log(ToolAgentPrompt.FormatRoundRequestLog(round, conversation.MessageCount));
                    Repaint();

                    string roundMessages = conversation.ToMessagesJson();
                    LLMResult result = await client.SendChatWithMessagesAsync(
                        roundMessages,
                        _requestCts.Token,
                        toolsJson);

                    if (this == null)
                    {
                        return; // 窗口在等待期间被关闭
                    }

                    // W6-02：AI 操作的每一轮请求都单独记一条用量（场景 = AI 操作），窗口底部显示最近一轮。
                    RecordRequestUsage(UsageScenario.ToolOperation, config.Model, result, roundMessages, result.Content);

                    if (!result.IsSuccess)
                    {
                        ApplyResultHeaderStatus(result);
                        if (result.Kind == LLMResult.ErrorKind.Cancelled)
                        {
                            _lastToolCallStatus = ToolAgentPrompt.FormatStoppedStatus();
                            AppendOutput($"{ToolAgentPrompt.FormatStoppedOutputNotice(executedCount)}\n\n");
                            finished = true;
                            break;
                        }

                        string attemptsText = result.Attempts > 1 ? $"（共尝试 {result.Attempts} 次）" : string.Empty;
                        _lastToolCallStatus = $"AI 操作失败（第 {round} 轮）：{result.ErrorMessage}{attemptsText}";
                        AppendOutput($"[请求失败] {result.ErrorMessage}{attemptsText}\n\n");
                        finished = true;
                        break;
                    }

                    if (!result.HasToolCalls)
                    {
                        ApplyResultHeaderStatus(result);
                        string content = (result.Content ?? string.Empty).Trim();
                        if (round == 1)
                        {
                            _lastToolCallStatus = ToolAgentPrompt.FormatNoToolCallStatus(result.FinishReason);
                            Debug.LogWarning(ToolAgentPrompt.FormatNoToolCallLog(result.FinishReason));
                            AppendOutput($"{ToolAgentPrompt.FormatNoToolCallOutputNotice(result.FinishReason)}\n");
                            if (content.Length > 0)
                            {
                                AppendOutput($"{content}\n");
                            }
                        }
                        else
                        {
                            AppendOutput($"[AI 总结] {(content.Length > 0 ? content : "（模型没有返回总结文字）")}\n");
                            _lastToolCallStatus = ToolAgentPrompt.FormatCompletedStatus(round, executedCount, failedCount);
                            Debug.Log(ToolAgentPrompt.FormatCompletedLog(round, executedCount, failedCount));
                        }

                        AppendOutput(
                            $"（tokens: prompt={result.PromptTokens}, completion={result.CompletionTokens}, total={result.TotalTokens}, finish_reason={result.FinishReason}）\n\n");
                        finished = true;
                        break;
                    }

                    // 模型返回 tool_calls：先展示并弹确认框；取消则本轮及后续都不执行，场景不变。
                    List<ToolCall> calls = new List<ToolCall>(result.ToolCalls);
                    _lastToolCalls = calls;
                    _lastToolResults = new List<ToolExecutionResult>();
                    _lastToolCallStatus = ToolAgentPrompt.FormatPendingConfirmStatus(calls, round);
                    Debug.Log(ToolAgentPrompt.FormatToolCallsLog(round, calls));
                    AppendOutput($"[模型第 {round} 轮] 请求调用 {calls.Count} 个工具：{ToolCall.FormatCallsInline(calls)}\n");
                    Repaint();

                    bool confirmed = EditorUtility.DisplayDialog(
                        ToolAgentPrompt.ConfirmTitle,
                        ToolAgentPrompt.FormatConfirmMessage(calls, round),
                        ToolAgentPrompt.ConfirmOkButton,
                        ToolAgentPrompt.ConfirmCancelButton);

                    if (this == null)
                    {
                        return; // 窗口在等待期间被关闭
                    }

                    if (!confirmed)
                    {
                        SetHeaderStatus(HeaderStatusKind.Ready, null);
                        _lastToolCallStatus = ToolAgentPrompt.FormatConfirmCancelledStatus();
                        Debug.Log(ToolAgentPrompt.FormatConfirmCancelledLog(round));
                        AppendOutput($"[已取消] 第 {round} 轮工具调用未执行，场景未修改。\n\n");
                        finished = true;
                        break;
                    }

                    conversation.AddAssistantToolCalls(result.Content, calls);
                    for (int i = 0; i < calls.Count; i++)
                    {
                        ToolCall call = calls[i];
                        ToolExecutionResult exec = ToolExecutor.Execute(call);
                        if (!exec.Success)
                        {
                            failedCount++;
                        }

                        _lastToolResults.Add(exec);
                        conversation.AddToolResult(ToolConversation.EffectiveCallId(call, i), exec.ToToolMessageContent());
                        executedCount++;
                        Debug.Log(exec.FormatLog(i + 1));
                        AppendOutput($"[执行 #{i + 1}] {exec.FormatLine()}\n");
                    }

                    _lastToolCallStatus =
                        $"第 {round} 轮已执行 {calls.Count} 个工具调用（{ToolExecutionResult.FormatSummary(_lastToolResults)}），正在回传结果…";
                    Debug.Log(ToolAgentPrompt.FormatExecutedLog(round, _lastToolResults));
                    Repaint();
                }

                if (!finished)
                {
                    // 达到工具调用轮次上限：不再执行新工具，不带 tools 再请求一次，强制模型总结。
                    _lastToolCallStatus = ToolAgentPrompt.FormatRoundLimitStatus();
                    Debug.Log(ToolAgentPrompt.FormatRoundLimitLog());
                    AppendOutput(
                        $"[轮次上限] 已执行 {ToolAgentPrompt.MaxToolRounds} 轮工具调用，不再执行新的工具调用；改为让模型总结。\n");
                    Repaint();

                    round++;
                    string summarySystem = ToolAgentPrompt.SystemPrompt + "\n" + ToolAgentPrompt.SummaryInstruction;
                    string summaryMessages = conversation.ToMessagesJson(summarySystem);
                    LLMResult summary = await client.SendChatWithMessagesAsync(
                        summaryMessages,
                        _requestCts.Token,
                        toolsJson: null);

                    if (this == null)
                    {
                        return;
                    }

                    // W6-02：达到轮次上限后的强制总结轮也记一条用量。
                    RecordRequestUsage(UsageScenario.ToolOperation, config.Model, summary, summaryMessages, summary.Content);
                    ApplyResultHeaderStatus(summary);
                    if (summary.IsSuccess)
                    {
                        string content = (summary.Content ?? string.Empty).Trim();
                        AppendOutput($"[AI 总结] {(content.Length > 0 ? content : "（模型没有返回总结文字）")}\n");
                        AppendOutput(
                            $"（tokens: prompt={summary.PromptTokens}, completion={summary.CompletionTokens}, total={summary.TotalTokens}, finish_reason={summary.FinishReason}）\n\n");
                        _lastToolCallStatus = ToolAgentPrompt.FormatCompletedStatus(round, executedCount, failedCount);
                        Debug.Log(ToolAgentPrompt.FormatCompletedLog(round, executedCount, failedCount));
                    }
                    else if (summary.Kind == LLMResult.ErrorKind.Cancelled)
                    {
                        _lastToolCallStatus = ToolAgentPrompt.FormatStoppedStatus();
                        AppendOutput($"{ToolAgentPrompt.FormatStoppedOutputNotice(executedCount)}\n\n");
                    }
                    else
                    {
                        string attemptsText = summary.Attempts > 1 ? $"（共尝试 {summary.Attempts} 次）" : string.Empty;
                        _lastToolCallStatus = $"AI 操作失败（总结轮）：{summary.ErrorMessage}{attemptsText}";
                        AppendOutput($"[请求失败] {summary.ErrorMessage}{attemptsText}\n\n");
                    }
                }
            }
            catch (Exception ex)
            {
                // LLMClient 已把网络/解析问题转成 LLMResult；这里兜底处理未预期异常，避免静默丢失。
                Debug.LogError($"[AI 助手] AI 操作时发生未预期异常：{ex}");
                if (this != null)
                {
                    SetHeaderStatus(HeaderStatusKind.Error, ex.Message);
                    _lastToolCallStatus = $"AI 操作失败：未预期异常：{ex.Message}";
                    AppendOutput($"[请求失败] 未预期异常：{ex.Message}\n\n");
                }
            }
            finally
            {
                bool stopRequestedByUser = _stopRequested;
                CancellationTokenSource cts = _requestCts;
                _requestCts = null;
                _isSending = false;
                ResetBusyHeaderStatus();
                _isRunningToolAgent = false;
                _stopRequested = false;
                _stopStopwatch = null;
                cts?.Dispose();

                if (stopRequestedByUser)
                {
                    Debug.Log("[AI 助手] AI 操作已停止，按钮已恢复为「发送」。");
                }

                if (this != null)
                {
                    Repaint();
                }
            }
        }

        /// <summary>W5-03 / W5-04：清空工具调用结果、执行结果与状态提示（新一次请求与「清空」复用）。</summary>
        private void ResetToolCallState()
        {
            _lastToolCalls = new List<ToolCall>();
            _lastToolResults = new List<ToolExecutionResult>();
            _lastToolCallStatus = null;
        }

        /// <summary>W4-03：清空审查结果相关缓存（问题列表、滚动、定位提示、复制提示），供新一次审查与「清空」复用。</summary>
        private void ResetReviewResultState()
        {
            _lastReviewResult = null;
            _lastReviewedInput = null;
            _sortedReviewIssues = new List<ReviewIssue>();
            _reviewIssueScroll = Vector2.zero;
            _lastLocateStatus = null;
            _copiedIssueIndex = -1;
            _copiedIssueFlashUntil = 0;
            // W4-05：模型名 / 导出状态 / 复制提示一并清掉，避免旧报告状态残留。
            _lastReviewModel = null;
            _lastReviewExportStatus = null;
            _copiedExportKind = CopiedExportNone;
            _copiedExportFlashUntil = 0;
        }

        /// <summary>
        /// W6-02：记录一次请求的用量——更新窗口底部摘要，并在 Console 打印同一摘要；
        /// 同时把记录追加到 `Logs/ai-assistant-requests.jsonl`（只含模型 / token / 耗时 / 尝试次数 / 成功与否 / 错误类别 / 费用估算，
        /// **不含 API Key 与请求头**）。日志写入失败只打 Warning，不影响请求结果。
        /// </summary>
        private void RecordRequestUsage(UsageScenario scenario, string model, LLMResult result, string requestText, string completionText)
        {
            if (result == null)
            {
                return;
            }

            RequestUsageRecord record = RequestUsageRecord.Create(scenario, model, result, requestText, completionText, DateTime.Now);
            _lastUsageSummary = RequestUsageLog.FormatSummary(record);

            string logPath;
            string writeError;
            RequestUsageWriter.TryAppend(Application.dataPath, record, out logPath, out writeError);

            string consoleLog = RequestUsageLog.FormatConsoleLog(record, logPath, writeError);
            if (string.IsNullOrEmpty(writeError))
            {
                Debug.Log(consoleLog);
            }
            else
            {
                Debug.LogWarning(consoleLog);
            }
        }

        /// <summary>
        /// W6-02：窗口底部的「请求用量与费用估算」——显示最近一次请求的耗时、输入 / 输出 token 与费用估算（没有请求时显示占位说明），
        /// 并提示请求明细追加到 Logs/ai-assistant-requests.jsonl（不记录 API Key / 请求头）。
        /// </summary>
        private void DrawUsageFooter()
        {
            EditorGUILayout.Space(4f);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("请求用量与费用估算", EditorStyles.boldLabel);
                string summary = string.IsNullOrEmpty(_lastUsageSummary) ? RequestUsageLog.EmptySummary : _lastUsageSummary;
                EditorGUILayout.LabelField(summary, EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.LabelField(RequestUsageWriter.HintText, EditorStyles.wordWrappedMiniLabel);
            }
        }

        private void DrawOutputArea()
        {
            EditorGUILayout.LabelField("输出", EditorStyles.boldLabel);

            // W5-02 修正：给输出区一个明确的、随窗口高度自适应的固定高度，不再依赖 ExpandHeight——
            // 窗口内容总高超过窗口时 IMGUI 会把 ExpandHeight 压到很小，导致底部代码显示区几乎看不到全部代码。
            // 外层窗口已可纵向滚动，所以输出区始终有足够高度（240~520px）；代码多时在输出区内部滚动。
            float outputHeight = Mathf.Clamp(position.height * 0.45f, 240f, 520f);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                _outputScroll = EditorGUILayout.BeginScrollView(_outputScroll, GUILayout.Height(outputHeight));

                if (_outputSegments.Count == 0)
                {
                    EditorGUILayout.LabelField("（尚无输出）", EditorStyles.wordWrappedLabel);
                }
                else
                {
                    int codeIndex = 0;
                    for (int i = 0; i < _outputSegments.Count; i++)
                    {
                        CodeBlockParser.OutputSegment segment = _outputSegments[i];
                        if (segment.IsCode)
                        {
                            codeIndex++;
                            DrawCodeBlock(codeIndex, segment);
                        }
                        else
                        {
                            // 围栏外的普通文本原样保留；只在显示时去掉两端空行，避免代码块上下出现大段空白。
                            string text = segment.Content.Trim('\n');
                            if (text.Length > 0)
                            {
                                EditorGUILayout.LabelField(text, EditorStyles.wordWrappedLabel);
                            }
                        }
                    }

                    // W5-02：滚动内容末尾的「已到最底部」提示——滚动到这里即表示下面没有更多输出 / 代码了。
                    string bottomMarker = FormatOutputBottomMarker(_outputText);
                    if (bottomMarker.Length > 0)
                    {
                        EditorGUILayout.LabelField(bottomMarker, EditorStyles.centeredGreyMiniLabel);
                    }
                }

                EditorGUILayout.EndScrollView();
            }
        }

        /// <summary>
        /// W5-02：输出区滚动内容末尾的「已到最底部」提示文案（纯逻辑，便于单测）：
        /// 输出为空 / 仅空行时返回空串（不显示提示）；否则返回
        /// `—— 已到最底部（输出共 N 行 / M 字符）——`，N 为去掉末尾换行后的行数，M 为原始输出字符数。
        /// </summary>
        internal static string FormatOutputBottomMarker(string outputText)
        {
            if (string.IsNullOrEmpty(outputText))
            {
                return string.Empty;
            }

            string normalized = outputText.Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n');
            if (normalized.Length == 0)
            {
                return string.Empty;
            }

            int lines = 1;
            for (int i = 0; i < normalized.Length; i++)
            {
                if (normalized[i] == '\n')
                {
                    lines++;
                }
            }

            return $"—— 已到最底部（输出共 {lines:N0} 行 / {outputText.Length:N0} 字符）——";
        }

        /// <summary>
        /// W3-05：绘制一个代码块——外层 helpBox 形成视觉分区，标题栏显示语言 / 行数 / 字符数（未闭合会标注），
        /// 右侧「复制代码」按钮把**代码正文**（不含 ``` 围栏与语言标记）写入剪贴板。
        /// 正文用等宽字体显示，超宽代码行在窗口内自动折行（高度由 CalcHeight 按可用宽度预先算出，不在外层 ScrollView 内
        /// 再嵌套自定义样式的 ScrollView——编辑器 DarkSkin 下传自定义滚动条样式会报 horizontalscrollbardownbutton 找不到）。
        /// 空代码块（刚输出起始围栏 / 空的闭合块）提示占位并禁用复制。
        /// </summary>
        private void DrawCodeBlock(int index, CodeBlockParser.OutputSegment block)
        {
            GUIStyle codeStyle = GetCodeStyle();
            string code = block.Content ?? string.Empty;
            bool hasCode = code.Length > 0;

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(
                        CodeBlockParser.FormatCodeBlockTitle(index, block),
                        EditorStyles.miniBoldLabel,
                        GUILayout.ExpandWidth(true));

                    bool copied = _copiedCodeIndex == index && EditorApplication.timeSinceStartup < _copiedFlashUntil;
                    using (new EditorGUI.DisabledScope(!hasCode))
                    {
                        if (GUILayout.Button(copied ? "已复制 ✓" : "复制代码", GUILayout.Width(88f), GUILayout.Height(20f)))
                        {
                            CopyCodeBlock(index, block);
                        }
                    }
                }

                if (!hasCode)
                {
                    EditorGUILayout.LabelField(block.IsClosed ? "（空代码块）" : "（代码尚未输出）", EditorStyles.miniLabel);
                }
                else
                {
                    // W5-01 修正：按行绘制等宽文本，每行高度由 IMGUI 在当前可用宽度下自动计算（Tab 按 4 空格显示，复制仍保持原文）；
                    // 整段 LabelField + 预先估算的固定高度在中文折行 / 窄窗口时会低估高度，把末尾几行裁掉。
                    string displayCode = code.Replace("\t", "    ");
                    string[] displayLines = displayCode.Split('\n');
                    for (int i = 0; i < displayLines.Length; i++)
                    {
                        string line = displayLines[i].Length == 0 ? " " : displayLines[i];
                        GUILayout.Label(line, codeStyle);
                    }
                }
            }
        }

        /// <summary>
        /// W3-05：创建/复用等宽代码样式。字体用系统等宽字体（Windows 优先 Consolas，macOS 优先 Menlo），
        /// 字号 12、长行自动折行、按深浅主题设置文字颜色；拿不到系统字体时回退编辑器默认字体（仍有 helpBox + 复制按钮区分）。
        /// </summary>
        private GUIStyle GetCodeStyle()
        {
            if (_codeStyle != null)
            {
                return _codeStyle;
            }

            Font monospace = GetMonospaceFont();
            _codeStyle = new GUIStyle(EditorStyles.label)
            {
                font = monospace != null ? monospace : EditorStyles.label.font,
                fontSize = 12,
                fontStyle = FontStyle.Normal,
                wordWrap = true,
                richText = false,
                alignment = TextAnchor.UpperLeft,
                padding = new RectOffset(8, 8, 4, 4),
                margin = new RectOffset(0, 0, 2, 2),
                clipping = TextClipping.Clip,
            };
            _codeStyle.normal.textColor = EditorGUIUtility.isProSkin
                ? new Color(0.88f, 0.91f, 0.96f)
                : new Color(0.10f, 0.12f, 0.16f);
            return _codeStyle;
        }

        /// <summary>W3-05：优先从操作系统获取等宽字体（失败只记警告并回退，不影响复制功能）。</summary>
        private static Font GetMonospaceFont()
        {
            if (_monospaceFont != null)
            {
                return _monospaceFont;
            }

            string[] candidates = { "Consolas", "Cascadia Mono", "Menlo", "Monaco", "DejaVu Sans Mono", "Courier New" };
            try
            {
                _monospaceFont = Font.CreateDynamicFontFromOSFont(candidates, 12);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AI 助手] 获取系统等宽字体失败，代码块将使用编辑器默认字体：{ex.Message}");
            }

            return _monospaceFont;
        }

        /// <summary>
        /// W3-05：把代码块正文（不含围栏）写入编辑器剪贴板，按钮短暂显示「已复制 ✓」并打印 Console 验收日志。
        /// EditorGUIUtility.systemCopyBuffer 是 Unity 编辑器提供的剪贴板接口，写入后可粘贴到脚本 / 外部编辑器。
        /// </summary>
        private void CopyCodeBlock(int index, CodeBlockParser.OutputSegment block)
        {
            string code = block.Content ?? string.Empty;
            if (code.Length == 0)
            {
                return;
            }

            EditorGUIUtility.systemCopyBuffer = code;
            _copiedCodeIndex = index;
            _copiedFlashUntil = EditorApplication.timeSinceStartup + 1.5;
            Debug.Log(FormatCopyLog(index, block));
            Repaint();
        }

        /// <summary>W3-05：复制成功后的 Console 验收日志（纯逻辑，便于单测）。</summary>
        internal static string FormatCopyLog(int index, CodeBlockParser.OutputSegment block)
        {
            string content = block.Content ?? string.Empty;
            return $"[AI 助手] 已复制代码块 #{index}（{CodeBlockParser.GetLanguageDisplayName(block.Language)}，{content.Length} 字符）到剪贴板。";
        }

        /// <summary>
        /// W3-05 / W4-03 / W4-05 / W5-01：等「已复制 ✓」提示过期（1.5 秒）后清除状态并重绘一次，恢复对应按钮文案。
        /// 同时处理代码块复制、问题复制、报告 / 问题清单复制与生成脚本复制四套提示。
        /// </summary>
        private void OnEditorUpdate()
        {
            double now = EditorApplication.timeSinceStartup;
            bool needsRepaint = false;

            if (_copiedCodeIndex >= 0 && now >= _copiedFlashUntil)
            {
                _copiedCodeIndex = -1;
                _copiedFlashUntil = 0;
                needsRepaint = true;
            }

            if (_copiedIssueIndex >= 0 && now >= _copiedIssueFlashUntil)
            {
                _copiedIssueIndex = -1;
                _copiedIssueFlashUntil = 0;
                needsRepaint = true;
            }

            if (_copiedExportKind != CopiedExportNone && now >= _copiedExportFlashUntil)
            {
                _copiedExportKind = CopiedExportNone;
                _copiedExportFlashUntil = 0;
                needsRepaint = true;
            }

            if (_copiedGeneratedScript && now >= _copiedGeneratedFlashUntil)
            {
                _copiedGeneratedScript = false;
                _copiedGeneratedFlashUntil = 0;
                needsRepaint = true;
            }

            if (needsRepaint)
            {
                Repaint();
            }
        }

        /// <summary>
        /// 计算主按钮状态（W3-02）：
        /// - 空闲：显示「发送」，输入为空时禁用；
        /// - 请求中：显示「停止」，始终可点（即使输入框内容被改动/清空也能停）；
        /// - 已点击停止、等待请求真正结束：显示「正在停止…」并禁用，防止连点重复取消。
        /// </summary>
        internal static PrimaryButtonState GetPrimaryButtonState(bool isSending, bool stopRequested, bool hasInput)
        {
            if (!isSending)
            {
                return new PrimaryButtonState("发送", hasInput, PrimaryButtonAction.Send);
            }

            if (stopRequested)
            {
                return new PrimaryButtonState("正在停止…", false, PrimaryButtonAction.None);
            }

            return new PrimaryButtonState("停止", true, PrimaryButtonAction.Stop);
        }

        /// <summary>取消后写入输出区的提示：说明请求已中止，并明确告知已输出内容被保留（含字符数）。</summary>
        internal static string FormatStoppedMessage(int receivedChars)
        {
            return receivedChars > 0
                ? $"请求已中止，已保留已输出内容（{receivedChars} 字符）。"
                : "请求已中止（尚未收到回复内容）。";
        }

        /// <summary>
        /// W3-04：脚本打包后的 Console 验收日志（纯逻辑，便于单测）。
        /// - 附带脚本成功：`[AI 助手] 上下文打包：{路径}；未截断（原文 N 字符全部发送）/ 已截断，原文 N 字符，仅发送前 M 字符（K 字符未发送）；
        ///   脚本约 T tokens；System Prompt 643 字符；整条请求估算约 E tokens（含问题 Q 字符），服务端 usage.prompt_tokens=P。`
        /// - 未附带脚本：`[AI 助手] 上下文打包：未附带脚本（原因）；服务端 usage.prompt_tokens=P。`
        /// 「估算」与「服务端 usage.prompt_tokens」并排打印，用来验收 token 粗估口径是否合理（估算只作参考，不参与截断）。
        /// </summary>
        internal static string FormatContextLog(
            string systemPrompt,
            ContextPacker.PackedScript script,
            string question,
            string contextError,
            int promptTokens)
        {
            if (script == null)
            {
                return $"[AI 助手] 上下文打包：未附带脚本（{contextError ?? "未启用"}）；服务端 usage.prompt_tokens={promptTokens}。";
            }

            int systemChars = systemPrompt != null ? systemPrompt.Length : 0;
            int estimate = ContextPacker.EstimateInputTokens(systemChars, script, question);
            string truncationText = script.Truncated
                ? $"已截断，原文 {script.OriginalChars:N0} 字符，仅发送前 {script.UsedChars:N0} 字符（{script.OmittedChars:N0} 字符未发送）"
                : $"未截断（原文 {script.OriginalChars:N0} 字符全部发送）";
            string systemText = systemPrompt != null ? systemPrompt.Length.ToString("N0") + " 字符" : "未启用";

            return $"[AI 助手] 上下文打包：{script.AssetPath}；{truncationText}；脚本约 {script.EstimatedTokens:N0} tokens；" +
                   $"System Prompt {systemText}；整条请求估算约 {estimate:N0} tokens（含问题 {(question != null ? question.Length : 0)} 字符），" +
                   $"服务端 usage.prompt_tokens={promptTokens}。";
        }

        /// <summary>
        /// W4-02：审查请求发出前的 Console 日志（纯逻辑，便于单测）：路径、带行号脚本字符数、审查 Prompt 字符数、
        /// user message 字符数与整条请求的 token 粗估（与 W3-04 的 2 字符 ≈ 1 token 口径一致）。
        /// </summary>
        internal static string FormatReviewRequestLog(ScriptReviewInput.ReviewInput input, string userMessage)
        {
            if (input == null)
            {
                return "[AI 助手] 审查请求：未准备审查输入。";
            }

            int userChars = userMessage != null ? userMessage.Length : 0;
            int totalChars = ReviewPrompt.System.Length + userChars;
            return $"[AI 助手] 审查请求：{input.AssetPath}；带行号脚本 {input.NumberedCharCount:N0} 字符；" +
                   $"审查 System Prompt {ReviewPrompt.System.Length:N0} 字符；user message {userChars:N0} 字符；" +
                   $"整条请求估算约 {ContextPacker.EstimateTokens(totalChars):N0} tokens。";
        }

        /// <summary>
        /// W4-02：审查结果的 Console 验收日志（纯逻辑，便于单测）。
        /// - 成功：`[AI 助手] 审查结果：解析成功，共 N 条问题（高 X / 中 Y / 低 Z）；[未识别严重度 U；][字段不全已跳过 M 条；][行号超出范围 R 条（共 L 行）；]原始回复 K 字符。`
        /// - 降级：`[AI 助手] 审查结果：结构化解析失败（原因），已降级为纯文本显示；原始回复 K 字符。`
        /// </summary>
        internal static string FormatReviewResultLog(CodeReviewResult result)
        {
            if (result == null)
            {
                return "[AI 助手] 审查结果：未解析。";
            }

            int rawChars = result.RawText != null ? result.RawText.Length : 0;
            if (!result.IsSuccess)
            {
                return $"[AI 助手] 审查结果：结构化解析失败（{result.Error}），已降级为纯文本显示；原始回复 {rawChars} 字符。";
            }

            StringBuilder builder = new StringBuilder();
            builder.Append("[AI 助手] 审查结果：解析成功，共 ").Append(result.Count).Append(" 条问题（")
                .Append("高 ").Append(result.HighCount)
                .Append(" / 中 ").Append(result.MediumCount)
                .Append(" / 低 ").Append(result.LowCount);
            if (result.UnknownSeverityCount > 0)
            {
                builder.Append(" / 未识别严重度 ").Append(result.UnknownSeverityCount);
            }

            builder.Append("）");
            if (result.InvalidItemCount > 0)
            {
                builder.Append("；字段不全已跳过 ").Append(result.InvalidItemCount).Append(" 条");
            }

            if (result.LineOutOfRangeCount > 0)
            {
                builder.Append("；行号超出范围 ").Append(result.LineOutOfRangeCount)
                    .Append(" 条（共 ").Append(result.MaxLine).Append(" 行）");
            }

            builder.Append("；原始回复 ").Append(rawChars).Append(" 字符。");
            return builder.ToString();
        }

        /// <summary>
        /// W4-02：审查结束后追加到输出区的结构化摘要（纯逻辑，便于单测）。
        /// - 成功且 0 条：`[审查结果] 解析成功：未发现问题（模型返回空数组 []）。`
        /// - 成功有 N 条：`[审查结果] 解析成功：共 N 条问题（高 X / 中 Y / 低 Z）；[…] ；结果已显示在「审查结果」列表（按严重度排序），点击条目可定位到脚本行。`
        /// - 降级：`[降级显示] 结构化解析失败（原因），已按纯文本保留上面的原始回复；请查看原文或重试。`
        /// </summary>
        internal static string FormatReviewOutputNotice(CodeReviewResult result)
        {
            if (result == null)
            {
                return "[审查结果] 未解析。";
            }

            if (!result.IsSuccess)
            {
                return $"[降级显示] 结构化解析失败（{result.Error}），已按纯文本保留上面的原始回复；请查看原文或重试。";
            }

            if (result.Count == 0)
            {
                return "[审查结果] 解析成功：未发现问题（模型返回空数组 []）。";
            }

            StringBuilder builder = new StringBuilder();
            builder.Append("[审查结果] 解析成功：共 ").Append(result.Count).Append(" 条问题（")
                .Append("高 ").Append(result.HighCount)
                .Append(" / 中 ").Append(result.MediumCount)
                .Append(" / 低 ").Append(result.LowCount);
            if (result.UnknownSeverityCount > 0)
            {
                builder.Append(" / 未识别严重度 ").Append(result.UnknownSeverityCount);
            }

            builder.Append("）");
            if (result.InvalidItemCount > 0)
            {
                builder.Append("；字段不全已跳过 ").Append(result.InvalidItemCount).Append(" 条");
            }

            if (result.LineOutOfRangeCount > 0)
            {
                builder.Append("；行号超出范围 ").Append(result.LineOutOfRangeCount)
                    .Append(" 条（脚本共 ").Append(result.MaxLine).Append(" 行）");
            }

            builder.Append("；结果已显示在「审查结果」列表（按严重度排序），点击条目可定位到脚本行；列表下方可「导出报告 (.md)」或复制到剪贴板。");
            return builder.ToString();
        }

        /// <summary>
        /// 用户点击「停止」（W3-02）：先把按钮切到「正在停止…」并开始计时，再置位取消令牌。
        /// 真正的网络中止由 LLMClient 在下一帧检查到取消后调用 request.Abort()（UnityWebRequest 只能在主线程操作），
        /// 这里不直接碰请求对象；已输出的文本原样保留在界面上，不会被清空。
        /// </summary>
        private void RequestStop()
        {
            if (!_isSending || _stopRequested)
            {
                return;
            }

            _stopRequested = true;
            _stopStopwatch = System.Diagnostics.Stopwatch.StartNew();
            Debug.Log("[AI 助手] 用户点击停止，正在中止请求…");
            _requestCts?.Cancel();
            Repaint();
        }

        /// <summary>发送当前输入（不等待完成，结果由 SendAsync 回写界面）。</summary>
        private void Send()
        {
            if (_isSending)
            {
                return;
            }

            string question = _inputText.Trim();
            if (question.Length == 0)
            {
                return;
            }

            _ = SendAsync(question);
        }

        /// <summary>
        /// 读取本地配置 → 异步流式请求 LLMClient → 增量内容直接追加到输出区，结束后补 tokens 或错误提示。
        /// 流式下「> 问题」标题先写入，随后每个增量块紧跟其后；取消或失败时已输出的内容保留在界面上。
        /// W3-02：用户点「停止」时被取消（Kind = Cancelled）会写 [已停止] 提示；finally 负责把按钮恢复成「发送」，
        /// 并把「点击停止 → 请求结束」的耗时打到 Console；输入框内容未被清空，可立即再次发送。
        /// W3-03：按开关决定是否带 System Prompt（请求发出前快照，请求中途改开关不影响本次请求）；
        /// 成功后按固定三节标题校验回复结构，并把「是否启用 + 结构是否完整」打印到 Console 便于对比验收。
        /// W3-04：按开关决定是否把选中的 .cs 脚本打包到 user message 前（发送时重新读取磁盘最新内容）；
        /// 输出区先写一行 [上下文]（路径 + 字符 / token 估算，选不中时写原因），成功后 Console 打印估算与实际 prompt_tokens 对照。
        /// </summary>
        private async Task SendAsync(string question)
        {
            LLMConfig config = LLMConfig.Load();
            if (!config.IsValid)
            {
                AppendOutput($"> {question}\n[配置错误] {config.ValidationError}\n\n");
                SetHeaderStatus(HeaderStatusKind.Error, config.ValidationError);
                return;
            }

            // 请求前快照：带 System Prompt（SystemPrompt.Default）或不带（null，请求体只有 user 消息）。
            string systemPrompt = _useSystemPrompt ? SystemPrompt.Default : null;

            // W3-04：发送时重新读取当前选中脚本（不复用窗口缓存，保证拿到磁盘上的最新内容）。
            ContextPacker.PackedScript script = null;
            string contextError = null;
            string prompt = question;
            if (_attachSelectedScript)
            {
                if (ContextPacker.TryReadSelectedScript(out script, out contextError))
                {
                    // 脚本正文拼在问题前，作为本次请求的 user message；问题本身仍单独显示在输出区标题里。
                    prompt = ContextPacker.BuildUserMessage(script, question);
                }
                else
                {
                    script = null;
                }
            }

            _isSending = true;
            _stopRequested = false;
            _stopStopwatch = null;
            _requestCts = new CancellationTokenSource();
            SetHeaderStatus(HeaderStatusKind.Busy, "发送");
            AppendOutput($"> {question}\n");
            if (_attachSelectedScript)
            {
                // 输出区先落一行上下文摘要，验收时能直接看到附了哪个文件、用了多少预算、有没有截断。
                AppendOutput(script != null
                    ? $"[上下文] 已附带脚本：{script.AssetPath}；{ContextPacker.FormatUsage(script)}\n"
                    : $"[上下文] 未附带脚本：{contextError}\n");
            }

            Repaint();

            bool receivedAnyDelta = false;
            int receivedChars = 0;

            try
            {
                LLMClient client = LLMRequestSettings.CreateClient(config);
                LLMResult result = await client.SendChatStreamAsync(
                    prompt,
                    delta =>
                    {
                        if (this == null)
                        {
                            return; // 窗口在等待期间被关闭
                        }

                        receivedAnyDelta = true;
                        receivedChars += delta.Length;
                        AppendOutput(delta);
                    },
                    _requestCts.Token,
                    systemPrompt);

                if (this == null)
                {
                    return; // 窗口在等待期间被关闭
                }

                // W6-02：先记录本次请求的用量（耗时 / token / 费用估算 + 追加日志），再更新状态条与输出区。
                RecordRequestUsage(UsageScenario.Chat, config.Model, result, prompt, result.Content);
                ApplyResultHeaderStatus(result);
                string separator = receivedAnyDelta ? "\n" : string.Empty;

                if (result.IsSuccess)
                {
                    // W3-03：验收依据——Console 里这行直接给出「有无 System Prompt」与「三节标题是否齐全」。
                    string[] missingSections = SystemPrompt.FindMissingSections(result.Content);
                    string structureText = missingSections.Length == 0
                        ? "完整（结论 → 代码 → 注意事项）"
                        : $"缺少或顺序不对：{string.Join("、", missingSections)}";
                    Debug.Log($"[AI 助手] System Prompt：{(systemPrompt != null ? "已启用" : "未启用")}；输出结构检查：{structureText}。");

                    // W3-04：验收依据——Console 同时给出「脚本打包统计（截断情况）」「整条请求估算」与服务端真实 usage.prompt_tokens。
                    Debug.Log(FormatContextLog(systemPrompt, script, question, contextError, result.PromptTokens));

                    // W3-05：验收依据——助手回复里识别到几个代码块、是否闭合、总字符数（便于和输出区视觉对照）。
                    Debug.Log($"[AI 助手] 输出区代码块：{CodeBlockParser.DescribeCodeBlocks(result.Content)}。");

                    AppendOutput(
                        $"{separator}（tokens: prompt={result.PromptTokens}, completion={result.CompletionTokens}, total={result.TotalTokens}）\n\n");
                }
                else if (result.Kind == LLMResult.ErrorKind.Cancelled)
                {
                    AppendOutput($"{separator}[已停止] {FormatStoppedMessage(receivedChars)}\n\n");
                }
                else
                {
                    // 重试过才标注尝试次数，避免首次失败时输出显得啰嗦。
                    string attemptsText = result.Attempts > 1 ? $"（共尝试 {result.Attempts} 次）" : string.Empty;
                    AppendOutput($"{separator}[请求失败] {result.ErrorMessage}{attemptsText}\n\n");
                }
            }
            catch (Exception ex)
            {
                // LLMClient 已把网络/解析问题转成 LLMResult；这里兜底处理未预期异常，避免静默丢失。
                Debug.LogError($"[AI 助手] 发送时发生未预期异常：{ex}");
                if (this != null)
                {
                    SetHeaderStatus(HeaderStatusKind.Error, ex.Message);
                    string separator = receivedAnyDelta ? "\n" : string.Empty;
                    AppendOutput($"{separator}[请求失败] 未预期异常：{ex.Message}\n\n");
                }
            }
            finally
            {
                bool stopRequestedByUser = _stopRequested;
                long stopElapsedMilliseconds = _stopStopwatch != null ? _stopStopwatch.ElapsedMilliseconds : 0;

                CancellationTokenSource cts = _requestCts;
                _requestCts = null;
                _isSending = false;
                ResetBusyHeaderStatus();
                _stopRequested = false;
                _stopStopwatch = null;
                cts?.Dispose();

                if (stopRequestedByUser)
                {
                    // 验收依据：Console 里这条的「耗时」就是「点击停止 → 请求结束、按钮恢复」的实际时间（应远小于 1 秒）。
                    Debug.Log(
                        $"[AI 助手] 请求已停止：点击停止到结束耗时 {stopElapsedMilliseconds} ms，已保留 {receivedChars} 字符，按钮已恢复为「发送」。");
                }

                if (this != null)
                {
                    Repaint();
                }
            }
        }

        /// <summary>追加一条输出记录并滚动到底部；同时按 W3-05 规则重新切分普通文本 / 代码块片段。</summary>
        private void AppendOutput(string text)
        {
            _outputText += text;
            _outputSegments = CodeBlockParser.Parse(_outputText);
            _outputScroll.y = float.MaxValue;
            Repaint();
        }

        /// <summary>清空输入与输出区域（含代码块分段、复制提示状态、最近一次审查结果与问题列表 / 定位提示、生成脚本结果、工具选择结果）。</summary>
        private void Clear()
        {
            _inputText = string.Empty;
            _outputText = string.Empty;
            _outputSegments = new List<CodeBlockParser.OutputSegment>();
            _copiedCodeIndex = -1;
            _copiedFlashUntil = 0;
            ResetGeneratedScriptState();
            ResetReviewResultState();
            ResetToolCallState();
            _outputScroll = Vector2.zero;
            GUI.FocusControl(null);
            Repaint();
        }
    }
}
