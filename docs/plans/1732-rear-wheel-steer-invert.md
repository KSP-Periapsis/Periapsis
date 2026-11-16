# 1732-rear-wheel-steer-invert.md — Rear wheels of a rover steer opposite to the front again; symmetry pairs share steering

**Status:** DONE in branch `1732-rear-wheel-steer-invert` (2026-11-16), not yet merged.
**Branch:** `1732-rear-wheel-steer-invert`
**Fixes:** owner report 2026-11-16, main, no mods: the stock rover "Crater Crawler" no longer inverts steering on the wheels behind its centre of mass. Owner addition the same day: toggling a wheel's steering on or off, or its direction, applies to its symmetry counterparts (radial 2x or mirror), as the original game's symmetry tweakables do.

## Goal

A steerable wheel behind the centre of mass steers opposite to the command, so a four-wheel rover turns about its middle.
Wheels of one symmetry pair (the two sides of a Mirror or Radial copy) take the same steering setting, changed together.

## Problem

Two separate things.

### 1. The rear wheels never inverted

`ContactElement.SteerSign` is `WheelSteering.Resolve(enabled, invert, foot, autoAdjust, reference)`, where `foot` is the
wheel's position along the vessel's *nose* and `reference` is the midpoint of the wheelbase. A wheel with `foot < reference`
gets `-sign` when `autoSteeringAdjust` is on.

The nose was `ControlFrame.Rotate(Vec3.UnitZ)`: the control part's forward (plan 089, `ControlFrames`). For a plane that is
the nose. The Crater Crawler's command pod (`landerCabinSmall`, saved with rot identity) points its forward along body Z,
which is the rover's vertical. So the nose lies across the rover, every wheel sits on one nose line (measured: all ten
wheels at along-nose -1.001 m, reference -2.001 m), no wheel is behind the reference, and every wheel steers +1.

The rover's wheelbase runs along body Y (the wheels roll along -Y, the contact model's own fallback for a wheel whose
suspension runs along body Z, `GroundContactDynamics` / `BuildContactElements`).

### Breaking commit

`85bca573` (plan 227, 2026-10-14, "per-wheel steering mode Auto/Normal/Inverted/Off; wheel steering sign fixed") moved the
ahead/behind test from the wheel's own rolling direction (body +Z projected off the wheel's suspension axis, falling back
to body -Y; `Dot(anchor, forward) < 0`) to the control-frame nose. Before it the rover's wheels rolled along -Y and the
rear ones inverted; after it they could not. The plane case the nose was introduced for (an SPH plane whose nose is body
-Y) still holds, because the wheels of a plane roll along its nose too.

Checked and ruled out as the cause:
- Plan 807 (`23935e3e`, rear wheel default off) and plan 808 (`033b6818`, steering default at placement): the Crater
  Crawler saves `steeringEnabled = True` on all ten wheels, so the default does not apply; the sign was already 1 for every
  wheel at `bfab9776` (plan 228), before 807.
- Plan 638 (flip conjugation) and plan 708: the craft has no `mir` on the wheels that matters here; the rover fails the
  same way with the pure rule.
- The craft's `steeringInvert` is `False` on every wheel and `autoSteeringAdjust` is `true` in the part config
  (`roverWheelTR-2L.cfg`), so the flags are correct; the axis was wrong.

The regression test fails on `main` (`ahead 10, behind 0`) and at `bfab9776` with the same result. Running the test at
`85bca573^` was not possible (the test uses the plan 228 API); the breaking commit is identified by the code history
(the nose is the only thing the wheels' sign reads, and 227 introduced it), not by a run at that commit.

### 2. A symmetry pair did not share its steering setting

`SetWheelSteering` changed one part instance id. The craft's symmetry sets (`sym` links, `EditorAssemblyDraft` groups) were
not in flight at all: `CraftAssemblyPart` had no symmetry field, so a flight never knew which wheels were counterparts.

## Solution

1. **Axis.** `WheelSteering.SteerAxis(nose, wheelPositionsBody)`: the control nose when the steerable non-leg wheels spread
   along it (at least `SingleAxleSpreadMetres`), else body -Y when they spread along that, else the nose (all ahead, as
   before). `DemoFreePlaySession.WheelSteerAxis(vessel)` computes it from the vessel's wheel parts relative to the centre
   of mass. `WheelFootAlongNose` and the contact rebuild (`RebuildContactElements`) use it instead of the nose alone.
   The SPH plane tests (`WheelSteering228Tests`) are unchanged: a plane's wheels spread along its nose, so the nose is kept.
2. **Symmetry in flight.** `CraftAssemblyPart.SymmetryGroupId` (null for a part with no counterpart). Set from the craft
   file's `sym` links by `CraftSymmetryGroups.Of` (transitive closure, id `sym<n>`), from the editor draft entry
   (`EditorAssemblyDraft`, its `SymmetryGroupId`), and carried by every copy site (`BodyFramePartList`, `DockingMagnet`,
   the session's body-frame part list). Saved as a `symmetryGroup` key on each part in the flight save (`World`) and read
   back (`FlightSave`), so a loaded craft keeps its pairs.
3. **Fan-out.** `SetWheelSteering` sets `enabled` and `inverted` on the wheel and on every steerable wheel of its
   symmetry set (`SteeringCounterparts`). The toggles (`ToggleWheelSteeringEnabled`, `ToggleWheelSteerDirection`) go through
   it, so one click reaches the counterparts.

## Acceptance

- `RearWheelSteerTests.Crater_Crawler_wheels_ahead_and_behind_the_centre_of_mass_steer_opposite_ways` (install-backed):
  front wheels sign +1, rear wheels sign -1 on the stock Crater Crawler. Fails before the fix (`ahead 10, behind 0`), passes after.
- `RearWheelSteerTests.A_steering_setting_on_one_wheel_of_a_symmetry_pair_reaches_its_counterpart`: toggling one
  wheel's direction and enabled state changes its symmetry counterparts and no other wheel.
- `WheelSteering228Tests` (plane and rule tables) unchanged and passing.
- Quick tier: see the task doc's hand-back for the counts.
- Harness: see the task doc's hand-back.

## Not done here

- The Crater Crawler's real front and rear are not checked against the original game's behaviour by a run; the
  direction of the ahead/behind split follows the body -Y convention the contact model already used before plan 227.
