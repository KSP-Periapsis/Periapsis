# 202-reentry-attitude-drift.md — Why the engine-first stack leaves retrograde under stability assist

**Status:** DONE (2026-10-12), no code change. The drift is measured and explained on our side, but the reference's
assist mode is ambiguous, so no rule is chosen. The known-bugs entry now lists what to ask the researcher.
**Branch:** `202-reentry-attitude-drift`
**Updates:** known-bugs "Re-entry attitude drifts off retrograde under stability assist".

## Measurements (Unity MCP + `PeriapsisHarness`, live)

Craft: `unity/Temp/stack-reentry.craft` without its legs and panels (pod + FL-T400 + LV-T30, the reference's parts).
`PlaceOnReentry(70000, 3008, -10.65)` (surface speed), `ReentryRun(160, 0.02, 0, 1, 10)`.

| | 10 s | 30 s | 70 s | 150 s | spin |
|---|---|---|---|---|---|
| Assist on | 1° | 4° | 10° | 20° | 0.000 rad/s |
| Assist off | 2° | 81° | 58° | 82° | up to 0.27 rad/s (tumbling) |
| Reference (assist on) | 0.6° | 0.4° | 0.0° | — | — |

`PitchMomentBreakdown` at 55 km, 3,040 m/s, assist off: the moment drives the stack away from engine-first and grows
with the angle (−12 N·m at 0.8°, −303 N·m at 46° off). The engine's cube term dominates.

## Outcome

Our assist is a pure inertial hold, and our aero makes engine-first unstable. The reference stayed on retrograde at
q ≈ 0.1 kPa, which a plain hold cannot do. The likely explanation is that its assist was in a direction-hold mode,
but that needs confirming before we change a hold or an aero moment. Researcher requests (a) SAS mode and (b) an
assist-off pass are in known-bugs.
