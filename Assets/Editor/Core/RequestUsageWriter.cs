using System;
using System.IO;
using System.Text;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W6-02：请求用量日志落盘（整个用量统计功能里唯一写文件的地方）。
    ///
    /// 约定：
    /// - 位置：`{项目根目录}/Logs/ai-assistant-requests.jsonl`——`Logs/` 是 Unity 本机缓存目录，已在 `.gitignore` 忽略，
    ///   不会把本机请求记录提交进仓库；
    /// - 追加写：每次请求追加一行 JSON（UTF-8 无 BOM，行尾 `\n`）；目录或文件不存在时自动创建；
    /// - 失败不抛异常：返回 false 并给出中文原因（路径为空 / 写入失败），由窗口用 Warning 打印——日志写不进去不影响请求结果；
    /// - 只写 <see cref="RequestUsageLog.BuildJsonLine"/> 生成的统计字段，**不读取、不写入任何 API Key / 请求头**；
    /// - 只依赖 System.IO，不依赖 Unity API，EditMode 测试可传临时目录直接验证落盘与追加。
    /// </summary>
    public static class RequestUsageWriter
    {
        /// <summary>请求日志所在目录名（项目根目录下）。</summary>
        public const string LogFolderName = "Logs";

        /// <summary>请求日志文件名（JSON Lines：每行一条请求用量记录）。</summary>
        public const string LogFileName = "ai-assistant-requests.jsonl";

        /// <summary>相对项目根目录的日志路径（写进 Console 日志与窗口提示，方便验收时找文件）。</summary>
        public const string LogRelativePath = LogFolderName + "/" + LogFileName;

        /// <summary>窗口底部展示的日志说明（强调日志不含密钥）。</summary>
        public const string HintText = "请求明细追加到 Logs/ai-assistant-requests.jsonl（不记录 API Key / 请求头）。";

        /// <summary>
        /// 由 Unity 的 `Application.dataPath` 推出请求日志路径：`{dataPath}/../Logs/ai-assistant-requests.jsonl`（规范化后的绝对路径）。
        /// dataPath 为空时返回空字符串。
        /// </summary>
        public static string ResolveLogPath(string dataPath)
        {
            if (string.IsNullOrWhiteSpace(dataPath))
            {
                return string.Empty;
            }

            try
            {
                string projectRoot = Path.GetFullPath(Path.Combine(dataPath, ".."));
                return Path.Combine(projectRoot, LogFolderName, LogFileName);
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        /// <summary>
        /// 追加一条请求用量记录到日志文件。成功返回 true 并输出日志完整路径；失败返回 false，error 为中文原因。
        /// </summary>
        public static bool TryAppend(string dataPath, RequestUsageRecord record, out string logPath, out string error)
        {
            logPath = ResolveLogPath(dataPath);
            error = string.Empty;

            if (record == null)
            {
                error = "没有可记录的请求用量";
                return false;
            }

            if (string.IsNullOrEmpty(logPath))
            {
                error = "项目路径为空，无法定位请求日志";
                return false;
            }

            try
            {
                string directory = Path.GetDirectoryName(logPath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                string line = RequestUsageLog.BuildJsonLine(record) + "\n";
                File.AppendAllText(logPath, line, new UTF8Encoding(false));
                return true;
            }
            catch (Exception ex)
            {
                error = $"写入请求日志失败：{ex.Message}";
                return false;
            }
        }
    }
}
