# 1528 — Agent-count guard counts the agents that really run

**Status:** done. **Owner:** "Can we write a better guard, that checks actual running subagents" and "you may modify the guard" (2026-11-07).

## Problem

`.claude/hooks/guard-agent-count.ps1` (plan of 2026-11-03) kept its own list: an entry on PreToolUse, the agent id on
PostToolUse, removal on SubagentStop, expiry after 3 hours. Two kinds of entries never left before the expiry:

- a launch refused by the permission check *after* the PreToolUse hook had counted it (no PostToolUse, no agent);
- an agent ended with `TaskStop` (no SubagentStop reaches the hook).

On 2026-11-07 two such entries held two of the three slots for hours while one agent really ran. Agents last about
20 minutes, so a 3-hour backstop made the guard mostly a blocker.

## Change

The guard keeps no state. On PreToolUse for `Agent` it reads Claude Code's own subagent records under the project's
transcript folder, for the calling session only (`<project>/<session>/` beside the payload's `transcript_path`; owner,
2026-11-07: each orchestrator session has its own limit of 3, a first version that counted every session was changed): `<session>/subagents/agent-<id>.meta.json` gets `"finished":true` when an agent ends, and
`agent-<id>.jsonl` is written on every step. An agent counts as running when its meta lacks `finished` and its log
was written in the last 30 minutes (a stopped agent never gets `finished` and drops out once quiet; 30 minutes
covers a long foreground test run). `post` and `stop` modes are kept as no-ops so the settings entries stay valid.
`PERIAPSIS_ALLOW_AGENTS` still raises the limit; an unparseable payload is still refused.

Not done: a `.sh` twin (the old guard had none either; Claude Code on this machine runs the `.ps1`). The record layout
is Claude Code's, not ours: if a version changes it, the guard allows (no folder, nothing counted), it does not block.

## Outcome

`guard-agent-count.tests.ps1`: 13 checks pass (running across sessions, finished frees a slot, a stopped agent
quiet 45 min frees a slot, a log without meta counts, override, fail-closed payload, no-op modes). Live run against
this session at 11:29 counted the running navball agent and the agent stopped at 11:09 (still inside its 30 minutes),
and not the nine finished ones.
