using System;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityAiAssistant.Editor.Core;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>
    /// W6-02：请求用量日志落盘（RequestUsageWriter.TryAppend）测试——用临时目录模拟 `{项目根}/Assets`，
    /// 验证日志路径推导、自动建 Logs 目录、追加写、UTF-8 无 BOM、失败不抛异常，以及日志里不出现密钥字段。
    /// </summary>
    public class RequestUsageWriterTests
    {
        private static readonly DateTime FixedTime = new DateTime(2027, 1, 1, 17, 30, 0);

        private string _tempRoot;

        [SetUp]
        public void SetUp()
        {
            _tempRoot = Path.GetFullPath(
                Path.Combine(Path.GetTempPath(), "UnityAiAssistantTests", "usage-" + Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(Path.Combine(_tempRoot, "Assets"));
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                if (!string.IsNullOrEmpty(_tempRoot) && Directory.Exists(_tempRoot))
                {
                    Directory.Delete(_tempRoot, true);
                }
            }
            catch (Exception)
            {
                // 临时目录清理失败不影响测试结论。
            }
        }

        private string DataPath
        {
            get { return Path.Combine(_tempRoot, "Assets"); }
        }

        private static RequestUsageRecord CreateRecord(UsageScenario scenario = UsageScenario.Chat, string model = "deepseek-chat")
        {
            LLMResult result = LLMResult.Success("回复", 1200, 300, 1500, "{}").WithDuration(1234);
            return RequestUsageRecord.Create(scenario, model, result, "req", "resp", FixedTime);
        }

        [Test]
        public void ResolveLogPath_DataPath_MapsToProjectLogsDirectory()
        {
            string expected = Path.Combine(_tempRoot, "Logs", "ai-assistant-requests.jsonl");

            Assert.AreEqual(expected, RequestUsageWriter.ResolveLogPath(DataPath));
        }

        [Test]
        public void ResolveLogPath_Empty_ReturnsEmpty()
        {
            Assert.AreEqual(string.Empty, RequestUsageWriter.ResolveLogPath(null));
            Assert.AreEqual(string.Empty, RequestUsageWriter.ResolveLogPath("  "));
        }

        [Test]
        public void TryAppend_CreatesDirectoryAndWritesSingleJsonLine()
        {
            RequestUsageRecord record = CreateRecord();

            string logPath;
            string error;
            bool ok = RequestUsageWriter.TryAppend(DataPath, record, out logPath, out error);

            Assert.IsTrue(ok, error);
            Assert.AreEqual(string.Empty, error);
            Assert.AreEqual(RequestUsageWriter.ResolveLogPath(DataPath), logPath);
            Assert.IsTrue(File.Exists(logPath));

            string content = File.ReadAllText(logPath, Encoding.UTF8);
            Assert.AreEqual(RequestUsageLog.BuildJsonLine(record) + "\n", content);
        }

        [Test]
        public void TryAppend_Twice_AppendsTwoLinesInOrder()
        {
            RequestUsageRecord first = RequestUsageRecord.Create(
                UsageScenario.Chat, "deepseek-chat", LLMResult.Success("a", 10, 5, 15, "{}").WithDuration(100), "req", "a", FixedTime);
            RequestUsageRecord second = RequestUsageRecord.Create(
                UsageScenario.Review, "deepseek-chat", LLMResult.Success("b", 20, 8, 28, "{}").WithDuration(200), "req", "b", FixedTime.AddMinutes(1));

            string logPath;
            string error;
            Assert.IsTrue(RequestUsageWriter.TryAppend(DataPath, first, out logPath, out error), error);
            Assert.IsTrue(RequestUsageWriter.TryAppend(DataPath, second, out logPath, out error), error);

            string[] lines = File.ReadAllLines(logPath, Encoding.UTF8);
            Assert.AreEqual(2, lines.Length);
            Assert.AreEqual(RequestUsageLog.BuildJsonLine(first), lines[0]);
            Assert.AreEqual(RequestUsageLog.BuildJsonLine(second), lines[1]);
            StringAssert.Contains("\"scenario\":\"对话\"", lines[0]);
            StringAssert.Contains("\"scenario\":\"审查\"", lines[1]);
        }

        [Test]
        public void TryAppend_WritesUtf8WithoutBom()
        {
            string logPath;
            string error;
            Assert.IsTrue(RequestUsageWriter.TryAppend(DataPath, CreateRecord(), out logPath, out error), error);

            byte[] bytes = File.ReadAllBytes(logPath);
            Assert.IsTrue(bytes.Length > 3);
            Assert.IsFalse(bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        }

        [Test]
        public void TryAppend_LogFileContainsNoSecretFields()
        {
            string logPath;
            string error;
            Assert.IsTrue(RequestUsageWriter.TryAppend(DataPath, CreateRecord(), out logPath, out error), error);

            string content = File.ReadAllText(logPath, Encoding.UTF8);
            Assert.IsFalse(content.IndexOf("sk-", StringComparison.OrdinalIgnoreCase) >= 0);
            Assert.IsFalse(content.IndexOf("Bearer", StringComparison.OrdinalIgnoreCase) >= 0);
            Assert.IsFalse(content.IndexOf("Authorization", StringComparison.OrdinalIgnoreCase) >= 0);
            Assert.IsFalse(content.IndexOf("apiKey", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        [Test]
        public void TryAppend_NullRecord_ReturnsFalseWithChineseError()
        {
            string logPath;
            string error;
            bool ok = RequestUsageWriter.TryAppend(DataPath, null, out logPath, out error);

            Assert.IsFalse(ok);
            Assert.AreEqual("没有可记录的请求用量", error);
        }

        [Test]
        public void TryAppend_EmptyDataPath_ReturnsFalseWithChineseError()
        {
            string logPath;
            string error;
            bool ok = RequestUsageWriter.TryAppend(string.Empty, CreateRecord(), out logPath, out error);

            Assert.IsFalse(ok);
            Assert.AreEqual(string.Empty, logPath);
            Assert.AreEqual("项目路径为空，无法定位请求日志", error);
        }

        [Test]
        public void TryAppend_WhenLogsPathIsBlocked_ReturnsFalseInsteadOfThrowing()
        {
            // 在项目根放一个名为 Logs 的普通文件，让创建 Logs 目录失败——应返回 false + 中文原因，不抛异常。
            File.WriteAllText(Path.Combine(_tempRoot, "Logs"), "blocked");

            string logPath;
            string error;
            bool ok = RequestUsageWriter.TryAppend(DataPath, CreateRecord(), out logPath, out error);

            Assert.IsFalse(ok);
            StringAssert.StartsWith("写入请求日志失败：", error);
        }
    }
}
