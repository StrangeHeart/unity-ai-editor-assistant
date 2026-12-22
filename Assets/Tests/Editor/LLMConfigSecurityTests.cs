using System;
using System.IO;
using NUnit.Framework;
using UnityAiAssistant.Editor.Core;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>W2-04：API Key 安全存储（环境变量 / 会话临时 / 仓库外本地配置 / 掩码 / 路径偏好）。</summary>
    public class LLMConfigSecurityTests
    {
        [TearDown]
        public void TearDown()
        {
            LLMConfig.ClearSessionApiKey();
        }

        [Test]
        public void LoadFrom_EnvKeyWithoutFile_IsValidAndUsesEnv()
        {
            string missing = TempPath();

            LLMConfig config = LLMConfig.LoadFrom(missing, "env-test-key", null, missing);

            Assert.IsTrue(config.IsValid, config.ValidationError);
            Assert.AreEqual("env-test-key", config.ApiKey);
            Assert.AreEqual(LLMConfig.KeySource.EnvironmentVariable, config.ApiKeySource);
            Assert.AreEqual(LLMConfig.DefaultBaseUrl, config.BaseUrl);
            Assert.AreEqual(LLMConfig.DefaultModel, config.Model);
        }

        [Test]
        public void LoadFrom_EnvTakesPrecedenceOverSessionAndFile()
        {
            string path = WriteTempConfig("file-test-key");
            try
            {
                LLMConfig config = LLMConfig.LoadFrom(path, "env-test-key", "session-test-key", path);

                Assert.AreEqual("env-test-key", config.ApiKey);
                Assert.AreEqual(LLMConfig.KeySource.EnvironmentVariable, config.ApiKeySource);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void LoadFrom_SessionTakesPrecedenceOverFile()
        {
            string path = WriteTempConfig("file-test-key");
            try
            {
                LLMConfig config = LLMConfig.LoadFrom(path, null, "session-test-key", path);

                Assert.AreEqual("session-test-key", config.ApiKey);
                Assert.AreEqual(LLMConfig.KeySource.SessionOverride, config.ApiKeySource);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void LoadFrom_FileKey_WhenNoOverrides()
        {
            string path = WriteTempConfig("file-test-key");
            try
            {
                LLMConfig config = LLMConfig.LoadFrom(path, null, null, path);

                Assert.IsTrue(config.IsValid, config.ValidationError);
                Assert.AreEqual("file-test-key", config.ApiKey);
                Assert.AreEqual(LLMConfig.KeySource.LocalFile, config.ApiKeySource);
                Assert.AreEqual(path, config.SourcePath);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void LoadFrom_MissingFileAndNoKey_ReportsNotConfigured()
        {
            string missing = TempPath();

            LLMConfig config = LLMConfig.LoadFrom(missing, null, null, missing);

            Assert.IsFalse(config.IsValid);
            StringAssert.Contains("未配置 API Key", config.ValidationError);
            StringAssert.Contains("缺少本地配置文件", config.ValidationError);
            StringAssert.Contains(LLMConfig.EnvVarName, config.ValidationError);
        }

        [Test]
        public void LoadFrom_EmptyFileKeyAndNoOverrides_ReportsNotConfigured()
        {
            string path = TempPath();
            try
            {
                File.WriteAllText(path, "{\"baseUrl\":\"https://api.example.com\",\"model\":\"test-model\",\"apiKey\":\"\"}");

                LLMConfig config = LLMConfig.LoadFrom(path, null, null, path);

                Assert.IsFalse(config.IsValid);
                StringAssert.Contains("未配置 API Key", config.ValidationError);
                StringAssert.Contains("apiKey 为空", config.ValidationError);
            }
            finally
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }

        [Test]
        public void SaveToFile_ThenLoadFromFile_RoundTrips()
        {
            string path = TempPath();
            try
            {
                string saved = LLMConfig.SaveToFile(path, "https://api.example.com/", "test-model", "test-key-1234");

                Assert.AreEqual(path, saved);
                Assert.IsTrue(File.Exists(path));

                LLMConfig config = LLMConfig.LoadFromFile(path);
                Assert.IsTrue(config.IsValid, config.ValidationError);
                Assert.AreEqual("https://api.example.com/", config.BaseUrl);
                Assert.AreEqual("test-model", config.Model);
                Assert.AreEqual("test-key-1234", config.ApiKey);
                Assert.AreEqual("https://api.example.com/chat/completions", config.ChatCompletionsUrl);
            }
            finally
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }

        [Test]
        public void SaveToFile_RejectsInvalidArguments()
        {
            string path = TempPath();

            Assert.Throws<ArgumentException>(() => LLMConfig.SaveToFile(path, string.Empty, "test-model", "test-key"));
            Assert.Throws<ArgumentException>(() => LLMConfig.SaveToFile(path, "not a url", "test-model", "test-key"));
            Assert.Throws<ArgumentException>(() => LLMConfig.SaveToFile(path, "https://api.example.com", string.Empty, "test-key"));
            Assert.Throws<ArgumentException>(() => LLMConfig.SaveToFile(path, "https://api.example.com", "test-model", string.Empty));
            Assert.IsFalse(File.Exists(path));
        }

        [Test]
        public void LoadFrom_NonHttpBaseUrl_IsRejected()
        {
            string path = TempPath();
            try
            {
                File.WriteAllText(
                    path,
                    "{\"provider\":\"deepseek\",\"baseUrl\":\"ftp://api.example.com\",\"model\":\"test-model\",\"apiKey\":\"test-key\"}");

                LLMConfig config = LLMConfig.LoadFromFile(path);

                Assert.IsFalse(config.IsValid);
                StringAssert.Contains("http/https", config.ValidationError);
            }
            finally
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }

        [Test]
        public void SaveToFile_NonHttpBaseUrl_Throws()
        {
            string path = TempPath();

            Assert.Throws<ArgumentException>(() => LLMConfig.SaveToFile(path, "ftp://api.example.com", "test-model", "test-key"));
            Assert.Throws<ArgumentException>(() => LLMConfig.SaveToFile(path, "file:///C:/temp", "test-model", "test-key"));
            Assert.IsFalse(File.Exists(path));
        }

        [Test]
        public void MaskApiKey_NeverRevealsFullKey()
        {
            string masked = LLMConfig.MaskApiKey("secret-key-abcdef1234");

            Assert.AreNotEqual("secret-key-abcdef1234", masked);
            Assert.IsFalse(masked.Contains("secret"));
            StringAssert.Contains("1234", masked);
            Assert.AreEqual("未配置", LLMConfig.MaskApiKey(string.Empty));
            Assert.AreEqual("****", LLMConfig.MaskApiKey("abcd"));
        }

        [Test]
        public void SessionKey_SetAndClear()
        {
            LLMConfig.SetSessionApiKey("  session-key  ");
            Assert.AreEqual("session-key", LLMConfig.SessionApiKey);

            LLMConfig.ClearSessionApiKey();
            Assert.AreEqual(string.Empty, LLMConfig.SessionApiKey);
        }

        [Test]
        public void ConfiguredPath_UsesEditorPrefsOverrideAndCanReset()
        {
            string old = UnityEditor.EditorPrefs.GetString(LLMConfig.ConfigPathPrefKey, string.Empty);
            string custom = Path.Combine(Path.GetTempPath(), "custom-ai-assistant.json");
            try
            {
                LLMConfig.SetConfiguredConfigPath(custom);
                Assert.AreEqual(custom, LLMConfig.GetConfiguredConfigPath());

                LLMConfig.SetConfiguredConfigPath(string.Empty);
                Assert.AreEqual(LLMConfig.GetDefaultConfigPath(), LLMConfig.GetConfiguredConfigPath());
            }
            finally
            {
                LLMConfig.SetConfiguredConfigPath(old);
            }
        }

        [Test]
        public void DefaultConfigPath_IsOutsideProjectDirectory()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (string.IsNullOrEmpty(appData))
            {
                Assert.Ignore("当前环境没有 APPDATA，跳过仓库外路径断言。");
            }

            string projectRoot = LLMConfig.GetProjectRoot();
            string defaultPath = LLMConfig.GetDefaultConfigPath();

            Assert.IsFalse(
                defaultPath.StartsWith(projectRoot, StringComparison.OrdinalIgnoreCase),
                $"默认配置路径应在仓库外，实际为：{defaultPath}");
            StringAssert.StartsWith(appData, defaultPath);
        }

        private static string TempPath()
        {
            return Path.Combine(Path.GetTempPath(), $"llm-security-test-{Guid.NewGuid():N}.json");
        }

        private static string WriteTempConfig(string apiKey)
        {
            string path = TempPath();
            File.WriteAllText(
                path,
                "{\"provider\":\"deepseek\",\"baseUrl\":\"https://api.example.com\",\"model\":\"test-model\",\"apiKey\":\"" + apiKey + "\"}");
            return path;
        }
    }
}
