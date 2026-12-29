using System;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityAiAssistant.Editor.Core;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>
    /// W4-05：审查报告落盘（ReviewReportWriter.TryExport）测试——写到临时目录，验证带时间戳文件与
    /// 固定名 review-report.md 的内容、无 BOM、覆盖行为，以及空报告 / 空根目录 / 不存在的目录的失败分支。
    /// </summary>
    public class ReviewReportWriterTests
    {
        private static readonly DateTime FixedTime = new DateTime(2026, 12, 29, 17, 45, 30);

        private static string CreateTempRoot()
        {
            string root = Path.GetFullPath(
                Path.Combine(Path.GetTempPath(), "UnityAiAssistantTests", Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(root);
            return root;
        }

        private static void DeleteTempRoot(string root)
        {
            try
            {
                if (!string.IsNullOrEmpty(root) && Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
            catch (Exception)
            {
                // 清理临时目录失败不影响测试结论。
            }
        }

        [Test]
        public void TryExport_WritesTimestampedAndLatestFiles()
        {
            string root = CreateTempRoot();
            try
            {
                string report = "# 代码审查报告：Demo.cs\n\n- 审查结果：共 1 条问题（高 1 / 中 0 / 低 0）\n";

                bool exported = ReviewReportWriter.TryExport(root, report, FixedTime, out string stamped, out string latest, out string error);

                Assert.IsTrue(exported, error);
                Assert.AreEqual(string.Empty, error);
                Assert.AreEqual(Path.Combine(root, "review-report-20261229-174530.md"), stamped);
                Assert.AreEqual(Path.Combine(root, "review-report.md"), latest);
                Assert.IsTrue(File.Exists(stamped));
                Assert.IsTrue(File.Exists(latest));
                Assert.AreEqual(report, File.ReadAllText(stamped, Encoding.UTF8));
                Assert.AreEqual(report, File.ReadAllText(latest, Encoding.UTF8));

                byte[] bytes = File.ReadAllBytes(stamped);
                bool hasBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
                Assert.IsFalse(hasBom, "报告应为 UTF-8 无 BOM，避免部分 Markdown 工具把 BOM 当正文。");
            }
            finally
            {
                DeleteTempRoot(root);
            }
        }

        [Test]
        public void TryExport_SecondExportOverwritesLatestAndKeepsEarlierTimestamped()
        {
            string root = CreateTempRoot();
            try
            {
                DateTime second = new DateTime(2026, 12, 29, 18, 5, 6);
                bool firstOk = ReviewReportWriter.TryExport(root, "first report\n", FixedTime, out string firstStamped, out _, out _);
                bool secondOk = ReviewReportWriter.TryExport(root, "second report\n", second, out string secondStamped, out string latest, out _);

                Assert.IsTrue(firstOk);
                Assert.IsTrue(secondOk);
                Assert.AreNotEqual(firstStamped, secondStamped);
                Assert.AreEqual("first report\n", File.ReadAllText(firstStamped, Encoding.UTF8));
                Assert.AreEqual("second report\n", File.ReadAllText(secondStamped, Encoding.UTF8));
                Assert.AreEqual("second report\n", File.ReadAllText(latest, Encoding.UTF8));
            }
            finally
            {
                DeleteTempRoot(root);
            }
        }

        [Test]
        public void TryExport_EmptyReport_ReturnsFalseWithError()
        {
            string root = CreateTempRoot();
            try
            {
                bool exported = ReviewReportWriter.TryExport(root, string.Empty, FixedTime, out string stamped, out string latest, out string error);

                Assert.IsFalse(exported);
                Assert.AreEqual("没有可导出的审查报告内容", error);
                Assert.AreEqual(string.Empty, stamped);
                Assert.AreEqual(string.Empty, latest);
                Assert.IsFalse(File.Exists(Path.Combine(root, "review-report.md")));
                Assert.AreEqual(0, Directory.GetFiles(root).Length);
            }
            finally
            {
                DeleteTempRoot(root);
            }
        }

        [Test]
        public void TryExport_BlankRoot_ReturnsFalseWithError()
        {
            bool exported = ReviewReportWriter.TryExport("   ", "report\n", FixedTime, out string stamped, out string latest, out string error);

            Assert.IsFalse(exported);
            Assert.AreEqual("项目根目录为空", error);
            Assert.AreEqual(string.Empty, stamped);
            Assert.AreEqual(string.Empty, latest);
        }

        [Test]
        public void TryExport_NonExistentDirectory_ReturnsFalseWithWriteError()
        {
            string missingRoot = Path.Combine(Path.GetTempPath(), "UnityAiAssistantTests", "missing-" + Guid.NewGuid().ToString("N"));

            bool exported = ReviewReportWriter.TryExport(missingRoot, "report\n", FixedTime, out string stamped, out string latest, out string error);

            Assert.IsFalse(exported);
            StringAssert.StartsWith("写入报告文件失败：", error);
            Assert.AreEqual(string.Empty, stamped);
            Assert.AreEqual(string.Empty, latest);
        }
    }
}
