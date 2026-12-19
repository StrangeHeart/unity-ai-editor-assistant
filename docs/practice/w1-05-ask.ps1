# W1-05 · PowerShell 版：从本地配置读取 Key，调 DeepSeek（OpenAI 兼容接口）
# 用法（在 PowerShell 里，任意目录都行）：
#   powershell -ExecutionPolicy Bypass -File docs\practice\w1-05-ask.ps1
#   powershell -ExecutionPolicy Bypass -File docs\practice\w1-05-ask.ps1 -Prompt "用一句话介绍 Unity"
#
# Key 只放在 UserSettings\ai-assistant.local.json（已被 .gitignore 忽略，不会入库）。

param(
    [string]$Prompt = "你好"
)

$ErrorActionPreference = "Stop"
# Windows PowerShell 5.1 默认可能用旧 TLS，这里显式启用 TLS 1.2
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
# DeepSeek 为国内服务，直连即可；绕过系统代理（Clash 等），避免走到海外节点超时
[System.Net.WebRequest]::DefaultWebProxy = $null

$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$cfgPath = Join-Path $root "UserSettings\ai-assistant.local.json"
if (-not (Test-Path -LiteralPath $cfgPath)) {
    Write-Host "缺少配置文件：$cfgPath"
    exit 1
}

$cfg = Get-Content -LiteralPath $cfgPath -Raw -Encoding UTF8 | ConvertFrom-Json
$key = $cfg.apiKey
if ([string]::IsNullOrWhiteSpace($key)) {
    Write-Host "apiKey 为空：请编辑 $cfgPath 填入你的 Key（该文件被 .gitignore 忽略，不会入库）"
    exit 1
}
$base = if ($cfg.baseUrl) { $cfg.baseUrl } else { "https://api.deepseek.com" }
$model = if ($cfg.model) { $cfg.model } else { "deepseek-chat" }

$bodyObj = @{
    model    = $model
    messages = @(@{ role = "user"; content = $Prompt })
    stream   = $false
}
$bodyJson = $bodyObj | ConvertTo-Json -Depth 5 -Compress
$bodyBytes = [System.Text.Encoding]::UTF8.GetBytes($bodyJson)

$headers = @{ Authorization = "Bearer $key" }
$uri = "$base/chat/completions"

Write-Host "POST $uri   model=$model   prompt=$Prompt"
Write-Host "===== choices[0].message.content ====="
try {
    $resp = Invoke-RestMethod -Uri $uri -Method Post -Headers $headers -ContentType "application/json; charset=utf-8" -Body $bodyBytes -TimeoutSec 90
    Write-Host $resp.choices[0].message.content
    Write-Host ""
    Write-Host "===== usage ====="
    Write-Host ("prompt={0} completion={1} total={2}" -f $resp.usage.prompt_tokens, $resp.usage.completion_tokens, $resp.usage.total_tokens)
}
catch {
    Write-Host "请求失败：$($_.Exception.Message)"
    if ($_.ErrorDetails -and $_.ErrorDetails.Message) {
        Write-Host "返回体：$($_.ErrorDetails.Message)"
    }
    exit 1
}
