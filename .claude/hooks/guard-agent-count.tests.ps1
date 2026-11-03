# Tests for guard-agent-count.ps1. Run: powershell -NoProfile -File .claude/hooks/guard-agent-count.tests.ps1
$hook = Join-Path $PSScriptRoot 'guard-agent-count.ps1'
$state = Join-Path ([IO.Path]::GetTempPath()) ("agent-guard-test-" + [guid]::NewGuid().ToString('N') + '.json')
$env:PERIAPSIS_AGENT_STATE = $state
$env:PERIAPSIS_ALLOW_AGENTS = ''
$fail = 0
function Run([string]$mode, [string]$stdin) {
    $stdin | powershell -NoProfile -ExecutionPolicy Bypass -File $hook $mode 2>$null | Out-Null
    return $LASTEXITCODE
}
function Check([string]$name, $got, $want) { if ($got -ne $want) { Write-Output "FAIL $name expected $want got $got"; $script:fail++ } }
function Pre([string]$id) { Run 'pre' (@{ tool_name = 'Agent'; tool_use_id = $id; tool_input = @{ description = "d$id" } } | ConvertTo-Json -Compress) }
function Post([string]$id, [string]$agent) { Run 'post' (@{ tool_name = 'Agent'; tool_use_id = $id; tool_response = @{ status = 'async_launched'; agentId = $agent } } | ConvertTo-Json -Compress) }
function Stop([string]$agent) { Run 'stop' (@{ hook_event_name = 'SubagentStop'; agent_id = $agent } | ConvertTo-Json -Compress) }

Check 'allow 1' (Pre 't1') 0
Check 'allow 2' (Pre 't2') 0
Check 'allow 3' (Pre 't3') 0
Post 't1' 'a1' | Out-Null; Post 't2' 'a2' | Out-Null; Post 't3' 'a3' | Out-Null
Check 'deny 4th' (Pre 't4') 2
Check 'stop frees slot' (Stop 'a2') 0
Check 'allow after stop' (Pre 't5') 0
Check 'deny again' (Pre 't6') 2
Check 'foreground post' (Run 'post' (@{ tool_use_id = 't5'; tool_response = @{ status = 'completed' } } | ConvertTo-Json -Compress)) 0
Check 'allow after foreground end' (Pre 't7') 0
$env:PERIAPSIS_ALLOW_AGENTS = '5'
Check 'override allows 4th' (Pre 't8') 0
$env:PERIAPSIS_ALLOW_AGENTS = ''
$old = [DateTime]::UtcNow.AddHours(-4).ToString('o')
$stale = @(1..3 | ForEach-Object { [ordered]@{ toolUseId = "o$_"; agentId = "oa$_"; description = "old$_"; started = $old } })
Set-Content -LiteralPath $state -Value (ConvertTo-Json -InputObject $stale -Compress) -Encoding utf8
Check 'expiry frees slots' (Pre 'n1') 0
Set-Content -LiteralPath $state -Value '{not json' -Encoding utf8
Check 'corrupt state reset' (Pre 'c1') 0
Check 'malformed pre refused' (Run 'pre' 'not json') 2
Check 'malformed stop ignored' (Run 'stop' 'not json') 0
Remove-Item -LiteralPath $state -ErrorAction SilentlyContinue
if ($fail -eq 0) { Write-Output 'all passed' }
exit $(if ($fail) { 1 } else { 0 })
