# PreToolUse guard for Bash and PowerShell commands (see AGENTS.md, "Agent working rules").
# Blocks in-place patching of files by stream editors or scripts, and recursive force-deletes.
# Exit code 2 refuses the command and shows the message to the agent.
$raw = [Console]::In.ReadToEnd()
$denyHint = "Blocked by .claude/hooks/guard-shell.ps1:"
# Fail closed: a payload this guard cannot read is refused, never waved through.
$payload = $null
try { if (-not [string]::IsNullOrWhiteSpace($raw)) { $payload = $raw | ConvertFrom-Json } } catch { $payload = $null }
if ($null -eq $payload) {
    [Console]::Error.WriteLine("$denyHint could not parse the hook payload, so the command is refused (fail closed). Retry the command; if it keeps failing, tell the owner the guard is broken.")
    exit 2
}
$cmd = [string]$payload.tool_input.command
if ([string]::IsNullOrWhiteSpace($cmd)) { exit 0 }

# An agent may delete its own short-path folder: one named child of C:\tmp, alone in the command,
# no wildcards (owner, 2026-10-28; AGENTS.md 'Agent working rules').
$tmpChild = '["'']?(?i:C:[\\/]tmp|/c/tmp)[\\/][A-Za-z0-9_-][A-Za-z0-9._-]*[\\/]?["'']?'
$ownTmpDelete = '^\s*(Remove-Item(\s+-(Recurse|Force|LiteralPath|Path|Confirm:\$false))*\s+' + $tmpChild + '(\s+-(Recurse|Force|Confirm:\$false))*|rm\s+-(rf|fr)\s+' + $tmpChild + ')\s*$'
if ($cmd -match $ownTmpDelete) { exit 0 }

# A destructive step is its own command (owner, 2026-11-28; AGENTS.md 'Agent working rules', shell commands). A separator runs the
# next step even when the one before it failed (PowerShell's ';' always does): a commit that failed on its message was chained with
# '; git worktree remove --force' and the worktree's uncommitted edits were lost. A segment counts when it starts with the step, so a
# commit message that only mentions one is not caught.
$segments = @($cmd -split '&&|\|\||;|\||\r?\n' | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
if ($segments.Count -gt 1) {
    $gitPrefix = '^\s*git(\s+-C\s+("[^"]*"|''[^'']*''|\S+))*\s+'
    # Case matters for git ('branch -d' refuses an unmerged branch, '-D' does not); the delete commands match in any case.
    $destructive = '(?-i)' + $gitPrefix + '(worktree\s+(remove|prune)|branch\s+(\S+\s+)*(-D|--delete\s+--force|--force\s+--delete)\b|reset\s+--hard|clean\b|checkout\s+--|restore\b|stash\s+(drop|clear))' +
        '|^\s*(?i:Remove-Item|rm|rmdir|rd|del|erase|ri)(\.exe)?(\s|$)'
    foreach ($segment in $segments) {
        if ($segment -match $destructive) {
            [Console]::Error.WriteLine("$denyHint '$($segment.Trim())' is a destructive step and must be its own command, not joined to others with ;, &&, ||, | or a new line: a separator runs it even when the step before it failed. Run the steps one call at a time and check each result first (AGENTS.md 'Agent working rules', shell commands).")
            exit 2
        }
    }
}

# Python is allowed only to run a committed instrument: one python command, first in the line, naming a
# script under docs/analysis-tools/ or tools/ (owner, 2026-10-29: "if you see a use case for python, allow it,
# else deny all usages"). No inline code (-c, heredoc, stdin), no ad-hoc scripts, no chaining.
$interp = '(?i)(?<![\w.-])(python[0-9.]*|py|perl)(\.exe)?(?![\w-])'
if ($cmd -match $interp) {
    # Perl is never allowed. Python only as the whole command: one committed script, no extra lines.
    $instrument = '^\s*(\S*[\\/])?(python[0-9.]*|py)(\.exe)?(\s+-I)?\s+["'']?(\S*[\\/])?(docs[\\/]analysis-tools|tools)[\\/][A-Za-z0-9_.-]+\.py["'']?([ \t]+[^;&|<>`$\r\n]*)?$'
    if ($cmd -notmatch $instrument -or $cmd -match '<<' -or $cmd -match '(?i)\bperl\b') {
        [Console]::Error.WriteLine("$denyHint Perl and Python are refused, except Python running a committed script under docs/analysis-tools/ or tools/, alone in the command (no -c, -, heredoc, stdin, pipes or chaining). Edit files with the editor tool; read harness results from the scenario's JSON.")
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
