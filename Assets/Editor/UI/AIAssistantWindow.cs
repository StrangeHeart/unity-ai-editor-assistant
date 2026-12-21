using UnityEditor;
using UnityEngine;

namespace UnityAiAssistant.Editor.UI
{
    /// <summary>
    /// AI 助手编辑器窗口（W2-01 骨架）。
    /// 通过菜单 Window/AI 助手 打开，包含输入框、发送按钮与输出区域。
    /// 当前阶段「发送」只把输入写入 Console；W2-02 接入 LLMClient 后替换为真实请求。
    /// </summary>
    public class AIAssistantWindow : EditorWindow
    {
        private const string WindowTitle = "AI 助手";
        private const string MenuPath = "Window/AI 助手";

        private string _inputText = string.Empty;
        private string _outputText = string.Empty;
        private Vector2 _outputScroll;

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

        private void DrawHeader()
        {
            EditorGUILayout.LabelField("向大模型提问", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "W2-01 骨架阶段：输入问题并点击「发送」，内容会写入 Unity Console。W2-02 起接入 DeepSeek 返回真实回复。",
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
                GUILayout.FlexibleSpace();

                // 输入为空时禁用发送，避免发出空问题。
                using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(_inputText)))
                {
                    if (GUILayout.Button("发送", GUILayout.Width(80f), GUILayout.Height(24f)))
                    {
                        Send();
                    }
                }

                if (GUILayout.Button("清空", GUILayout.Width(80f), GUILayout.Height(24f)))
                {
                    Clear();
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

        /// <summary>发送当前输入：骨架阶段只打印到 Console，并在输出区留一条记录。</summary>
        private void Send()
        {
            string question = _inputText.Trim();
            if (question.Length == 0)
            {
                return;
            }

            Debug.Log($"[AI 助手] 用户输入: {question}");

            _outputText += $"> {question}\n[骨架阶段] 已写入 Console，W2-02 将显示模型回复。\n\n";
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
