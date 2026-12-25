using System;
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

        /// <summary>「点击停止 → 请求真正结束」的计时器，仅用于 Console 日志验证 1 秒内结束。</summary>
        private System.Diagnostics.Stopwatch _stopStopwatch;

        /// <summary>菜单入口：打开或聚焦 AI 助手窗口。</summary>
        [MenuItem(MenuPath)]
        public static void Open()
        {
            AIAssistantWindow window = GetWindow<AIAssistantWindow>(WindowTitle);
            window.minSize = new Vector2(420f, 360f);
            window.Show();
        }

        private void OnGUI()
        {
            DrawHeader();
            DrawInputArea();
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
        }

        private void OnDisable()
        {
            // 窗口关闭时取消进行中的请求，避免请求完成后回写已销毁的窗口；同时取消选中事件订阅。
            Selection.selectionChanged -= OnSelectionChanged;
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

        private void DrawActionBar()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("设置…", GUILayout.Width(70f), GUILayout.Height(24f)))
                {
                    AIAssistantSettingsWindow.Open();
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

                string display = string.IsNullOrEmpty(_outputText) ? "（尚无输出）" : _outputText;
                EditorGUILayout.LabelField(display, EditorStyles.wordWrappedLabel, GUILayout.ExpandHeight(true));

                EditorGUILayout.EndScrollView();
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

        /// <summary>追加一条输出记录并滚动到底部。</summary>
        private void AppendOutput(string text)
        {
            _outputText += text;
            _outputScroll.y = float.MaxValue;
            Repaint();
        }

        /// <summary>清空输入与输出区域。</summary>
        private void Clear()
        {
            _inputText = string.Empty;
            _outputText = string.Empty;
            _outputScroll = Vector2.zero;
            GUI.FocusControl(null);
            Repaint();
        }
    }
}
