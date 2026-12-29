using System;
using System.IO;
using System.Text;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W4-05：审查报告落盘（整个功能里唯一写文件的地方）。
    ///
    /// 约定（对齐任务要求「先用 File.WriteAllText 写到项目根目录，文件名带时间戳」）：
    /// - 每次导出写两份内容相同的 UTF-8（无 BOM）Markdown：
    ///   1. `{项目根目录}/review-report-yyyyMMdd-HHmmss.md`（带时间戳，保留历史、便于追溯）；
    ///   2. `{项目根目录}/review-report.md`（固定文件名，永远是最新一份，方便验收 / 引用）；
    /// - 失败不抛异常：返回 false 并给出中文原因（根目录为空 / 报告为空 / 写入失败），由窗口提示 + Warning 日志；
    /// - 只依赖 System.IO，不依赖 Unity API，EditMode 测试可传临时目录直接验证落盘结果；
    /// - 路径由调用方传入（窗口传项目根目录 `Application.dataPath` 的上一级），便于测试与复用。
    /// 注意：项目根目录下的 `review-report*.md` 已加入 `.gitignore`（属于导出产物，不进版本库）。
    /// </summary>
    public static class ReviewReportWriter
    {
        /// <summary>
        /// 把报告写入项目根目录（带时间戳的副本 + 固定名 `review-report.md` 最新副本）。
        /// 成功返回 true 并输出两份文件的完整路径；失败返回 false，error 为中文原因。
        /// </summary>
        public static bool TryExport(
            string projectRoot,
            string reportMarkdown,
            DateTime timestamp,
            out string timestampedPath,
            out string latestPath,
            out string error)
        {
            timestampedPath = string.Empty;
            latestPath = string.Empty;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(projectRoot))
            {
                error = "项目根目录为空";
                return false;
            }

            if (string.IsNullOrEmpty(reportMarkdown))
            {
                error = "没有可导出的审查报告内容";
                return false;
            }

            try
            {
                string fullRoot = Path.GetFullPath(projectRoot);
                string stampedPath = Path.Combine(fullRoot, ReviewReportBuilder.BuildTimestampedFileName(timestamp));
                string latestFilePath = Path.Combine(fullRoot, ReviewReportBuilder.LatestFileName);
                UTF8Encoding utf8NoBom = new UTF8Encoding(false);
                File.WriteAllText(stampedPath, reportMarkdown, utf8NoBom);
                File.WriteAllText(latestFilePath, reportMarkdown, utf8NoBom);
                timestampedPath = stampedPath;
                latestPath = latestFilePath;
                return true;
            }
            catch (Exception ex)
            {
                error = $"写入报告文件失败：{ex.Message}";
                return false;
            }
        }
    }
}
