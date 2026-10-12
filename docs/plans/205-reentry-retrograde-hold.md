# 205-reentry-retrograde-hold.md — Re-entry under retrograde hold, against the reference

**Status:** DONE (2026-10-12). No sim change. The harness gains `SetStabilityHoldMode`.
**Branch:** `205-reentry-retrograde-hold`
**Fixes:** known-bugs "Re-entry attitude drifts off retrograde under stability assist". The reference pass used
retrograde hold (owner, and `OBS-2026-10-12-round3-reconstruction` 2a), not plain stability; plan 202 compared it with
our plain hold.

## Verification (live)

Bare pod + FL-T400 + LV-T30 (`unity/Temp/bare-stack.craft`), `PlaceOnReentry(70000, 3008, -10.65)`,
`SetStabilityAssist(true)`, `SetStabilityHoldMode("Retrograde")`, `ReentryRun(160, 0.02, 0, 1, 10)`: nose-vs-retrograde
**0° (under 0.5°) at every 10 s trace for 150 s**, spin 0.002 rad/s, through the ~20° path turn. Reference: ≤ 0.6°.

## Assist off (reference 2b)

The reference stack is also unstable engine-first with SAS off (`OBS-2026-10-12-unshielded-reentry-reconstruction` §5):
8.3° at 25 s, 27° at 30 s, broadside ~36 s, nose-first 42 s, then swings ±95–120° about nose-first for the rest of the
pass. Ours (plan 202): 9° at 20 s, 81° at 30 s, then swings through broadside and nose-first (153°, 46°, 168°, 58°, ...).
Same behaviour, ours turning ~5 s earlier, so no entry is kept for it.
