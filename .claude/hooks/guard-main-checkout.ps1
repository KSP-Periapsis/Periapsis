# PreToolUse guard for Edit, Write and NotebookEdit (see AGENTS.md, "Agent working rules").
# Agents work in their own git worktrees; the main checkout is the owner's. This refuses any file edit
# inside the main checkout (the folder whose .git is a directory, not a linked worktree's .git file).
# Set PERIAPSIS_ALLOW_MAIN_EDITS=1 in the environment to allow edits there for a session.
# Exit code 2 refuses the edit and shows the message to the agent.
if ($env:PERIAPSIS_ALLOW_MAIN_EDITS -eq '1') { exit 0 }
$raw = [Console]::In.ReadToEnd()
try { $payload = $raw | ConvertFrom-Json } catch { exit 0 }
$path = [string]$payload.tool_input.file_path
if ([string]::IsNullOrWhiteSpace($path)) { $path = [string]$payload.tool_input.notebook_path }
if ([string]::IsNullOrWhiteSpace($path)) { exit 0 }

# Find the main checkout: walk up from the project folder to the first folder holding .git.
$dir = $env:CLAUDE_PROJECT_DIR
if ([string]::IsNullOrWhiteSpace($dir)) { $dir = [string]$payload.cwd }
if ([string]::IsNullOrWhiteSpace($dir)) { exit 0 }
try { $dir = [System.IO.Path]::GetFullPath($dir) } catch { exit 0 }
$root = $null
while ($dir) {
    $git = Join-Path $dir '.git'
    if (Test-Path -LiteralPath $git) {
        # A linked worktree has a .git file; only the main checkout has a .git directory.
        if (Test-Path -LiteralPath $git -PathType Container) { $root = $dir }
        break
    }
    $parent = [System.IO.Path]::GetDirectoryName($dir)
    if ($parent -eq $dir) { break }
    $dir = $parent
}
if (-not $root) { exit 0 }

try { $full = [System.IO.Path]::GetFullPath($path) } catch { exit 0 }
$prefix = $root.TrimEnd('\', '/') + [System.IO.Path]::DirectorySeparatorChar
if ($full.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)) {
    [Console]::Error.WriteLine("Blocked by .claude/hooks/guard-main-checkout.ps1: '$full' is in the owner's main checkout ($root). AGENTS.md 'Agent working rules': edit files only inside your own git worktree.")
    exit 2
}
exit 0
