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

        private string _inputText = string.Empty;
        private string _outputText = string.Empty;
        private Vector2 _outputScroll;
        private bool _isSending;
        private bool _stopRequested;
        private CancellationTokenSource _requestCts;

        /// <summary>W3-03：是否在请求里带上 System Prompt（默认开启，开关状态存 EditorPrefs，跨窗口会话保留）。</summary>
        private bool _useSystemPrompt = true;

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
        }

        private void OnDisable()
        {
            // 窗口关闭时取消进行中的请求，避免请求完成后回写已销毁的窗口。
            _requestCts?.Cancel();
        }

        private void DrawHeader()
        {
            EditorGUILayout.LabelField("向大模型提问", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                $"流式输出：回复逐块显示（逐字出现）。超过 {LLMClient.DefaultTimeoutSeconds} 秒没有收到新内容视为超时；" +
                $"在输出任何内容前失败会自动重试最多 {LLMClient.DefaultMaxRetries} 次（已输出后不重试，避免重复）。\n" +
                "请求中主按钮会变成「停止」：点击后立即中止请求并保留已输出内容，结束后可再次发送。\n" +
                "默认使用 System Prompt（Unity 资深工具工程师 + 固定输出「结论 / 代码 / 注意事项」）；可取消勾选做「有无 System Prompt」对比，Console 会打印结构检查结果。\n" +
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

            _isSending = true;
            _stopRequested = false;
            _stopStopwatch = null;
            _requestCts = new CancellationTokenSource();
            AppendOutput($"> {question}\n");
            Repaint();

            bool receivedAnyDelta = false;
            int receivedChars = 0;

            try
            {
                LLMClient client = new LLMClient(config);
                LLMResult result = await client.SendChatStreamAsync(
                    question,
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
