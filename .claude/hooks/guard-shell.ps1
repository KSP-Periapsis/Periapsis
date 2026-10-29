# PreToolUse guard for Bash and PowerShell commands (see AGENTS.md, "Agent working rules").
# Blocks in-place patching of files by stream editors or scripts, and recursive force-deletes.
# Exit code 2 refuses the command and shows the message to the agent.
$raw = [Console]::In.ReadToEnd()
try { $payload = $raw | ConvertFrom-Json } catch { exit 0 }
$cmd = [string]$payload.tool_input.command
if ([string]::IsNullOrWhiteSpace($cmd)) { exit 0 }

# An agent may delete its own short-path folder: one named child of C:\tmp, alone in the command,
# no wildcards (owner, 2026-10-28; AGENTS.md 'Agent working rules').
$tmpChild = '["'']?(?i:C:[\\/]tmp|/c/tmp)[\\/][A-Za-z0-9_-][A-Za-z0-9._-]*[\\/]?["'']?'
$ownTmpDelete = '^\s*(Remove-Item(\s+-(Recurse|Force|LiteralPath|Path|Confirm:\$false))*\s+' + $tmpChild + '(\s+-(Recurse|Force|Confirm:\$false))*|rm\s+-(rf|fr)\s+' + $tmpChild + ')\s*$'
if ($cmd -match $ownTmpDelete) { exit 0 }

# Python is allowed only to run a committed instrument: one python command, first in the line, naming a
# script under docs/analysis-tools/ or tools/ (owner, 2026-10-29: "if you see a use case for python, allow it,
# else deny all usages"). No inline code (-c, heredoc, stdin), no ad-hoc scripts, no chaining.
$pythonCall = '(^|[;&|(]\s*)(\S*[\\/])?(python3?|py)(\.exe)?(\s|$)'
if ($cmd -match $pythonCall) {
    $instrument = '^\s*(\S*[\\/])?(python3?|py)(\.exe)?(\s+-I)?\s+["'']?(\S*[\\/])?(docs[\\/]analysis-tools|tools)[\\/][A-Za-z0-9_.-]+\.py["'']?(\s+[^;&|<>`$]*)?$'
    if ($cmd -notmatch $instrument -or $cmd -match '<<') {
        [Console]::Error.WriteLine("Blocked by .claude/hooks/guard-shell.ps1: Python may only run a committed script under docs/analysis-tools/ or tools/, alone in the command (no -c, heredoc, pipes or chaining). Edit files with the editor tool; read harness results from the scenario's JSON.")
        exit 2
    }
}

$rules = @(
    @{ Pattern = '\bsed\b[^|;&]*\s-i';                                    Reason = 'sed -i edits files in place' },
    @{ Pattern = '\bperl\b[^|;&]*\s-p?i';                                 Reason = 'perl -i edits files in place' },
    @{ Pattern = '\brm\s+(-[a-zA-Z]*r[a-zA-Z]*f|-[a-zA-Z]*f[a-zA-Z]*r)\b'; Reason = 'rm -rf' },
    @{ Pattern = 'Remove-Item\b[^|;]*-Recurse';                           Reason = 'a recursive Remove-Item' }
)
foreach ($rule in $rules) {
    if ($cmd -match $rule.Pattern) {
        [Console]::Error.WriteLine("Blocked by .claude/hooks/guard-shell.ps1: $($rule.Reason). AGENTS.md 'Agent working rules': edit source files with the editor tool only, and use a fresh output folder instead of deleting one.")
        exit 2
    }
}
exit 0
