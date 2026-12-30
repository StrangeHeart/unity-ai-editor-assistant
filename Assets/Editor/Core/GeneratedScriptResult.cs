using System.Collections.Generic;

namespace UnityAiAssistant.Editor.Core
{
    /// <summary>
    /// W5-01：一次「生成 Editor 脚本」的解析结果（由 <see cref="GeneratedScriptParser.Parse"/> 产出）。
    ///
    /// 成功（<see cref="IsSuccess"/>）：保留模型原始回复、提取出的完整 C# 代码、类名、建议保存路径
    /// （`Assets/Editor/Generated/{类名}.cs`）与程序化检查结果（using / UnityEngine / UnityEditor /
    /// [MenuItem] / 占位符），窗口「脚本生成」区据此显示类名、保存路径、检查清单与代码预览；
    /// 失败：<see cref="Error"/> 为中文原因，<see cref="Code"/> 为空，原始回复仍在 <see cref="RawText"/>（窗口降级提示）。
    ///
    /// 本类型只描述结果，不写文件：真正落盘、确认框与目录护栏属 W5-02。
    /// </summary>
    public sealed class GeneratedScriptResult
    {
        /// <summary>模型原始回复（成功 / 失败都保留，用于降级展示与排查）。</summary>
        public string RawText { get; private set; }

        /// <summary>提取并规范化（去首尾空白、统一 \n、去围栏）后的完整 C# 代码；解析失败时为空字符串。</summary>
        public string Code { get; private set; }

        /// <summary>从代码中识别出的类名（优先 public class）；解析失败时为空字符串。</summary>
        public string ClassName { get; private set; }

        /// <summary>建议保存路径（`Assets/Editor/Generated/{类名}.cs`）；解析失败时为空字符串。</summary>
        public string SavePath { get; private set; }

        /// <summary>代码行数（规范化后按 \n 计数）。</summary>
        public int LineCount { get; private set; }

        /// <summary>代码字符数（规范化后）。</summary>
        public int CharCount { get; private set; }

        /// <summary>代码中是否有 using 语句（任意命名空间）。</summary>
        public bool HasUsing { get; private set; }

        /// <summary>代码中是否显式写了 `using UnityEngine;`。</summary>
        public bool HasUnityEngineUsing { get; private set; }

        /// <summary>代码中是否显式写了 `using UnityEditor;`。</summary>
        public bool HasUnityEditorUsing { get; private set; }

        /// <summary>代码中是否有 `[MenuItem(...)]` 菜单入口。</summary>
        public bool HasMenuItem { get; private set; }

        /// <summary>代码中是否发现占位符（TODO / NotImplementedException / 省略注释 / 占位注释）。</summary>
        public bool HasPlaceholder { get; private set; }

        /// <summary>占位符命中明细（如 `TODO ×1`、`省略占位 ×2`）；无占位符时为空列表。</summary>
        public IReadOnlyList<string> PlaceholderHits { get; private set; }

        /// <summary>解析失败的中文原因；成功时为空字符串。</summary>
        public string Error { get; private set; }

        /// <summary>true = 成功提取出代码并识别到类名（可以给出保存路径与检查清单）。</summary>
        public bool IsSuccess => string.IsNullOrEmpty(Error);

        /// <summary>五项检查（含 using / UnityEngine / UnityEditor / [MenuItem] / 无占位符）是否全部通过。</summary>
        public bool PassesChecks =>
            IsSuccess &&
            HasUsing &&
            HasUnityEngineUsing &&
            HasUnityEditorUsing &&
            HasMenuItem &&
            !HasPlaceholder;

        /// <summary>未通过的检查项数量（解析失败时为 0）；用于显示「检查有 N 项未通过」。</summary>
        public int FailedCheckCount
        {
            get
            {
                if (!IsSuccess)
                {
                    return 0;
                }

                int count = 0;
                if (!HasUsing)
                {
                    count++;
                }

                if (!HasUnityEngineUsing)
                {
                    count++;
                }

                if (!HasUnityEditorUsing)
                {
                    count++;
                }

                if (!HasMenuItem)
                {
                    count++;
                }

                if (HasPlaceholder)
                {
                    count++;
                }

                return count;
            }
        }

        private GeneratedScriptResult()
        {
        }

        /// <summary>构造解析失败结果（只保留原始回复与原因，不给出保存路径与检查项）。</summary>
        internal static GeneratedScriptResult Failure(string rawText, string error)
        {
            return new GeneratedScriptResult
            {
                RawText = rawText ?? string.Empty,
                Code = string.Empty,
                ClassName = string.Empty,
                SavePath = string.Empty,
                LineCount = 0,
                CharCount = 0,
                HasUsing = false,
                HasUnityEngineUsing = false,
                HasUnityEditorUsing = false,
                HasMenuItem = false,
                HasPlaceholder = false,
                PlaceholderHits = new List<string>(),
                Error = string.IsNullOrEmpty(error) ? "脚本解析失败" : error
            };
        }

        /// <summary>构造解析成功结果（代码 / 类名 / 保存路径 / 统计 / 检查项）。</summary>
        internal static GeneratedScriptResult Success(
            string rawText,
            string code,
            string className,
            string savePath,
            int lineCount,
            int charCount,
            bool hasUsing,
            bool hasUnityEngineUsing,
            bool hasUnityEditorUsing,
            bool hasMenuItem,
            List<string> placeholderHits)
        {
            List<string> hits = placeholderHits ?? new List<string>();
            return new GeneratedScriptResult
            {
                RawText = rawText ?? string.Empty,
                Code = code ?? string.Empty,
                ClassName = className ?? string.Empty,
                SavePath = savePath ?? string.Empty,
                LineCount = lineCount,
                CharCount = charCount,
                HasUsing = hasUsing,
                HasUnityEngineUsing = hasUnityEngineUsing,
                HasUnityEditorUsing = hasUnityEditorUsing,
                HasMenuItem = hasMenuItem,
                HasPlaceholder = hits.Count > 0,
                PlaceholderHits = hits,
                Error = string.Empty
            };
        }
    }
}
