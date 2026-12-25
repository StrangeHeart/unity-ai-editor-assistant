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
    /// </summary>
    public class AIAssistantWindow : EditorWindow
    {
        private const string WindowTitle = "AI 助手";
        private const string MenuPath = "Window/AI 助手";

        private string _inputText = string.Empty;
        private string _outputText = string.Empty;
        private Vector2 _outputScroll;
        private bool _isSending;
        private CancellationTokenSource _requestCts;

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
                "Key 来源（环境变量 / 临时输入 / 仓库外本地配置）见左侧「设置…」；请求体与结果打印到 Console。",
                MessageType.Info);
            EditorGUILayout.Space(4f);
        }

        private void DrawInputArea()
        {
            EditorGUILayout.LabelField("输入", EditorStyles.boldLabel);
            _inputText = EditorGUILayout.TextArea(_inputText, GUILayout.Height(80f), GUILayout.ExpandWidth(true));
            EditorGUILayout.LabelField($"{_inputText.Length} 字", EditorStyles.miniLabel);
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

                if (_isSending)
                {
                    EditorGUILayout.LabelField("请求中…", EditorStyles.miniLabel, GUILayout.Width(70f));
                    if (GUILayout.Button("取消", GUILayout.Width(80f), GUILayout.Height(24f)))
                    {
                        _requestCts?.Cancel();
                    }
                }

                // 输入为空或正在请求时禁用发送，避免重复提交。
                using (new EditorGUI.DisabledScope(_isSending || string.IsNullOrWhiteSpace(_inputText)))
                {
                    if (GUILayout.Button("发送", GUILayout.Width(80f), GUILayout.Height(24f)))
                    {
                        Send();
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
        /// </summary>
        private async Task SendAsync(string question)
        {
            LLMConfig config = LLMConfig.Load();
            if (!config.IsValid)
            {
                AppendOutput($"> {question}\n[配置错误] {config.ValidationError}\n\n");
                return;
            }

            _isSending = true;
            _requestCts = new CancellationTokenSource();
            AppendOutput($"> {question}\n");
            Repaint();

            bool receivedAnyDelta = false;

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
                        AppendOutput(delta);
                    },
                    _requestCts.Token);

                if (this == null)
                {
                    return; // 窗口在等待期间被关闭
                }

                // 已输出过内容时先换行再写状态，否则紧随问题下一行写，避免多出空行。
                string separator = receivedAnyDelta ? "\n" : string.Empty;

                if (result.IsSuccess)
                {
                    AppendOutput(
                        $"{separator}（tokens: prompt={result.PromptTokens}, completion={result.CompletionTokens}, total={result.TotalTokens}）\n\n");
                }
                else if (result.Kind == LLMResult.ErrorKind.Cancelled)
                {
                    AppendOutput($"{separator}[已取消] {result.ErrorMessage}\n\n");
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
                CancellationTokenSource cts = _requestCts;
                _requestCts = null;
                _isSending = false;
                cts?.Dispose();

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
