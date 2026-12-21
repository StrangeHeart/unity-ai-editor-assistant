using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// LLM 连接配置。
    /// 默认从仓库外的本地文件读取：&lt;项目根&gt;/UserSettings/ai-assistant.local.json（已被 .gitignore 忽略，不会入库）。
    /// 文件结构：{ "provider": "deepseek", "baseUrl": "https://api.deepseek.com", "model": "deepseek-chat", "apiKey": "sk-..." }。
    /// 安全约定：本类及调用方不打印、不记录 ApiKey；缺失或为空时给出可读的 ValidationError。
    /// W2-04 会在此基础上扩展环境变量 / 设置页与更严格的 Key 校验。
    /// </summary>
    public sealed class LLMConfig
    {
        public const string DefaultProvider = "deepseek";
        public const string DefaultBaseUrl = "https://api.deepseek.com";
        public const string DefaultModel = "deepseek-chat";
        private const string LocalConfigRelativePath = "UserSettings/ai-assistant.local.json";

        public string Provider { get; private set; }
        public string BaseUrl { get; private set; }
        public string Model { get; private set; }
        public string ApiKey { get; private set; }

        /// <summary>配置无效时的中文原因；有效时为 null。</summary>
        public string ValidationError { get; private set; }

        public bool IsValid => string.IsNullOrEmpty(ValidationError);

        /// <summary>chat/completions 完整地址（去掉 baseUrl 末尾多余的斜杠）。</summary>
        public string ChatCompletionsUrl => $"{BaseUrl.TrimEnd('/')}/chat/completions";

        private LLMConfig()
        {
        }

        /// <summary>读取默认位置的本地配置（项目根下 UserSettings/ai-assistant.local.json）。</summary>
        public static LLMConfig Load()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string configPath = Path.Combine(projectRoot, LocalConfigRelativePath);
            return LoadFromFile(configPath);
        }

        /// <summary>从指定路径读取配置（便于测试与后续扩展）。</summary>
        public static LLMConfig LoadFromFile(string configPath)
        {
            LLMConfig config = new LLMConfig
            {
                Provider = DefaultProvider,
                BaseUrl = DefaultBaseUrl,
                Model = DefaultModel,
                ApiKey = string.Empty,
                ValidationError = null
            };

            if (string.IsNullOrWhiteSpace(configPath) || !File.Exists(configPath))
            {
                config.ValidationError = $"缺少本地配置文件：{configPath}";
                return config;
            }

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

            config.ApiKey = local.apiKey != null ? local.apiKey.Trim() : string.Empty;

            if (config.ApiKey.Length == 0)
            {
                config.ValidationError = $"apiKey 为空：请在 {configPath} 填入你的 Key（该文件被 .gitignore 忽略，不会入库）。";
            }
            else if (!Uri.TryCreate(config.ChatCompletionsUrl, UriKind.Absolute, out _))
            {
                config.ValidationError = $"baseUrl 不是合法的绝对地址：{config.BaseUrl}";
            }

            return config;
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
