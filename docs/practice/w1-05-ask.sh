#!/usr/bin/env bash
# W1-05 · 从本地配置读取 Key，用 curl 调 DeepSeek（OpenAI 兼容接口）
# 只依赖 Git Bash 自带的 curl / sed / grep，不依赖 Python。
#
# 用法（在 Git Bash 里，仓库根目录或任意目录都行）：
#   bash docs/practice/w1-05-ask.sh              # 默认问「你好」
#   bash docs/practice/w1-05-ask.sh "用一句话介绍 Unity"
#
# Key 只放在 UserSettings/ai-assistant.local.json（已被 .gitignore 忽略，不会入库）。
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
CFG="$ROOT/UserSettings/ai-assistant.local.json"
CFG_WIN="$(cygpath -w "$CFG" 2>/dev/null || echo "$CFG")"
[ -f "$CFG" ] || { echo "缺少配置文件：$CFG_WIN"; exit 1; }

# 从 JSON 里取一个字符串字段（配置文件每行一个字段，够用）
cfg() {
  sed -n "s/.*\"$1\"[[:space:]]*:[[:space:]]*\"\\([^\"]*\\)\".*/\\1/p" "$CFG" | head -1
}
KEY="$(cfg apiKey)"
BASE="$(cfg baseUrl)"
MODEL="$(cfg model)"

[ -n "$KEY" ] || { echo "apiKey 为空：请编辑 $CFG_WIN 填入你的 Key（该文件被 .gitignore 忽略，不会入库）"; exit 1; }
[ -n "$BASE" ] || BASE="https://api.deepseek.com"
[ -n "$MODEL" ] || MODEL="deepseek-chat"

PROMPT="${1:-你好}"
# 转义进 JSON 字符串：反斜杠、双引号、换行
ESC="${PROMPT//\\/\\\\}"
ESC="${ESC//\"/\\\"}"
ESC="${ESC//$'\n'/\\n}"
BODY="{\"model\":\"$MODEL\",\"messages\":[{\"role\":\"user\",\"content\":\"$ESC\"}],\"stream\":false}"

echo "POST $BASE/chat/completions   model=$MODEL   prompt=$PROMPT"
echo "===== 原始 JSON 响应 ====="
RESP="$(curl -sS --max-time 90 "$BASE/chat/completions" \
  -H "Content-Type: application/json" \
  -H "Authorization: Bearer $KEY" \
  -d "$BODY")"
echo "$RESP"
echo
echo "===== choices[0].message.content ====="
# 取第一处 "content":"..."（支持 \" 转义）
CONTENT="$(printf '%s' "$RESP" | grep -oP '"content":"\K(\\.|[^"\\])*' | head -1 || true)"
if [ -n "$CONTENT" ]; then
  printf '%s\n' "$CONTENT"
else
  echo "（没取到 content，可能是错误响应，请看上面的原始 JSON）"
fi
echo
echo "===== usage ====="
PT="$(printf '%s' "$RESP" | grep -oP '"prompt_tokens":\K[0-9]+' | head -1 || true)"
CT="$(printf '%s' "$RESP" | grep -oP '"completion_tokens":\K[0-9]+' | head -1 || true)"
TT="$(printf '%s' "$RESP" | grep -oP '"total_tokens":\K[0-9]+' | head -1 || true)"
if [ -n "$TT" ]; then
  echo "prompt=$PT completion=$CT total=$TT"
else
  echo "（无 usage 字段）"
fi
