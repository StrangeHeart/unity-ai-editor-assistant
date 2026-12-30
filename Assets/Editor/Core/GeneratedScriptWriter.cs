using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W5-02：把生成的 Editor 脚本写入 `Assets/Editor/Generated/`（整个生成功能里唯一写文件的地方）。
    ///
    /// 安全护栏（对齐 W5-02 验收：越界目录被拒绝 / 写文件前必弹确认 / 同名覆盖要提示 / 禁止自动执行）：
    /// - **只允许固定目录**：savePath 必须是 `Assets/Editor/Generated/{合法标识符}.cs` 形式的相对路径——
    ///   先做字符串层校验（拒绝绝对路径 / 盘符 / 反斜杠归一后含 `..` 或 `.` 的路径段 / 子目录 / 非 `.cs` /
    ///   非法文件名），再用 `Path.GetFullPath` 做第二道校验（解析后的完整路径必须位于项目根下的
    ///   `Assets/Editor/Generated/` 目录内，防止任何拼接绕过）；
    /// - **不覆盖未确认的文件**：<see cref="TrySave(string, string, string, bool, out string, out string)"/> 的
    ///   `overwriteExisting` 默认语义是 false——目标已存在时直接失败并返回原因；只有窗口在用户确认覆盖后才传 true；
    /// - **不自动执行**：本类只写文本文件，不调用 `AssetDatabase.Refresh`（刷新与编译由窗口在保存成功后触发）、
    ///   更不会执行生成的脚本或调用其 MenuItem；确认框也由窗口用 `EditorUtility.DisplayDialog` 弹出；
    /// - **失败不抛异常**：所有失败返回 false + 中文原因（没有可保存脚本 / 路径越界 / 已存在 / 写入失败），
    ///   由窗口提示 + Warning 日志；
    /// - 只依赖 System.*，不依赖 Unity API，EditMode 测试可传临时项目根目录直接验证落盘与越界拒绝。
    /// </summary>
    public static class GeneratedScriptWriter
    {
        /// <summary>唯一允许写入的目录（相对项目根，与 <see cref="ScriptGenerationPrompt.GeneratedFolder"/> 一致）。</summary>
        public const string AllowedFolder = ScriptGenerationPrompt.GeneratedFolder;

        /// <summary>确认框标题。</summary>
        public const string ConfirmTitle = "保存生成的脚本";

        /// <summary>确认框取消按钮文案。</summary>
        public const string ConfirmCancelButton = "取消";

        /// <summary>只允许 `Assets/Editor/Generated/{标识符}.cs` 这种单层文件名，不允许子目录与奇怪字符。</summary>
        private static readonly Regex AllowedFileNameRegex = new Regex(@"^[A-Za-z_][A-Za-z0-9_]*\.cs$");

        /// <summary>
        /// 校验保存目标（只读，不创建目录、不写文件）：成功返回 true，输出解析后的完整路径与是否已存在同名文件；
        /// 失败返回 false，error 为中文原因（根目录为空 / 路径为空 / 绝对路径 / 越界目录 / 非法文件名 / 根目录无效）。
        /// 窗口在弹确认框前调用它，既决定文案（新建 / 覆盖），也保证越界路径在弹框前就被拒绝。
        /// </summary>
        public static bool InspectTarget(
            string projectRoot,
            string savePath,
            out string fullPath,
            out bool exists,
            out string error)
        {
            fullPath = string.Empty;
            exists = false;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(projectRoot))
            {
                error = "项目根目录为空，无法确定保存位置";
                return false;
            }

            if (string.IsNullOrWhiteSpace(savePath))
            {
                error = "保存路径为空，无法保存";
                return false;
            }

            // 统一分隔符后再做字符串层校验；Windows 的反斜杠 / 混写路径在这里被归一，避免绕过前缀比较。
            string normalized = savePath.Trim().Replace('\\', '/');
            if (normalized.StartsWith("/", StringComparison.Ordinal) || normalized.Contains(":"))
            {
                error = "只允许项目内的相对路径（拒绝绝对路径 / 盘符 / 盘符流）：" + savePath;
                return false;
            }

            if (!normalized.StartsWith(AllowedFolder + "/", StringComparison.Ordinal))
            {
                error = "只允许保存到 " + AllowedFolder + "/ 目录内，已拒绝：" + savePath;
                return false;
            }

            // 逐段检查：任何空段、`.`、`..` 都拒绝（即便 GetFullPath 之后可能仍落在允许目录里，也不接受绕路写法）。
            string[] segments = normalized.Split('/');
            for (int i = 0; i < segments.Length; i++)
            {
                string segment = segments[i];
                if (segment.Length == 0 || segment == "." || segment == "..")
                {
                    error = "保存路径包含非法路径段（空段 / . / ..），已拒绝：" + savePath;
                    return false;
                }
            }

            string fileName = segments[segments.Length - 1];
            if (segments.Length != AllowedFolder.Split('/').Length + 1 ||
                !AllowedFileNameRegex.IsMatch(fileName))
            {
                error = "保存路径必须形如 " + AllowedFolder + "/{合法类名}.cs（不允许子目录或非法文件名）：" + savePath;
                return false;
            }

            string fullRoot;
            string fullAllowedDir;
            string candidate;
            try
            {
                fullRoot = Path.GetFullPath(projectRoot);
                fullAllowedDir = Path.GetFullPath(Path.Combine(fullRoot, AllowedFolder.Replace('/', Path.DirectorySeparatorChar)));
                candidate = Path.GetFullPath(Path.Combine(fullRoot, normalized.Replace('/', Path.DirectorySeparatorChar)));
            }
            catch (Exception ex)
            {
                error = "保存路径无效：" + ex.Message;
                return false;
            }

            // 第二道校验：解析后的完整路径必须真正位于允许目录之下（带目录分隔符比较，防止 GeneratedX 之类的前缀混淆）。
            StringComparison comparison = Path.DirectorySeparatorChar == '\\'
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;
            string allowedPrefix = fullAllowedDir.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!candidate.StartsWith(allowedPrefix, comparison))
            {
                error = "解析后的路径越出允许目录 " + AllowedFolder + "，已拒绝：" + savePath;
                return false;
            }

            fullPath = candidate;
            exists = File.Exists(candidate);
            return true;
        }

        /// <summary>
        /// 按 <see cref="GeneratedScriptResult"/> 保存脚本：解析失败 / 无代码时直接拒绝；
        /// 其余委托 <see cref="TrySave(string, string, string, bool, out string, out string)"/>。
        /// </summary>
        public static bool TrySave(
            string projectRoot,
            GeneratedScriptResult result,
            bool overwriteExisting,
            out string fullPath,
            out string error)
        {
            fullPath = string.Empty;
            error = string.Empty;

            if (result == null)
            {
                error = "没有可保存的脚本";
                return false;
            }

            if (!result.IsSuccess)
            {
                error = "生成的脚本解析失败，无法保存：" + result.Error;
                return false;
            }

            return TrySave(projectRoot, result.SavePath, result.Code, overwriteExisting, out fullPath, out error);
        }

        /// <summary>
        /// 把脚本写入 `Assets/Editor/Generated/{类名}.cs`（UTF-8 无 BOM，末尾补一个换行）。
        /// - 路径必须通过 <see cref="InspectTarget"/> 的目录护栏，否则拒绝且不创建任何目录 / 文件；
        /// - 目标已存在且 overwriteExisting 为 false 时拒绝（窗口只有在用户确认覆盖后才传 true）；
        /// - 允许目录不存在时自动创建（`Directory.CreateDirectory`，只会在允许目录内创建）；
        /// - 成功返回 true 并输出完整路径；失败返回 false，error 为中文原因。不触发刷新、不执行脚本。
        /// </summary>
        public static bool TrySave(
            string projectRoot,
            string savePath,
            string code,
            bool overwriteExisting,
            out string fullPath,
            out string error)
        {
            fullPath = string.Empty;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(code))
            {
                error = "脚本内容为空，无法保存";
                return false;
            }

            if (!InspectTarget(projectRoot, savePath, out string candidate, out bool exists, out error))
            {
                return false;
            }

            if (exists && !overwriteExisting)
            {
                error = "目标文件已存在且未确认覆盖：" + savePath;
                return false;
            }

            try
            {
                string directory = Path.GetDirectoryName(candidate);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllText(candidate, BuildFileContent(code), new UTF8Encoding(false));
                fullPath = candidate;
                return true;
            }
            catch (Exception ex)
            {
                error = "写入脚本文件失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 文件正文：统一为 \n 换行并去掉末尾多余空行后补一个换行，保证落盘的 .cs 文件以换行结尾。
        /// </summary>
        public static string BuildFileContent(string code)
        {
            if (string.IsNullOrEmpty(code))
            {
                return string.Empty;
            }

            string normalized = code.Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n');
            return normalized + "\n";
        }

        /// <summary>
        /// 保存确认框正文（纯逻辑，便于单测）：
        /// - 新文件：将把脚本保存到哪、类名 / 行数 / 字符数、检查是否全部通过；
        /// - 同名文件：明确提示将覆盖原有文件且不可撤销；
        /// - 两种情况都写明「保存后刷新并编译、不会自动执行脚本，需要在菜单里手动运行」。
        /// result 为空或解析失败时返回「没有可保存的脚本。」。
        /// </summary>
        public static string FormatConfirmMessage(GeneratedScriptResult result, bool exists)
        {
            if (result == null || !result.IsSuccess)
            {
                return "没有可保存的脚本。";
            }

            StringBuilder builder = new StringBuilder();
            if (exists)
            {
                builder.Append("目标文件已存在：\n")
                    .Append(result.SavePath)
                    .Append("\n\n继续保存将覆盖原有文件（覆盖不可撤销，原有内容会丢失）。\n");
            }
            else
            {
                builder.Append("将把生成的脚本保存到：\n")
                    .Append(result.SavePath)
                    .Append("\n\n");
            }

            builder.Append("类名：").Append(result.ClassName)
                .Append(" ｜ ")
                .Append(result.LineCount.ToString("N0", CultureInfo.InvariantCulture)).Append(" 行 / ")
                .Append(result.CharCount.ToString("N0", CultureInfo.InvariantCulture)).Append(" 字符\n");

            if (!result.PassesChecks)
            {
                builder.Append("注意：检查有 ")
                    .Append(result.FailedCheckCount.ToString(CultureInfo.InvariantCulture))
                    .Append(" 项未通过，请先核对下方检查清单再保存。\n");
            }

            builder.Append("保存后会触发 Unity 刷新并编译；不会自动执行脚本，需要你在菜单里手动运行。\n\n");
            builder.Append(exists ? "确认覆盖吗？" : "确认保存吗？");
            return builder.ToString();
        }

        /// <summary>确认框主按钮文案：同名文件为「覆盖保存」，新文件为「保存」。</summary>
        public static string FormatConfirmOkButton(bool exists)
        {
            return exists ? "覆盖保存" : "保存";
        }

        /// <summary>保存成功后的窗口状态行文案。</summary>
        public static string FormatSavedStatus(GeneratedScriptResult result, string savePath)
        {
            int lines = result != null ? result.LineCount : 0;
            return "已保存到 " + savePath + "（" + lines.ToString("N0", CultureInfo.InvariantCulture) +
                   " 行，Unity 已刷新并编译；未自动执行）。";
        }

        /// <summary>保存成功后的 Console 日志。</summary>
        public static string FormatSavedLog(GeneratedScriptResult result, string savePath)
        {
            if (result == null)
            {
                return "[AI 助手] 已保存生成的脚本：" + savePath + "；已触发 AssetDatabase.Refresh，未自动执行脚本。";
            }

            return $"[AI 助手] 已保存生成的脚本：{savePath}（类名 {result.ClassName}，" +
                   $"{result.LineCount.ToString("N0", CultureInfo.InvariantCulture)} 行 / " +
                   $"{result.CharCount.ToString("N0", CultureInfo.InvariantCulture)} 字符）；" +
                   "已触发 AssetDatabase.Refresh，未自动执行脚本。";
        }

        /// <summary>用户点「取消」后的窗口状态行文案。</summary>
        public static string FormatCancelledStatus(string savePath)
        {
            return "已取消保存，未写入 " + (savePath ?? string.Empty) + "。";
        }

        /// <summary>用户点「取消」后的 Console 日志。</summary>
        public static string FormatCancelledLog(string savePath)
        {
            return "[AI 助手] 已取消保存生成的脚本：" + (savePath ?? string.Empty) + "（未写入文件）。";
        }

        /// <summary>路径护栏拒绝保存时的 Console Warning 日志。</summary>
        public static string FormatRefusedLog(string savePath, string error)
        {
            string path = string.IsNullOrEmpty(savePath) ? "（无路径）" : savePath;
            return "[AI 助手] 拒绝保存生成的脚本（" + path + "）：" + error + "。";
        }

        /// <summary>写盘失败时的 Console Warning 日志。</summary>
        public static string FormatSaveFailedLog(string error)
        {
            return "[AI 助手] 保存生成的脚本失败：" + error + "。";
        }
    }
}
