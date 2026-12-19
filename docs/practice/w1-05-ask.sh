#!/usr/bin/env bash
# W1-05 · 从本地配置读取 Key，用 curl 调 DeepSeek（OpenAI 兼容接口）
#
# 用法（在仓库根目录或任意目录都行）：
#   bash docs/practice/w1-05-ask.sh              # 默认问「你好」
#   bash docs/practice/w1-05-ask.sh "用一句话介绍 Unity"
#
# Key 只放在 UserSettings/ai-assistant.local.json（已被 .gitignore 忽略，不会入库）。
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
CFG="$ROOT/UserSettings/ai-assistant.local.json"
CFG_WIN="$(cygpath -w "$CFG" 2>/dev/null || echo "$CFG")"
[ -f "$CFG" ] || { echo "缺少配置文件：$CFG_WIN"; exit 1; }

read_cfg() {
  python3 -c "import json,sys;print(json.load(open(sys.argv[1],encoding='utf-8')).get(sys.argv[2],''))" "$CFG" "$1"
}
KEY="$(read_cfg apiKey)"
BASE="$(read_cfg baseUrl)"
MODEL="$(read_cfg model)"

[ -n "$KEY" ] || { echo "apiKey 为空：请编辑 $CFG_WIN 填入你的 Key（该文件被 .gitignore 忽略，不会入库）"; exit 1; }
[ -n "$BASE" ] || BASE="https://api.deepseek.com"
[ -n "$MODEL" ] || MODEL="deepseek-chat"

PROMPT="${1:-你好}"
BODY="$(python3 - "$MODEL" "$PROMPT" <<'PY'
import json, sys
print(json.dumps({"model": sys.argv[1],
                  "messages": [{"role": "user", "content": sys.argv[2]}],
                  "stream": False}, ensure_ascii=False))
PY
)"

echo "POST $BASE/chat/completions   model=$MODEL   prompt=$PROMPT"
echo "===== 原始 JSON 响应 ====="
RESP="$(curl -sS --max-time 90 "$BASE/chat/completions" \
  -H "Content-Type: application/json" \
  -H "Authorization: Bearer $KEY" \
  -d "$BODY")"
echo "$RESP"
echo
echo "===== choices[0].message.content ====="
python3 - "$RESP" <<'PY'
import json, sys
try:
    d = json.loads(sys.argv[1])
except Exception:
    print("（响应不是合法 JSON，见上方原始内容）"); sys.exit(0)
if "choices" in d:
    print(d["choices"][0]["message"]["content"])
    u = d.get("usage", {})
    print(f"\n[usage] prompt={u.get('prompt_tokens')} completion={u.get('completion_tokens')} total={u.get('total_tokens')}")
else:
    print("（没有 choices 字段，可能是错误响应）", json.dumps(d, ensure_ascii=False))
PY
