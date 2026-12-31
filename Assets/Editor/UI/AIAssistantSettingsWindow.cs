using System;
using System.Globalization;
using System.IO;
using UnityAiAssistant.Editor.Core;
using UnityEditor;
using UnityEngine;

namespace UnityAiAssistant.Editor.UI
{
    /// <summary>
    /// AI 助手设置页（W2-04，W6-01 扩展请求参数）：
    /// - 展示当前配置是否可用、Key 来源与掩码（永不显示完整 Key）；
    /// - 配置连接参数：Base URL、Model（即模型名）、API Key（PasswordField 输入，不回填已有 Key）；
    /// - 支持「临时使用」Key（仅本次会话、只存内存，不写磁盘）；
    /// - 支持保存到仓库外本地配置（默认 %APPDATA%\UnityAiAssistant\ai-assistant.json，路径存 EditorPrefs）；
    /// - 支持迁移旧版 UserSettings 配置、删除本地配置、修改/恢复配置路径；
    /// - W6-01：请求参数（温度 / 最大 token / 超时）存 EditorPrefs，「应用请求参数」后无需重启、无需重编译，
    ///   下一次请求立即按新参数发出（见 <see cref="LLMRequestSettings"/>）。
    /// </summary>
    public class AIAssistantSettingsWindow : EditorWindow
    {
        private const string WindowTitle = "AI 助手设置";
        private const string MenuPath = "Window/AI 助手设置";

        private string _baseUrl = LLMConfig.DefaultBaseUrl;
        private string _model = LLMConfig.DefaultModel;
        private string _apiKeyInput = string.Empty;
        private string _configPath = string.Empty;
        private double _temperature = LLMRequestSettings.DefaultTemperature;
        private int _maxTokens = LLMRequestSettings.DefaultMaxTokens;
        private int _timeoutSeconds = LLMRequestSettings.DefaultTimeoutSeconds;
        private string _statusMessage = string.Empty;
        private MessageType _statusType = MessageType.Info;
        private Vector2 _scroll;

        /// <summary>菜单入口：打开或聚焦设置窗口。</summary>
        [MenuItem(MenuPath)]
        public static void Open()
        {
            AIAssistantSettingsWindow window = GetWindow<AIAssistantSettingsWindow>(WindowTitle);
            window.minSize = new Vector2(480f, 580f);
            window.ReloadFields();
            window.Show();
        }

        private void OnEnable()
        {
            ReloadFields();
        }

        private void ReloadFields()
        {
            LLMConfig config = LLMConfig.Load();
            _baseUrl = config.BaseUrl;
            _model = config.Model;
            _apiKeyInput = string.Empty;
            _configPath = LLMConfig.GetConfiguredConfigPath();
            _temperature = LLMRequestSettings.Temperature;
            _maxTokens = LLMRequestSettings.MaxTokens;
            _timeoutSeconds = LLMRequestSettings.TimeoutSeconds;
            Repaint();
        }

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            EditorGUILayout.LabelField("AI 助手设置 · API Key 安全存储", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                $"Key 优先级：环境变量 {LLMConfig.EnvVarName} > 临时输入（仅本次会话）> 仓库外本地配置。\n" +
                "Key 只从本机读取，不写入代码与日志；本地配置默认在仓库外，不会入库。",
                MessageType.Info);
            EditorGUILayout.Space(4f);

            DrawCurrentState();
            EditorGUILayout.Space(6f);
            DrawEditorFields();
            EditorGUILayout.Space(6f);
            DrawRequestSettings();
            EditorGUILayout.Space(6f);
            DrawKeyActions();
            EditorGUILayout.Space(6f);
            DrawPathSettings();

            if (!string.IsNullOrEmpty(_statusMessage))
            {
                EditorGUILayout.Space(6f);
                EditorGUILayout.HelpBox(_statusMessage, _statusType);
            }

            EditorGUILayout.EndScrollView();
        }

        private void DrawCurrentState()
        {
            LLMConfig config = LLMConfig.Load();

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField($"当前状态：{(config.IsValid ? "可用" : "不可用")}", EditorStyles.boldLabel);
                EditorGUILayout.LabelField($"Key 来源：{DescribeSource(config)}");
                EditorGUILayout.LabelField($"Key（掩码）：{LLMConfig.MaskApiKey(config.ApiKey)}");
                if (!string.IsNullOrEmpty(config.SourcePath))
                {
                    EditorGUILayout.LabelField($"本地配置文件：{config.SourcePath}");
                }
                if (!string.IsNullOrEmpty(config.ValidationError))
                {
                    EditorGUILayout.HelpBox(config.ValidationError, MessageType.Warning);
                }
            }

