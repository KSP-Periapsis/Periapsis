# Task 1518: orchestrator reminder hooks

Implemented as described in `1518-orchestrator-hooks.md`.

- [x] `.claude/hooks/orchestrator-reminders.ps1` and `.sh` (modes usage, stop, prompt; advisory, fail open)
- [x] `.claude/settings.json`: PostToolUse (get_usage), SubagentStop, UserPromptSubmit entries
- [x] `.claude/hooks/orchestrator-reminders.tests.ps1` (ps1 and sh), passing
- [x] Notes in `docs/plans/orchestrator-guide.md` (section 2) and `AGENTS.md` (agent working rules)
- [ ] Not verified: the live event payloads of Claude Code (tool_response shape of `get_usage`); the parser matches text, so it tolerates a changed envelope.
