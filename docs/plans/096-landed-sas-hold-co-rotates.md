# 096-landed-sas-hold-co-rotates.md — A landed craft's stability hold turns with the ground

**Status:** DONE (2026-10-09). The stability hold co-rotates with the body on landed and clamped paths.
**Branch:** `096-landed-tilt`
**Fixes:** known-bugs "Release leaves a few centimetres of tilt".

## Goal

A rocket released from its clamps at zero throttle stands still on the pad. A craft resting on the ground with
stability assist on does not slowly lean over.

## Problem

Measured live, stock `Kerbal X` on the pad, zero throttle, `PeriapsisHarness.ReleaseReport` then `SettleReport(20)`:

| Stability assist | roll at 3 s | at 10 s | at 20 s |
|---|---|---|---|
| on | 0.38° | 0.76° | 0.92°, still rising |
| off | 0.00° | 0.00° | 0.00° (10 s run) |

The nose moved 0.18–0.21 m sideways (plan 095 `PartJumpReport`). The tilt is the stability hold:

- In hold-current mode, `MaintainHoldAttitude` keeps `_holdAttitude`, an **inertial** orientation. It is set once,
  and again only when the player steers.
- A landed or clamped craft co-rotates with the body. `CarryAttitude` turns `_attitude` and `_controls.Attitude` by
  the body's spin every landed step. `HoldClampedPose` pins the attitude body-fixed. Neither turns `_holdAttitude`.
- So the hold falls behind the craft at the body's spin rate (0.0167°/s for the home body). While clamped nothing
  can move, and the error grows: about 0.8° over the ~50 s the harness sat on the pad. At release the reaction wheels
  pull the craft toward the stale target (the fast early part of the curve), then keep chasing the target, which
  falls further behind.

## Solution

- `CarryAttitude` turns `_holdAttitude` by the same spin it applies to the attitude. Directional holds are recomputed
  every step, so turning them as well is harmless.
- `HoldClampedPose` re-seats `_holdAttitude` to the held orientation whenever it pins the craft, so the hold at
  release is the craft's own attitude.
- No change to flight: `CarryAttitude` only runs on landed and pinned paths.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | `CarryAttitude` carries the hold |
| `sim/Presentation/DemoFreePlaySession.Clamp.cs` | Modify | Clamped hold re-seats the hold |
| `tests/Periapsis.Sim.Tests/LandedHold096Tests.cs` | New | Regression tests |

## Verification

- **Unit (sim).** On a pad craft with attitude dynamics and reaction wheels, stability assist on: hold the craft
  clamped 60 s, release at zero throttle, step 20 s. Its attitude relative to the body-fixed frame changes by
  < 0.01°. Without the fix the same test shows > 0.5° (check that the test fails first). Also: a landed craft (no
  clamps) with SAS on, 120 s, < 0.01°.
- **Live.** `ReleaseReport` + `SettleReport(20)` with stability assist on: roll stays below 0.02°.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| A landed rover steering with SAS on | Low | Steering re-seats the hold to the current attitude, as today |

## Outcome

- Tests (`LandedHold096Tests`): released `Kerbal X` 20 s after release 1.317° unfixed → 0.000°; landed toy craft 120 s
  1.995° → 0.000°. `dotnet test`: Data 698/698, Sim 1783/1783.
- Live, stock `Kerbal X`, stability assist on, `ReleaseReport` + `SettleReport(20)`: roll 0.00° at 3 s and 20 s (was
  0.38° and 0.92°).
- Fixture trap found: `TestCraftHelper.TestBodiesText`'s body has no rotation period, so `CarryAttitude` never runs
  and a landed-attitude test passes on broken code. The 096 tests use their own spinning body; `AGENTS.md`
  "Writing a flight test" now says so.
