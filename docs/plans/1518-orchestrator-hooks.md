# Plan 1518: orchestrator reminder hooks

**Status:** done. **Branch:** 1518-orchestrator-hooks.

## Problem
The orchestrator forgets its recurring rules from `docs/plans/orchestrator-guide.md` (2026-11-06: stopped at 98 % of the weekly cap with 12 h left; context past 50 % without a hand-over). Prose did not hold; a hook that says the rule at the moment it applies does.

## Change
One script, `.claude/hooks/orchestrator-reminders.ps1` (with `.sh` twin, ADR-015), three modes, registered in `.claude/settings.json` beside the agent-count hook. All advisory: exit 0 always, no output on an unreadable payload or response.
1. **usage** (PostToolUse, matcher `mcp__ccd_session_mgmt__get_usage`): reads `plan.windows[]` (`5-hour limit`, `Weekly ... all models`, `percentUsed`) and `context.percentUsed` from the response (an object or a JSON string; matched by text, so a changed envelope still works) and returns `additionalContext` with a verdict per figure: weekly below the cap gives START (the limit only pauses an agent), at or over it "cap reached"; 5-hour at 80 % gives STOP; context at 50 % gives HAND OVER. The day's cap is `cap.txt` in the state folder (bare number, default 100, junk ignored).
2. **stop** (SubagentStop): "a slot is free; check get_usage and start the next queued task unless the owner said stop".
3. **prompt** (UserPromptSubmit): four reminder lines (budget to the last percent; hand over at 50 % context; no pull or build in the main checkout unless the owner asks; plain-language reports).

Orchestrator detection for 2 and 3: the usage mode drops `orchestrator-<session id>.marker` in the state folder (only an orchestrator calls `get_usage`), and the other modes print only when their session's marker exists. State folder: `PERIAPSIS_ORCH_DIR` or `<temp>/periapsis-orchestrator`. Costs: one stdin read and a file test per prompt.

## Limits
SubagentStop output is shown in the transcript, not injected into the model's context by every Claude Code version; the agent's completion notice is the primary signal, the line is a best-effort nudge. The first prompt before any `get_usage` carries no reminder (the guide's step 1 calls it at once).

## Tests
`.claude/hooks/orchestrator-reminders.tests.ps1` runs the ps1 and, when Git bash is found, the sh: verdicts for 82/98/52, a response given as a string, cap file (reached, under, junk), marker gating (silent before, 4 lines after, other session silent), garbage input silent with exit 0. All passed.
