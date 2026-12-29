using System;
using System.Collections.Generic;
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
    /// 可通过窗口按钮或菜单 Tools/AI 助手/审查选中脚本 读取全文并生成带行号文本，同时在 Console 打印路径与行数（本步不发请求）。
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

        private const string WindowTitle = "AI 助手";
        private const string MenuPath = "Window/AI 助手";
        private const string ReviewMenuPath = "Tools/AI 助手/审查选中脚本";
        private const string UseSystemPromptPrefKey = "UnityAiAssistant.UseSystemPrompt";
        private const string AttachSelectedScriptPrefKey = "UnityAiAssistant.AttachSelectedScript";

        private string _inputText = string.Empty;
        private string _outputText = string.Empty;
        private Vector2 _outputScroll;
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
        private bool _showReviewPreview;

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

        /// <summary>W4-01：菜单入口「Tools/AI 助手/审查选中脚本」——打开窗口并读取当前选中的 .cs，Console 打印路径与行数。</summary>
        [MenuItem(ReviewMenuPath)]
        public static void ReviewSelectedScriptFromMenu()
        {
            OpenWindow().PrepareReviewInput();
        }

        /// <summary>打开 / 聚焦 AI 助手窗口并返回实例（供菜单入口复用，避免重复写 GetWindow 参数）。</summary>
        internal static AIAssistantWindow OpenWindow()
        {
            AIAssistantWindow window = GetWindow<AIAssistantWindow>(WindowTitle);
            // W4-01 起窗口多了「审查输入」区，最小高度相应调高，避免输出区被挤得只剩一条缝。
            window.minSize = new Vector2(440f, 460f);
            window.Show();
            return window;
        }

        private void OnGUI()
        {
            DrawHeader();
            DrawInputArea();
            DrawReviewInputArea();
            DrawActionBar();
            DrawOutputArea();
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
        /// 不打印 Console 日志——只有点击按钮或菜单入口 <see cref="PrepareReviewInput"/> 时才验收式打印。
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
        /// W4-01：准备审查输入（按钮 / 菜单入口）——重新读盘拿最新内容，成功打印路径 / 文件名 / 行数 / 字符数，
        /// 失败打印中文原因（不弹阻塞对话框）。本步只准备输入并展示，不发起网络请求（W4-02 再接审查 Prompt）。
        /// </summary>
        private void PrepareReviewInput()
        {
            RefreshReviewInput();
            if (_reviewInput != null)
            {
                Debug.Log(ScriptReviewInput.FormatLog(_reviewInput));
            }
            else
            {
                Debug.LogWarning($"[AI 助手] 无法准备审查输入：{_reviewError}");
            }

            Repaint();
        }

        private void DrawHeader()
        {
            EditorGUILayout.LabelField("向大模型提问", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                $"流式输出：回复逐块显示（逐字出现）。超过 {LLMClient.DefaultTimeoutSeconds} 秒没有收到新内容视为超时；" +
                $"在输出任何内容前失败会自动重试最多 {LLMClient.DefaultMaxRetries} 次（已输出后不重试，避免重复）。\n" +
                "请求中主按钮会变成「停止」：点击后立即中止请求并保留已输出内容，结束后可再次发送。\n" +
                "默认使用 System Prompt（Unity 资深工具工程师 + 固定输出「结论 / 代码 / 注意事项」）；可取消勾选做「有无 System Prompt」对比，Console 会打印结构检查结果。\n" +
                $"勾选「附上选中的 .cs 脚本」后，会把 Project 窗口选中的脚本拼到问题前（单文件最多 {ContextPacker.MaxScriptChars:N0} 字符，超出截断并在窗口与输出区提示）。\n" +
                "回复里的 ``` 代码块会自动用等宽字体单独显示，并带「复制代码」按钮（复制内容不含围栏，流式输出中未闭合的代码块也可复制）。\n" +
                "「审查输入」区（W4-01）：显示选中 .cs 的文件名 / 总行数 / 字符数，可展开预览带行号文本（`N | 原文`）；" +
                "点「审查选中脚本」或菜单 Tools/AI 助手/审查选中脚本 会在 Console 打印路径与行数（本步只准备输入，不发请求）。\n" +
                "Key 来源（环境变量 / 临时输入 / 仓库外本地配置）见左侧「设置…」；请求体与结果打印到 Console。",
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
                if (GUILayout.Button("设置…", GUILayout.Width(70f), GUILayout.Height(24f)))
                {
                    AIAssistantSettingsWindow.Open();
                }

                // W4-01：读取选中 .cs 全文并生成带行号文本；本步只准备输入 + 打 Console 日志，不发请求。
                using (new EditorGUI.DisabledScope(_isSending))
                {
                    if (GUILayout.Button("审查选中脚本", GUILayout.Width(100f), GUILayout.Height(24f)))
                    {
                        PrepareReviewInput();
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
                    if (GUILayout.Button(primary.Label, GUILayout.Width(90f), GUILayout.Height(24f)))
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
                    if (GUILayout.Button("清空", GUILayout.Width(80f), GUILayout.Height(24f)))
                    {
                        Clear();
                    }
                }
            }

            EditorGUILayout.Space(4f);
        }

        private void DrawOutputArea()
        {
            EditorGUILayout.LabelField("输出", EditorStyles.boldLabel);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.ExpandHeight(true)))
            {
                _outputScroll = EditorGUILayout.BeginScrollView(_outputScroll, GUILayout.ExpandHeight(true));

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
                }

                EditorGUILayout.EndScrollView();
            }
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
                    // Tab 按 4 个空格显示（复制仍保持原文，仅展示对齐）；长行折行显示，按略窄于实际宽度估算高度避免裁掉末行。
                    string displayCode = code.Replace("\t", "    ");
                    float availableWidth = Mathf.Max(120f, EditorGUIUtility.currentViewWidth - 96f);
                    float codeHeight = codeStyle.CalcHeight(new GUIContent(displayCode), availableWidth) + 10f;
                    EditorGUILayout.LabelField(displayCode, codeStyle, GUILayout.Height(codeHeight));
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

        /// <summary>W3-05：等「已复制 ✓」提示过期（1.5 秒）后清除状态并重绘一次，恢复按钮文案为「复制代码」。</summary>
        private void OnEditorUpdate()
        {
            if (_copiedCodeIndex < 0)
            {
                return;
            }

            if (EditorApplication.timeSinceStartup >= _copiedFlashUntil)
            {
                _copiedCodeIndex = -1;
                _copiedFlashUntil = 0;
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
                LLMClient client = new LLMClient(config);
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

                // 已输出过内容时先换行再写状态，否则紧随问题下一行写，避免多出空行。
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

        /// <summary>清空输入与输出区域（含代码块分段与复制提示状态）。</summary>
        private void Clear()
        {
            _inputText = string.Empty;
            _outputText = string.Empty;
            _outputSegments = new List<CodeBlockParser.OutputSegment>();
            _copiedCodeIndex = -1;
            _copiedFlashUntil = 0;
            _outputScroll = Vector2.zero;
            GUI.FocusControl(null);
            Repaint();
        }
    }
}
