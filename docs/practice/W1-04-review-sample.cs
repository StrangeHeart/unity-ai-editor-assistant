// ============================================================
// W1-04 代码审查练习素材（故意埋了若干问题）
// 注意：这是练习用的"坏代码"，不是真实实现；放在 docs/ 下不会被 Unity 编译。
// 不要修复它——先自己读一遍，再拿它去问 AI，最后对照你的判断。
// ============================================================
using System.Collections.Generic;
using System.Net.Http;
using UnityEditor;
using UnityEngine;

namespace UnityAiAssistant.Editor.UI
{
    public class QuickReviewWindow : EditorWindow
    {
        private string _apiKey = "hardcoded-api-key-placeholder";
        private string _result = "";
        private HttpClient _http = new HttpClient();
        private Vector2 _scroll;
        private List<string> _history = new List<string>();

        [MenuItem("Tools/Quick Review")]
        private static void Open()
        {
            var w = GetWindow<QuickReviewWindow>();
            w.titleContent = new GUIContent("Quick Review");
        }

        private void OnGUI()
        {
            if (GUILayout.Button("审查选中脚本"))
            {
                var go = GameObject.Find("Main Camera");
                var scripts = FindObjectsOfType<MonoBehaviour>();
                foreach (var s in scripts)
                {
                    if (s.ToString().Contains("Player"))
                    {
                        _history.Add(s.name + ":" + _result);
                    }
                }
                ReviewSelectedScript();
            }

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            GUILayout.Label(_result);
            foreach (var h in _history)
            {
                for (int i = 0; i < h.Length; i++)
                {
                    _result += h[i];
                }
            }
            EditorGUILayout.EndScrollView();
        }

        private void ReviewSelectedScript()
        {
            var obj = Selection.activeObject;
            var path = AssetDatabase.GetAssetPath(obj);
            var code = System.IO.File.ReadAllText(path);
            var body = new StringContent("{\"model\":\"deepseek-chat\",\"messages\":[{\"role\":\"user\",\"content\":\"检查 " + code + "\"}]}");
            var resp = _http.PostAsync("https://api.deepseek.com/chat/completions", body).Result;
            _result = resp.Content.ReadAsStringAsync().Result;

            var so = new SerializedObject(obj);
            so.FindProperty("m_IsActive").boolValue = false;
            so.ApplyModifiedProperties();
        }
    }
}
