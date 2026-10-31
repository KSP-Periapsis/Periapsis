# Tests for guard-shell.ps1. Run: powershell -NoProfile -File .claude/hooks/guard-shell.tests.ps1
# Prints one line per failure and exits 1 if any case fails.
$hook = Join-Path $PSScriptRoot 'guard-shell.ps1'
$fail = 0

function Invoke-Hook([string]$stdin) {
    $stdin | powershell -NoProfile -ExecutionPolicy Bypass -File $hook 2>$null | Out-Null
    return $LASTEXITCODE
}

function Test-Command([string]$cmd, [int]$expected, [string]$tool = 'Bash') {
    $json = @{ tool_name = $tool; tool_input = @{ command = $cmd } } | ConvertTo-Json -Compress
    $got = Invoke-Hook $json
    if ($got -ne $expected) { Write-Output "FAIL ($tool) expected $expected got ${got}: $cmd"; $script:fail++ }
}

$deny = @(
    'perl -pi -e "s/a/b/" file.cs',
    'perl -i.bak -pe "s/a/b/" file.cs',
    'perl -e "print 1"',
    'perl script.pl',
    'perl.exe -ne "print" file',
    'git diff | perl -ne "print"',
    'cd x && perl -pi -e "s/a/b/" f',
    ("python3 - <<'EOF'`nprint(1)`nEOF"),
    ("cd x`npython3 -c 'print(1)'"),
    ("echo hi`nperl -pi -e 's/a/b/' f"),
    'python3 - file',
    'python -c "print(1)"',
    'python3 -c "print(1)"',
    'py -c "print(1)"',
    'python3 something.py',
    'python3 docs/analysis-tools/x.py && echo hi',
    'python3 docs/analysis-tools/x.py | head',
    'echo hi | python3',
    'env python3 -c "1"',
    'xargs python3 -c "1"',
    'sed -i s/a/b/ f',
    'rm -rf out',
    'Remove-Item out -Recurse -Force'
)
$allow = @(
    'git status',
    'git -C C:/x/y log --oneline -n 5',
    'dotnet build C:/x/Periapsis.sln',
    'dotnet test C:/x/tests/Foo.csproj --filter Name~Bar',
    'Copy-Item C:/a/b.txt C:/c/d.txt',
    'C:/Godot/godot.exe --audio-driver Dummy --path C:/x/godot -harness pad-idle',
    'python3 docs/analysis-tools/census.py C:/x',
    'python docs/analysis-tools/census.py',
    'python -I tools/gen-big-craft.py out.craft 600',
    'py tools/gen-big-craft.py',
    'Remove-Item C:\tmp\myrun -Recurse -Force'
)

foreach ($c in $deny)  { Test-Command $c 2; Test-Command $c 2 'PowerShell' }
foreach ($c in $allow) { Test-Command $c 0; Test-Command $c 0 'PowerShell' }

# Fails closed on an unparseable payload.
$got = Invoke-Hook 'this is not json {'
if ($got -ne 2) { Write-Output "FAIL unparseable payload expected 2 got $got"; $fail++ }
# A payload with no command (other tool shape) is not a shell call: allowed.
$got = Invoke-Hook '{"tool_name":"Bash","tool_input":{}}'
if ($got -ne 0) { Write-Output "FAIL empty command expected 0 got $got"; $fail++ }
# Empty stdin is also unparseable: refuse.
$got = Invoke-Hook ''
if ($got -ne 2) { Write-Output "FAIL empty stdin expected 2 got $got"; $fail++ }

if ($fail -gt 0) { Write-Output "$fail failure(s)"; exit 1 }
Write-Output 'guard-shell tests passed'
exit 0
