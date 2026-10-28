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

$rules = @(
    @{ Pattern = '\bsed\b[^|;&]*\s-i';                                    Reason = 'sed -i edits files in place' },
    @{ Pattern = '\bperl\b[^|;&]*\s-p?i';                                 Reason = 'perl -i edits files in place' },
    @{ Pattern = '\b(python3?|py)\b[^|;&]*\.(cs|csproj|md|cfg|json|gd|tscn|shader)\b'; Reason = 'a Python script run on project files' },
    @{ Pattern = '\b(python3?|py)\b\s+-c\b[^|;&]*(write|open\()';         Reason = 'an inline Python script that writes files' },
    @{ Pattern = '\b(python3?|py)\b\s+[^\s|;&]*(patch|fix|edit)[^\s|;&]*\.py'; Reason = 'a Python patch script' },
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
