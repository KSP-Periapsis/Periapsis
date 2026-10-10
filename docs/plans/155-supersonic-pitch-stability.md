# 155-supersonic-pitch-stability.md — why planes pitch down and tumble above Mach 1

**Status:** DONE as instrument + diagnosis (2026-10-10). No sim change: the airframe is stable; the tumble was gear-down trim and the harness autopilot. A flight-path autopilot is the follow-up.
**Branch:** `155-supersonic-pitch-stability`
**Fixes (target):** known-bugs "Planes pitch down and tumble above about Mach 1".

## Why

See the known-bugs entry: stock `Aeris 4A` holds at 330 m/s (3 km, no input) and tumbles nose-down at 360+ m/s,
with or without plan 154's rule. `Physics.cfg` shows the transonic jump: `DRAG_TIP` 1.19 → 2.83 and
`DRAG_MULTIPLIER` 0.5 → 1.3 between Mach 0.85 and 1.1, while `liftMach` is already down to 0.125 at Mach 1. Nose
drag acting ahead of the CoM is destabilising at any AoA; the tail's restoring lift scales with `liftMach`. Which
term actually wins has to be measured, per part.

## Block 1 — instrument (harness + breakdown)

- `PartAeroBreakdown` gains `CubeTorque` and `SurfaceTorque` (Vec3, the same frame and the same about-CoM moment
  `VesselAeroSampler.Sample` adds to `dragTorque`/`liftTorque` for that part; zero when absent). Appended with
  defaults so existing constructions compile.
- Harness `PlaceAtAngleOfAttack(altitudeMetres, speedMetresPerSecond, aoaDegrees)`: as `PlaceOnReentry(..., 0,
  "prograde")`, then the attitude pitched nose-up by `aoaDegrees` about the control frame's pitch axis.
- Harness `PitchMomentBreakdown(top = 12)`: from the last captured breakdown, per part the pitch component (control
  frame X; sign: + = nose up) of cube torque, surface torque, and their sum; sorted by |sum|; totals per kind and the
  net. Requires `SetDragBreakdown(true)` and one step, like `DragBreakdown`.
- Measure `Aeris 4A` at 3 km, AoA +2° and −2°, speeds 300, 340, 380, 420 m/s: net pitch moment and the top parts.
  Stable means the moment opposes the AoA (negative at +2°). Record the table here.

## Block 1 result (`Aeris 4A`, 3 km, throttle 0, `PitchMomentBreakdown` after one 0.02 s step; nose-up +, N·m)

Gear **down** (as launched from the runway):

| v (m/s) | net at +2° | net at −2° | 3 × `SmallGearBay` cube | tail/wing surfaces |
|---|---|---|---|---|
| 300 | −7,816 | −14,023 | −30,500 / −34,169 | ≈ +17,600 |
| 340 | −71,011 | −82,151 | −99,602 / −103,304 | ≈ +18,400 |
| 380 | −114,348 | −127,458 | −146,855 / −149,538 | ≈ +18,900 |
| 420 | −142,851 | −158,016 | −177,313 / −180,011 | ≈ +18,400 |

The moment hardly depends on the sign of AoA: it is a **nose-down trim moment from the deployed gear's cube drag**
(acting below the CoM), growing ×6 from 300 to 420 m/s through `DRAG_TIP`/`DRAG_MULTIPLIER`/`DRAG_CD_POWER` (the gear
faces have Cd 1.19–1.77, which `DRAG_CD_POWER` amplifies while it shrinks the fuselage's Cd < 1 faces). It
overpowers the elevators above ~Mach 1 → "tumble".

Gear **up** (`ExecutePartAction(.., "ToggleGear")`): net at +2° is **−68,013** (340 m/s) and **−93,039** (420 m/s),
restoring; placed at 360 and 420 m/s with no input the plane holds (AoA drifts +1.3 → +6.6° in 4 s as the path sags,
no divergence). Pitch response at 200 and 320 m/s to ±0.1 command: ±5.2–6.4° in 1.5 s, correct sign. **The airframe
is statically stable and controllable to at least 420 m/s with the gear up.**

## Why `ClimbReport` still crashes

`ClimbReport` holds the *nose attitude* at the target pitch. Since plan 154 the plane leaves the runway near 300 m/s;
15° of nose there is ~15° of AoA, many g, and the plane loops (pitch 19 → 86 → −35° in 4 s, gear raised at 5 m or
50 m alike). Before 154 the wing cubes' drag kept it slow and its AoA bounded. A first try at a flight-path-angle
controller with an 8° AoA limit flew worse (skimmed the runway to Mach 1, then oscillated) and was reverted: a
usable autopilot needs gain scheduling with dynamic pressure and is its own piece of work.

## Delivered

- `PartAeroBreakdown.CubeTorque`/`SurfaceTorque` (+ test that they sum to the sample's drag and lift torques).
- Harness `PlaceAtAngleOfAttack`, `PitchMomentBreakdown`, and `ClimbReport(..., raiseGearAt)` (default 0 = old
  behaviour; > 0 toggles the gear once above that radar height).
