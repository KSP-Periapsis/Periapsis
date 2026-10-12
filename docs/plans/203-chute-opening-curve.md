# 203-chute-opening-curve.md — Does a non-linear opening curve fit both chute references?

**Status:** DONE (2026-10-12). The behaviour is unchanged (blend stays linear). The harness gains a peak-deceleration
readout and an exponent setting for the opening sweep.
**Branch:** `203-chute-opening-curve`
**Updates:** known-bugs "Main chute full-open jolt", now "Chute full-opening profile". Its 29.7 g figure was stale; the
large chute now peaks at 6.15 g deceleration.

## Changes

- `sim/Aero/DragCubeBlend.cs`: the semi → deployed blend weight is `fraction ^ FullOpeningExponent`. The property is
  settable and defaults to 1, so behaviour is identical.
- `PeriapsisHarness.ChuteDescentReport`: reports peak step-to-step deceleration above 20 m radar altitude.
  `SetChuteOpeningExponent(e)` sets the exponent for a sweep.

## Verification (live, Unity MCP + harness)

| Exponent | `parachuteSingle` peak / when / speed | `parachuteLarge` peak |
|---|---|---|
| 1 (linear) | 7.25 g / 1.0 s / 106 m/s | 6.15 g |
| 3 | 4.38 g / 4.0 s / 89.5 m/s | 3.31 g |
| 4.5 | 4.77 g / 5.3 s / 84 m/s | — |
| Reference | 6.9 g felt / 3.4 s / 87 m/s (`[P]`) | ~11.25 g felt (shipped, needle) |

Landing speeds are unchanged (6.70 / 4.86 m/s). `dotnet test Periapsis.sln` is green.

## Outcome

Exponent 3 reproduces the single chute's timing, but it moves the large chute away from its shipped reading. Changing
the curve needs a logged shipped-game `parachuteLarge` opening first (known-bugs).
