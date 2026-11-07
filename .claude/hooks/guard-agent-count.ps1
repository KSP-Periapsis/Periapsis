# Limits concurrently running subagents to 3 (owner, 2026-11-03; AGENTS.md 'Agent working rules').
# Usage: guard-agent-count.ps1 <pre|post|stop>   (hook payload on stdin)
#   pre : PreToolUse on Agent. Counts the subagents that are really running and denies (exit 2) at the limit.
#   post, stop: no-ops, kept so existing settings entries stay valid.
# Plan 1528: the guard no longer keeps its own list (a refused launch and a stopped agent stayed in it for 3 hours).
# It reads Claude Code's own subagent records in the project's transcript folder (the parent of the payload's
# transcript_path, every session of this project, so parallel sessions share the limit):
#   <project>/<session>/subagents/agent-<id>.meta.json   ("finished":true once the agent ended)
#   <project>/<session>/subagents/agent-<id>.jsonl       (written on every step of the agent)
# Running = meta without "finished":true and a .jsonl written in the last 30 minutes (a stopped agent never gets
# "finished" and drops out when its log goes quiet; 30 min covers a long foreground test run).
# PERIAPSIS_ALLOW_AGENTS=<n> raises the limit. PERIAPSIS_AGENT_PROJECT_DIR overrides the folder (tests).
# A payload that cannot be parsed is refused (fail closed, like guard-shell); an unreadable record is skipped.
param([string]$Mode = 'pre')
$raw = [Console]::In.ReadToEnd()
if ($Mode -ne 'pre') { exit 0 }
$payload = $null
try { if (-not [string]::IsNullOrWhiteSpace($raw)) { $payload = $raw | ConvertFrom-Json } } catch { $payload = $null }
if ($null -eq $payload) {
    [Console]::Error.WriteLine("Blocked by .claude/hooks/guard-agent-count.ps1: could not parse the hook payload, so the agent launch is refused (fail closed). Retry; if it keeps failing, tell the owner the guard is broken.")
    exit 2
}
$limit = 3
$override = 0
if ([int]::TryParse([string]$env:PERIAPSIS_ALLOW_AGENTS, [ref]$override) -and $override -gt 0) { $limit = $override }
$quiet = [TimeSpan]::FromMinutes(30)

$projectDir = $env:PERIAPSIS_AGENT_PROJECT_DIR
if ([string]::IsNullOrWhiteSpace($projectDir)) {
    $tp = [string]$payload.transcript_path
    if ([string]::IsNullOrWhiteSpace($tp)) { exit 0 }   # nothing to count against: allow
    $projectDir = Split-Path -Parent $tp
}
if (-not (Test-Path -LiteralPath $projectDir)) { exit 0 }

$now = [DateTime]::UtcNow
$running = @()
foreach ($session in @(Get-ChildItem -LiteralPath $projectDir -Directory -ErrorAction SilentlyContinue)) {
    $sub = Join-Path $session.FullName 'subagents'
    if (-not (Test-Path -LiteralPath $sub)) { continue }
    foreach ($log in @(Get-ChildItem -LiteralPath $sub -Filter 'agent-*.jsonl' -File -ErrorAction SilentlyContinue)) {
        if (($now - $log.LastWriteTimeUtc) -ge $quiet) { continue }
        $metaPath = [IO.Path]::ChangeExtension($log.FullName, '.meta.json')
        $desc = $log.BaseName
        try {
            if (Test-Path -LiteralPath $metaPath) {
                $meta = Get-Content -LiteralPath $metaPath -Raw | ConvertFrom-Json
                if ($meta.finished -eq $true) { continue }
                if ($meta.description) { $desc = [string]$meta.description }
            }
        } catch { }
        $running += $desc
    }
}
if ($running.Count -ge $limit) {
    [Console]::Error.WriteLine("Blocked by .claude/hooks/guard-agent-count.ps1: $($running.Count) agents running ($($running -join '; ')); wait for one to finish and queue this one (limit $limit; the owner can raise it with PERIAPSIS_ALLOW_AGENTS).")
    exit 2
}
exit 0
