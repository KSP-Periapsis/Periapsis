# Plan 778: shell guard fails closed, perl and python patterns widened

**Problem.** On 2026-10-30 `.claude/hooks/guard-shell.ps1` let a `perl -pi ...` and a `python3 - ...` (stdin script)
through. The hook also exited 0 (allow) when it could not parse its payload, and its patterns only matched an
interpreter at the start of a line or after `;&|(`.

**Change.**
- An unparseable or empty payload is refused (exit 2) with a message.
- Perl is refused in every form. Python is refused unless the whole command is one committed script under
  `docs/analysis-tools/` or `tools/` (optional `-I`, plain arguments, no extra lines, pipes, heredoc or chaining). The
  interpreter is found anywhere in the command (`env python3`, `xargs python3`, a later line), for Bash and PowerShell payloads alike.
- Tests: `.claude/hooks/guard-shell.tests.ps1` (`powershell -NoProfile -File .claude/hooks/guard-shell.tests.ps1`) covers both
  escapes, the allowed forms and the fail-closed cases.

**Outcome.** Tests pass; git, dotnet, Godot launch, Copy-Item and the committed-script forms still pass.