            string legacyPath = LLMConfig.GetLegacyConfigPath();
            if (File.Exists(legacyPath))
            {
                EditorGUILayout.HelpBox(
                    $"检测到旧版配置仍在项目目录内：{legacyPath}\n" +
                    "它已被 .gitignore 忽略、不会入库；建议点击下方「迁移旧版配置」搬到仓库外。",
                    MessageType.Info);
            }
        }

        private static string DescribeSource(LLMConfig config)
        {
            switch (config.ApiKeySource)
            {
                case LLMConfig.KeySource.EnvironmentVariable:
                    return $"环境变量 {LLMConfig.EnvVarName}（优先级最高，当前生效）";
                case LLMConfig.KeySource.SessionOverride:
                    return "临时输入（仅本次会话，不写磁盘）";
                case LLMConfig.KeySource.LocalFile:
                    return "本地配置文件";
                default:
                    return "未配置";
            }
        }

        private void DrawEditorFields()
        {
            EditorGUILayout.LabelField("连接参数", EditorStyles.boldLabel);
            _baseUrl = EditorGUILayout.TextField("Base URL", _baseUrl);
            _model = EditorGUILayout.TextField("模型名（Model）", _model);
            _apiKeyInput = EditorGUILayout.PasswordField("API Key", _apiKeyInput);
            EditorGUILayout.LabelField("API Key 输入框不会回填已有 Key；留空表示不修改。", EditorStyles.miniLabel);
        }

        /// <summary>
        /// W6-01：请求参数区——温度（滑块 0~2）、最大 token、超时；点「应用请求参数」写入 EditorPrefs（越界值自动钳制），
        /// 并提示「无需重启，下一次请求立即生效」。另提供「恢复默认请求参数」。
        /// </summary>
        private void DrawRequestSettings()
        {
            EditorGUILayout.LabelField("请求参数（存 EditorPrefs，应用后下一次请求立即生效）", EditorStyles.boldLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                _temperature = EditorGUILayout.Slider(
                    "温度（temperature）",
                    (float)_temperature,
                    (float)LLMRequestSettings.MinTemperature,
                    (float)LLMRequestSettings.MaxTemperature);
                GUILayout.Label(_temperature.ToString("0.00", CultureInfo.InvariantCulture), GUILayout.Width(42f));
            }

            _maxTokens = EditorGUILayout.IntField("最大 token（max_tokens）", _maxTokens);
            _timeoutSeconds = EditorGUILayout.IntField("超时（秒）", _timeoutSeconds);

            EditorGUILayout.LabelField(
                string.Format(
                    CultureInfo.InvariantCulture,
                    "范围：温度 {0:0.#}~{1:0.#}（默认 {2:0.#}，代码审查 / 生成脚本可调低到 0.2~0.5 更稳定）；" +
                    "最大 token {3}~{4}（默认 {5}，生成脚本至少用 {6}）；" +
                    "超时 {7}~{8} 秒（默认 {9}，流式请求按「多久没收到新内容」计）。",
                    LLMRequestSettings.MinTemperature,
                    LLMRequestSettings.MaxTemperature,
                    LLMRequestSettings.DefaultTemperature,
                    LLMRequestSettings.MinMaxTokens,
                    LLMRequestSettings.MaxMaxTokens,
                    LLMRequestSettings.DefaultMaxTokens,
                    ScriptGenerationPrompt.MaxTokens,
                    LLMRequestSettings.MinTimeoutSeconds,
                    LLMRequestSettings.MaxTimeoutSeconds,
                    LLMRequestSettings.DefaultTimeoutSeconds),
                EditorStyles.wordWrappedMiniLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("应用请求参数", GUILayout.Height(24f)))
                {
                    ApplyRequestSettings();
                }

                if (GUILayout.Button("恢复默认请求参数", GUILayout.Height(24f)))
                {
                    LLMRequestSettings.ResetToDefaults();
                    ReloadFields();
                    SetStatus(
                        $"已恢复默认请求参数：{LLMRequestSettings.FormatSummary()}。无需重启，下一次请求立即生效。",
                        MessageType.Info);
                }
            }
        }

        /// <summary>把界面上的温度 / 最大 token / 超时钳制后写入 EditorPrefs（越界会给出提示）。</summary>
        private void ApplyRequestSettings()
        {
            double clampedTemperature = LLMRequestSettings.ClampTemperature(_temperature);
            int clampedMaxTokens = LLMRequestSettings.ClampMaxTokens(_maxTokens);
            int clampedTimeoutSeconds = LLMRequestSettings.ClampTimeoutSeconds(_timeoutSeconds);
            bool clamped = Math.Abs(clampedTemperature - _temperature) > 0.0001
                || clampedMaxTokens != _maxTokens
                || clampedTimeoutSeconds != _timeoutSeconds;

            LLMRequestSettings.Temperature = clampedTemperature;
            LLMRequestSettings.MaxTokens = clampedMaxTokens;
            LLMRequestSettings.TimeoutSeconds = clampedTimeoutSeconds;
            _temperature = LLMRequestSettings.Temperature;
            _maxTokens = LLMRequestSettings.MaxTokens;
            _timeoutSeconds = LLMRequestSettings.TimeoutSeconds;

            string clampNote = clamped ? "\n（超出范围的值已自动钳制到允许范围）" : string.Empty;
            SetStatus(
                $"已应用请求参数：{LLMRequestSettings.FormatSummary()}。无需重启，下一次请求立即生效。{clampNote}",
                MessageType.Info);
        }

        private void DrawKeyActions()
        {
            EditorGUILayout.LabelField("Key 操作", EditorStyles.boldLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("临时使用（仅本次会话）", GUILayout.Height(24f)))
                {
                    UseTemporarily();
                }

                if (GUILayout.Button("清除临时 Key", GUILayout.Height(24f)))
                {
                    LLMConfig.ClearSessionApiKey();
                    _apiKeyInput = string.Empty;
                    ReloadFields();
                    SetStatus("已清除临时 Key。", MessageType.Info);
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("保存到本地配置（仓库外）", GUILayout.Height(24f)))
                {
                    SaveToLocalConfig();
                }

                if (GUILayout.Button("删除本地配置…", GUILayout.Height(24f)))
                {
                    DeleteLocalConfigs();
                }
            }
        }

        private void DrawPathSettings()
        {
            EditorGUILayout.LabelField("配置文件路径（存于 EditorPrefs，可改）", EditorStyles.boldLabel);
            _configPath = EditorGUILayout.TextField("路径", _configPath);
            EditorGUILayout.LabelField($"默认路径：{LLMConfig.GetDefaultConfigPath()}", EditorStyles.miniLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("应用路径", GUILayout.Height(24f)))
                {
                    ApplyConfigPath();
                }

                if (GUILayout.Button("恢复默认路径", GUILayout.Height(24f)))
                {
                    LLMConfig.SetConfiguredConfigPath(string.Empty);
                    ReloadFields();
                    SetStatus($"已恢复默认配置路径：{LLMConfig.GetConfiguredConfigPath()}", MessageType.Info);
                }

                if (GUILayout.Button("迁移旧版配置", GUILayout.Height(24f)))
                {
                    MigrateLegacyConfig();
                }
            }
        }

        private void UseTemporarily()
        {
            if (string.IsNullOrWhiteSpace(_apiKeyInput))
            {
                SetStatus("请先在 API Key 输入框填入 Key。", MessageType.Warning);
                return;
            }

            LLMConfig.SetSessionApiKey(_apiKeyInput);
            _apiKeyInput = string.Empty;
            GUI.FocusControl(null);
            SetStatus("已临时使用该 Key（仅本次会话、只存内存；脚本重编译或关闭编辑器后失效）。", MessageType.Info);
        }

        private void SaveToLocalConfig()
        {
            try
            {
                LLMConfig current = LLMConfig.Load();
                bool hasInput = !string.IsNullOrWhiteSpace(_apiKeyInput);
                if (!hasInput && current.ApiKeySource == LLMConfig.KeySource.EnvironmentVariable)
                {
                    SetStatus(
                        $"当前 Key 来自环境变量 {LLMConfig.EnvVarName}；如需保存到本地配置，请在 API Key 输入框重新粘贴 Key。",
                        MessageType.Warning);
                    return;
                }

                string key = hasInput ? _apiKeyInput.Trim() : current.ApiKey;
                if (string.IsNullOrWhiteSpace(key))
                {
                    SetStatus("请先在 API Key 输入框填入 Key。", MessageType.Warning);
                    return;
                }

                string savedPath = LLMConfig.SaveToLocalConfig(_baseUrl, _model, key);
                LLMConfig.ClearSessionApiKey();
                _apiKeyInput = string.Empty;
                GUI.FocusControl(null);
                ReloadFields();
                SetStatus($"已保存到仓库外本地配置：{savedPath}\n（该文件位于仓库外，不会被 git 跟踪。）", MessageType.Info);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException)
            {
                SetStatus($"保存失败：{ex.Message}", MessageType.Error);
            }
        }

        private void DeleteLocalConfigs()
        {
            string primaryPath = LLMConfig.GetConfiguredConfigPath();
            string legacyPath = LLMConfig.GetLegacyConfigPath();
            bool hasPrimary = File.Exists(primaryPath);
            bool hasLegacy = File.Exists(legacyPath) && !string.Equals(legacyPath, primaryPath, StringComparison.OrdinalIgnoreCase);

            if (!hasPrimary && !hasLegacy)
            {
                SetStatus("没有本地配置文件可删除（如设置了环境变量 Key，它不受影响）。", MessageType.Info);
                return;
            }

            string list = string.Empty;
            if (hasPrimary)
            {
                list += $"• {primaryPath}\n";
            }
            if (hasLegacy)
            {
                list += $"• {legacyPath}\n";
            }

            bool confirmed = EditorUtility.DisplayDialog(
                "删除本地配置",
                $"将删除以下本地配置文件：\n{list}\n删除后需重新输入 Key 或设置环境变量 {LLMConfig.EnvVarName}。是否继续？",
                "删除",
                "取消");
            if (!confirmed)
            {
                return;
            }

            try
            {
                LLMConfig.DeleteLocalConfig(primaryPath);
                LLMConfig.DeleteLocalConfig(legacyPath);
                LLMConfig.ClearSessionApiKey();
                _apiKeyInput = string.Empty;
                ReloadFields();
                SetStatus("已删除本地配置（临时 Key 也已清除）。", MessageType.Info);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                SetStatus($"删除失败：{ex.Message}", MessageType.Error);
            }
        }

        private void ApplyConfigPath()
        {
            string trimmed = (_configPath ?? string.Empty).Trim();
            if (trimmed.Length > 0 && !Path.IsPathRooted(trimmed))
            {
                SetStatus("配置路径必须是绝对路径（例如 C:\\Users\\...\\ai-assistant.json）。", MessageType.Warning);
                return;
            }

            try
            {
                LLMConfig.SetConfiguredConfigPath(trimmed);
                ReloadFields();
                SetStatus($"已应用配置路径：{LLMConfig.GetConfiguredConfigPath()}", MessageType.Info);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                SetStatus($"应用路径失败：{ex.Message}", MessageType.Error);
            }
        }

        private void MigrateLegacyConfig()
        {
            string legacyPath = LLMConfig.GetLegacyConfigPath();
            string targetPath = LLMConfig.GetConfiguredConfigPath();

            if (!File.Exists(legacyPath))
            {
                SetStatus("未找到旧版配置文件（无需迁移）。", MessageType.Info);
                return;
            }
            if (string.Equals(Path.GetFullPath(legacyPath), Path.GetFullPath(targetPath), StringComparison.OrdinalIgnoreCase))
            {
                SetStatus("当前配置路径就是旧版路径；请先把配置路径改到仓库外再迁移。", MessageType.Warning);
                return;
            }

            LLMConfig legacy = LLMConfig.LoadFromFile(legacyPath);
            if (!legacy.IsValid)
            {
                SetStatus($"旧版配置无法迁移：{legacy.ValidationError}", MessageType.Error);
                return;
            }

            bool confirmed = EditorUtility.DisplayDialog(
                "迁移旧版配置",
                $"将把旧版配置保存到仓库外：\n{targetPath}\n并删除项目目录内的旧文件：\n{legacyPath}\n是否继续？",
                "迁移",
                "取消");
            if (!confirmed)
            {
                return;
            }

            try
            {
                string savedPath = LLMConfig.SaveToFile(targetPath, legacy.BaseUrl, legacy.Model, legacy.ApiKey);
                LLMConfig.DeleteLocalConfig(legacyPath);
                LLMConfig.ClearSessionApiKey();
                _apiKeyInput = string.Empty;
                ReloadFields();
                SetStatus($"已迁移到仓库外：{savedPath}\n旧文件已删除。", MessageType.Info);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException)
            {
                SetStatus($"迁移失败：{ex.Message}", MessageType.Error);
            }
        }

        private void SetStatus(string message, MessageType type)
        {
            _statusMessage = message ?? string.Empty;
            _statusType = type;
            Repaint();
        }
    }
}
