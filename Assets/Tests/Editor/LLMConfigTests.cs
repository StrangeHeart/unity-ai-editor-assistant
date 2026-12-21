using System;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityAiAssistant.Editor.Core;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>W2-02：本地配置读取与校验（不读取真实 Key，测试用临时文件）。</summary>
    public class LLMConfigTests
    {
        [Test]
        public void LoadFromFile_MissingFile_ReturnsConfigError()
        {
            string missingPath = Path.Combine(Path.GetTempPath(), $"llm-config-missing-{Guid.NewGuid():N}.json");

            LLMConfig config = LLMConfig.LoadFromFile(missingPath);

            Assert.IsFalse(config.IsValid);
            StringAssert.Contains("缺少本地配置文件", config.ValidationError);
        }

        [Test]
        public void LoadFromFile_ValidFile_ReadsValuesAndBuildsUrl()
        {
            string path = Path.Combine(Path.GetTempPath(), $"llm-config-test-{Guid.NewGuid():N}.json");
            try
            {
                File.WriteAllText(
                    path,
                    "{\"provider\":\"deepseek\",\"baseUrl\":\"https://api.example.com/\",\"model\":\"test-model\",\"apiKey\":\"test-key\"}",
                    Encoding.UTF8);

                LLMConfig config = LLMConfig.LoadFromFile(path);

                Assert.IsTrue(config.IsValid, config.ValidationError);
                Assert.AreEqual("deepseek", config.Provider);
                Assert.AreEqual("test-model", config.Model);
                Assert.AreEqual("test-key", config.ApiKey);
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
        public void LoadFromFile_EmptyApiKey_ReturnsConfigError()
        {
            string path = Path.Combine(Path.GetTempPath(), $"llm-config-empty-{Guid.NewGuid():N}.json");
            try
            {
                File.WriteAllText(path, "{\"provider\":\"deepseek\",\"baseUrl\":\"https://api.deepseek.com\",\"model\":\"deepseek-chat\",\"apiKey\":\"\"}", Encoding.UTF8);

                LLMConfig config = LLMConfig.LoadFromFile(path);

                Assert.IsFalse(config.IsValid);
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
    }
}
