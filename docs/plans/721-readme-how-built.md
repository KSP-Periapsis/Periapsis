# 721 - README: how this is built

**Goal.** Reassure readers who are sceptical of AI-assisted software, with claims the repository can back.

**Change.** A "How this is built" section in `README.md` before "Contributing": AI assistance stated openly with
the owner as accountable reviewer; the plan-first, reviewed, squash-merged process and its hooks; verification
(test count, install-backed tests, harness scenarios, known-bugs list); clean-room provenance and confidence
labels; what the game does on the player's machine; Dependabot.

**Checked against the repo.**
- No HTTP client or telemetry code in `sim/`, `data/`, `godot/` (the only outbound action is the bug-report button
  opening a prefilled GitHub issue address in the browser, paths scrubbed).
- Plan 718 (update check, release checksums) is not on `origin/main`, so both are phrased as planned.
- Test count: roughly 5,800 `[Fact]`/`[Theory]` attributes in `tests/`.

**Follow-up.** When plan 718 lands, replace the two "planned" bullets with the real behaviour.
