# Limits concurrently running subagents to 3 (owner, 2026-11-03; AGENTS.md 'Agent working rules').
# Usage: guard-agent-count.ps1 <pre|post|stop>   (hook payload on stdin)
#   pre : PreToolUse on Agent. Denies (exit 2) when the limit is reached, else records an entry keyed by tool_use_id.
#   post: PostToolUse / PostToolUseFailure on Agent. A foreground end (or failure) removes the entry by tool_use_id;
#         a background launch (tool_response.status = async_launched) attaches tool_response.agentId to it.
#   stop: SubagentStop. Removes the entry whose agentId = payload agent_id.
# Entries older than 3 hours expire (a killed session never sends a stop). PERIAPSIS_ALLOW_AGENTS=<n> raises the limit.
# State: $env:PERIAPSIS_AGENT_STATE or <temp>/periapsis-agent-guard/state.json (outside the repo). A missing or corrupt
# state file is reset; a payload that cannot be parsed is refused on 'pre' (fail closed, like guard-shell).
param([string]$Mode = 'pre')
$raw = [Console]::In.ReadToEnd()
$payload = $null
try { if (-not [string]::IsNullOrWhiteSpace($raw)) { $payload = $raw | ConvertFrom-Json } } catch { $payload = $null }
if ($null -eq $payload) {
    if ($Mode -eq 'pre') {
        [Console]::Error.WriteLine("Blocked by .claude/hooks/guard-agent-count.ps1: could not parse the hook payload, so the agent launch is refused (fail closed). Retry; if it keeps failing, tell the owner the guard is broken.")
        exit 2
    }
    exit 0
}
$limit = 3
$override = 0
if ([int]::TryParse([string]$env:PERIAPSIS_ALLOW_AGENTS, [ref]$override) -and $override -gt 0) { $limit = $override }
$ttl = [TimeSpan]::FromHours(3)
$statePath = $env:PERIAPSIS_AGENT_STATE
if ([string]::IsNullOrWhiteSpace($statePath)) { $statePath = Join-Path (Join-Path ([IO.Path]::GetTempPath()) 'periapsis-agent-guard') 'state.json' }

$mutex = New-Object System.Threading.Mutex($false, 'Local\PeriapsisAgentGuard')
[void]$mutex.WaitOne(10000)
$deny = $false
try {
    $now = [DateTime]::UtcNow
    $entries = @()
    try {
        if (Test-Path -LiteralPath $statePath) {
            $parsed = Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json
            foreach ($e in @($parsed)) {
                if ($null -ne $e -and $e.started) {
                    $entries += [pscustomobject]@{ toolUseId = [string]$e.toolUseId; agentId = [string]$e.agentId; description = [string]$e.description; started = ([DateTime]::Parse([string]$e.started, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::RoundtripKind)).ToUniversalTime() }
                }
            }
        }
    } catch { $entries = @() }   # corrupt state: reset
    $entries = @($entries | Where-Object { ($now - $_.started) -lt $ttl })

    $toolUseId = [string]$payload.tool_use_id
    switch ($Mode) {
        'pre' {
            if ($entries.Count -ge $limit) {
                $names = ($entries | ForEach-Object { if ($_.description) { $_.description } else { '(no description)' } }) -join '; '
                [Console]::Error.WriteLine("Blocked by .claude/hooks/guard-agent-count.ps1: $($entries.Count) agents running ($names); wait for one to finish and queue this one (limit $limit; the owner can raise it with PERIAPSIS_ALLOW_AGENTS).")
                $deny = $true
            } else {
                $entries += [pscustomobject]@{ toolUseId = $toolUseId; agentId = ''; description = [string]$payload.tool_input.description; started = $now }
            }
        }
        'post' {
            $status = [string]$payload.tool_response.status
            if ($status -eq 'async_launched') {
                foreach ($e in $entries) { if ($e.toolUseId -eq $toolUseId) { $e.agentId = [string]$payload.tool_response.agentId } }
            } else {
                $entries = @($entries | Where-Object { $_.toolUseId -ne $toolUseId })
            }
        }
        'stop' {
            $aid = [string]$payload.agent_id
            if ($aid) { $entries = @($entries | Where-Object { $_.agentId -ne $aid }) }
        }
    }
    if (-not $deny) {
        $dir = Split-Path -Parent $statePath
        if ($dir -and -not (Test-Path -LiteralPath $dir)) { [void](New-Item -ItemType Directory -Force -Path $dir) }
        $out = @($entries | ForEach-Object { [ordered]@{ toolUseId = $_.toolUseId; agentId = $_.agentId; description = $_.description; started = $_.started.ToString('o') } })
        $json = if ($out.Count -eq 0) { '[]' } else { ConvertTo-Json -InputObject $out -Compress }
        Set-Content -LiteralPath $statePath -Value $json -Encoding utf8
    }
} finally { $mutex.ReleaseMutex() }
if ($deny) { exit 2 }
exit 0
