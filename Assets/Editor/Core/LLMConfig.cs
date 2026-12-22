using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// LLM 连接配置（W2-02 建立，W2-04 加固）。
    ///
    /// Key 的来源与优先级（高 → 低）：
    /// 1. 环境变量 DEEPSEEK_API_KEY；
    /// 2. 设置页「临时使用」的会话内 Key（只存内存，不写磁盘，脚本重编译后失效）；
    /// 3. 仓库外的本地配置文件：默认 %APPDATA%\UnityAiAssistant\ai-assistant.json（路径存 EditorPrefs，可在设置页修改）；
    ///    为兼容 W1-05 的旧位置，还会回退读取项目内 UserSettings/ai-assistant.local.json（已被 .gitignore 忽略）。
    ///
    /// 安全约定：
    /// - 代码里不出现真实 Key，日志不打印 Key；
    /// - 本地配置默认在仓库外，不会被 git 跟踪；旧位置 UserSettings/ 也被 .gitignore 忽略；
    /// - 未配置 Key 时给出含「未配置 API Key」的可读提示。
    /// </summary>
    public sealed class LLMConfig
    {
        public const string DefaultProvider = "deepseek";
        public const string DefaultBaseUrl = "https://api.deepseek.com";
        public const string DefaultModel = "deepseek-chat";
        public const string EnvVarName = "DEEPSEEK_API_KEY";
        public const string ConfigPathPrefKey = "UnityAiAssistant.ConfigPath";
        public const string DefaultConfigFolderName = "UnityAiAssistant";
        public const string DefaultConfigFileName = "ai-assistant.json";
        private const string LegacyLocalConfigRelativePath = "UserSettings/ai-assistant.local.json";

        /// <summary>ApiKey 的来源。</summary>
        public enum KeySource
        {
            None = 0,
            EnvironmentVariable,
            SessionOverride,
            LocalFile
        }

        public string Provider { get; private set; }
        public string BaseUrl { get; private set; }
        public string Model { get; private set; }
        public string ApiKey { get; private set; }

        /// <summary>当前 ApiKey 的来源（环境变量 / 会话临时 / 本地文件 / 未配置）。</summary>
        public KeySource ApiKeySource { get; private set; }

        /// <summary>实际读取的本地配置文件路径；未读文件时为空。</summary>
        public string SourcePath { get; private set; }

        /// <summary>配置无效时的中文原因；有效时为 null。</summary>
        public string ValidationError { get; private set; }

        public bool IsValid => string.IsNullOrEmpty(ValidationError);

        /// <summary>chat/completions 完整地址（去掉 baseUrl 末尾多余的斜杠）。</summary>
        public string ChatCompletionsUrl => $"{BaseUrl.TrimEnd('/')}/chat/completions";

        // ---------- 会话内临时 Key（仅内存，不写磁盘） ----------

        private static string _sessionApiKey = string.Empty;

        /// <summary>设置页「临时使用」写入的会话内 Key；重编译脚本后自动清空。</summary>
        public static string SessionApiKey => _sessionApiKey;

        /// <summary>设置会话内临时 Key（空字符串等价于清除）。</summary>
        public static void SetSessionApiKey(string apiKey)
        {
            _sessionApiKey = string.IsNullOrWhiteSpace(apiKey) ? string.Empty : apiKey.Trim();
        }

        /// <summary>清除会话内临时 Key。</summary>
        public static void ClearSessionApiKey()
        {
            _sessionApiKey = string.Empty;
        }

        private LLMConfig()
        {
        }

        /// <summary>项目根目录（Assets 的上一级）。</summary>
        public static string GetProjectRoot()
        {
            return Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        }

        /// <summary>默认的仓库外配置路径：%APPDATA%\UnityAiAssistant\ai-assistant.json。</summary>
        public static string GetDefaultConfigPath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (string.IsNullOrWhiteSpace(appData))
            {
                // 极端情况下（无 APPDATA）退回项目内 UserSettings，但该目录同样被 .gitignore 忽略。
                return Path.Combine(GetProjectRoot(), "UserSettings", DefaultConfigFileName);
            }
            return Path.Combine(appData, DefaultConfigFolderName, DefaultConfigFileName);
        }

        /// <summary>旧版（W1-05）配置路径：&lt;项目根&gt;/UserSettings/ai-assistant.local.json（已被 .gitignore 忽略）。</summary>
        public static string GetLegacyConfigPath()
        {
            return Path.Combine(GetProjectRoot(), LegacyLocalConfigRelativePath);
        }

        /// <summary>当前生效的配置路径：EditorPrefs 中的自定义路径，否则默认仓库外路径。</summary>
        public static string GetConfiguredConfigPath()
        {
            string overridePath = EditorPrefs.GetString(ConfigPathPrefKey, string.Empty);
            return string.IsNullOrWhiteSpace(overridePath) ? GetDefaultConfigPath() : overridePath.Trim();
        }

        /// <summary>把自定义配置路径写入 EditorPrefs；传空则恢复默认路径。</summary>
        public static void SetConfiguredConfigPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                EditorPrefs.DeleteKey(ConfigPathPrefKey);
            }
            else
            {
                EditorPrefs.SetString(ConfigPathPrefKey, path.Trim());
            }
        }

        /// <summary>
        /// 读取当前生效配置：优先仓库外配置文件，不存在时回退旧版 UserSettings 文件；
        /// 再按「环境变量 → 会话临时 Key → 文件内 Key」的优先级决定 ApiKey。
        /// </summary>
        public static LLMConfig Load()
        {
            string primaryPath = GetConfiguredConfigPath();
            string legacyPath = GetLegacyConfigPath();
            string pathToRead = File.Exists(primaryPath)
                ? primaryPath
                : (File.Exists(legacyPath) ? legacyPath : primaryPath);

            return LoadFrom(pathToRead, Environment.GetEnvironmentVariable(EnvVarName), SessionApiKey, pathToRead);
        }

        /// <summary>从指定文件读取配置（纯文件读取，不叠加环境变量 / 会话 Key；便于测试与旧接口兼容）。</summary>
        public static LLMConfig LoadFromFile(string configPath)
        {
            return LoadFrom(configPath, null, null, configPath);
        }

        /// <summary>
        /// 配置解析核心（可注入环境变量 / 会话 Key，便于测试）。
        /// 文件缺失但提供了环境变量或会话 Key 时仍可用默认 baseUrl/model；三者都没有则报「未配置 API Key」。
        /// </summary>
        internal static LLMConfig LoadFrom(string configPath, string envApiKey, string sessionApiKey, string sourcePath)
        {
            LLMConfig config = new LLMConfig
            {
                Provider = DefaultProvider,
                BaseUrl = DefaultBaseUrl,
                Model = DefaultModel,
                ApiKey = string.Empty,
                ApiKeySource = KeySource.None,
                SourcePath = sourcePath ?? string.Empty,
                ValidationError = null
            };

            bool hasEnvKey = !string.IsNullOrWhiteSpace(envApiKey);
            bool hasSessionKey = !string.IsNullOrWhiteSpace(sessionApiKey);
            bool fileExists = !string.IsNullOrWhiteSpace(configPath) && File.Exists(configPath);
            string fileApiKey = string.Empty;

            if (!fileExists)
            {
                if (!hasEnvKey && !hasSessionKey)
                {
                    config.ValidationError =
                        $"未配置 API Key：缺少本地配置文件 {configPath}。请设置环境变量 {EnvVarName}，或在 Window/AI 助手设置 中临时输入 / 保存到本地配置。";
                    return config;
                }
            }
            else
            {
                string json;
                try
                {
                    json = File.ReadAllText(configPath, Encoding.UTF8);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    config.ValidationError = $"读取本地配置失败：{ex.Message}";
                    return config;
                }

                LocalConfig local;
                try
                {
                    local = JsonUtility.FromJson<LocalConfig>(json);
                }
                catch (ArgumentException)
                {
                    config.ValidationError = $"本地配置不是合法 JSON：{configPath}";
                    return config;
                }

                if (local == null)
                {
                    config.ValidationError = $"本地配置内容为空：{configPath}";
                    return config;
                }

                if (!string.IsNullOrWhiteSpace(local.provider))
                {
                    config.Provider = local.provider.Trim();
                }

                if (!string.IsNullOrWhiteSpace(local.baseUrl))
                {
                    config.BaseUrl = local.baseUrl.Trim();
                }

                if (!string.IsNullOrWhiteSpace(local.model))
                {
                    config.Model = local.model.Trim();
                }

                fileApiKey = local.apiKey != null ? local.apiKey.Trim() : string.Empty;
            }

            // 优先级：环境变量 > 会话临时 Key > 本地文件。
            if (hasEnvKey)
            {
                config.ApiKey = envApiKey.Trim();
                config.ApiKeySource = KeySource.EnvironmentVariable;
            }
            else if (hasSessionKey)
            {
                config.ApiKey = sessionApiKey.Trim();
                config.ApiKeySource = KeySource.SessionOverride;
            }
            else if (fileApiKey.Length > 0)
            {
                config.ApiKey = fileApiKey;
                config.ApiKeySource = KeySource.LocalFile;
            }
            else
            {
                config.ApiKey = string.Empty;
                config.ApiKeySource = KeySource.None;
            }

            if (config.ApiKey.Length == 0)
            {
                string sourceHint = fileExists ? $"配置文件中的 apiKey 为空：{configPath}" : "未找到本地配置文件";
                config.ValidationError =
                    $"未配置 API Key（{sourceHint}）。请设置环境变量 {EnvVarName}，或在 Window/AI 助手设置 中临时输入 / 保存到本地配置。";
            }
            else
            {
                // 未通过校验时 ValidationError 会写入中文原因；通过则为 null。
                config.ValidationError = ValidateBaseUrl(config.BaseUrl);
            }

            return config;
        }

        /// <summary>
        /// 校验 baseUrl：必须是 http/https 的绝对地址（W2-05 审查收紧）。
        /// 之前只检查「绝对地址」，ftp://、file:// 等协议也能通过校验，直到发请求时才失败。
        /// </summary>
        internal static string ValidateBaseUrl(string baseUrl)
        {
            if (!Uri.TryCreate($"{baseUrl.TrimEnd('/')}/chat/completions", UriKind.Absolute, out Uri uri))
            {
                return $"baseUrl 不是合法的绝对地址：{baseUrl}";
            }
            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            {
                return $"baseUrl 只支持 http/https 地址：{baseUrl}";
            }
            return null;
        }

        /// <summary>保存到当前生效的配置路径（默认仓库外 %APPDATA% 路径）。</summary>
        public static string SaveToLocalConfig(string baseUrl, string model, string apiKey)
        {
            return SaveToFile(GetConfiguredConfigPath(), baseUrl, model, apiKey);
        }

        /// <summary>把配置写入指定文件（自动建目录、UTF-8 无 BOM）。</summary>
        public static string SaveToFile(string configPath, string baseUrl, string model, string apiKey)
        {
            if (string.IsNullOrWhiteSpace(configPath))
            {
                throw new ArgumentException("配置路径不能为空。", nameof(configPath));
            }
            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                throw new ArgumentException("baseUrl 不能为空。", nameof(baseUrl));
            }
            if (string.IsNullOrWhiteSpace(model))
            {
                throw new ArgumentException("model 不能为空。", nameof(model));
            }
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                throw new ArgumentException("API Key 不能为空。", nameof(apiKey));
            }

            string trimmedBaseUrl = baseUrl.Trim();
            string baseUrlError = ValidateBaseUrl(trimmedBaseUrl);
            if (baseUrlError != null)
            {
                throw new ArgumentException(baseUrlError, nameof(baseUrl));
            }

            string directory = Path.GetDirectoryName(configPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            LocalConfig local = new LocalConfig
            {
                provider = DefaultProvider,
                baseUrl = trimmedBaseUrl,
                model = model.Trim(),
                apiKey = apiKey.Trim()
            };
            File.WriteAllText(configPath, JsonUtility.ToJson(local, true), new UTF8Encoding(false));
            return configPath;
        }

        /// <summary>删除指定的本地配置文件；文件不存在返回 false。</summary>
        public static bool DeleteLocalConfig(string configPath)
        {
            if (string.IsNullOrWhiteSpace(configPath) || !File.Exists(configPath))
            {
                return false;
            }
            File.Delete(configPath);
            return true;
        }

        /// <summary>把 Key 处理成可展示的掩码（最多露后 4 位），永不返回完整 Key。</summary>
        public static string MaskApiKey(string apiKey)
        {
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                return "未配置";
            }
            string trimmed = apiKey.Trim();
            if (trimmed.Length <= 4)
            {
                return "****";
            }
            return $"****{trimmed.Substring(trimmed.Length - 4)}";
        }

        /// <summary>与本地 JSON 文件字段一一对应的 DTO（字段名必须与文件键名一致）。</summary>
        [Serializable]
        private sealed class LocalConfig
        {
            public string provider = string.Empty;
            public string baseUrl = string.Empty;
            public string model = string.Empty;
            public string apiKey = string.Empty;
        }
    }
}
