# 125-airbrakes-and-deflection-drag.md — Airbrakes brake; deflected surfaces drag

**Status:** DONE (2026-10-10). Airbrakes deploy on the brake input and drag through their deflection cubes; every
control surface flies its deflection cube blend. Airbrake roll authority (`ctrlRangeFactor`) is out of scope.
**Branch:** `125-airbrakes-and-deflection-drag`
**Narrows:** backlog `deployed-drag-cubes.md` (control-surface deflection states).

## Goal

1. The airbrake part deploys when the player brakes, and slows the craft through drag.
2. Every control surface flies the drag cube of its current deflection, blended between `neutral` and
   `fullDeflectionPos` / `fullDeflectionNeg`, as gear and panels fly their deploy state since plan 111.

## Problem

- **The airbrake does nothing.** `airbrake1` carries `ModuleAeroSurface`, the only one in the corpus. Its keys:
  - `deflectionLiftCoeff = 0.38`, `ctrlSurfaceRange = 70`, `ctrlRangeFactor = 0.2`, `ctrlSurfaceArea = 1`,
    `actuatorSpeed = 20`;
  - `transformName = Flap`, `defaultActionGroup = Brakes`, `liftingSurfaceCurve = SpeedBrake`,
    `ignorePitch = true`, `ignoreYaw = true`.

  Plan 112 reads `ModuleControlSurface` only, so the airbrake is a static part.
- **Its cubes describe deflection.** `PartDatabase.cfg` gives it `neutral`, `fullDeflectionPos` and
  `fullDeflectionNeg` cubes. Deflected, the Y face pair grows from 0.107 to 1.338 m² (×12.5). The deflection cube is
  the data-driven source of the brake's drag.
- **The `SpeedBrake` lift curve set is a poor source on its own.** Lift is 0, and its drag is scaled by
  `liftDragMultiplier` (0.015) in `LiftingSurfaceSampler`. At 90 m/s that gives ~60 N for this part, because the
  lifting-surface unit scale is open (known-bugs, plan 049). The cube path does not depend on that.
- **No control surface flies its deflection cube.** Plan 112 deflects them through the lift sampler only. The
  deployed-drag-cubes stub lists "control-surface deflection" as open.

## Solution

1. **Data.**
   - `LiftingSurfaceData` also turns `ModuleAeroSurface` into a control-surface entry, with the same keys as
     `ModuleControlSurface` plus `IsAirbrake = true`.
   - Its curve set is read from `liftingSurfaceCurve`; this applies to control surfaces as well, if any name one. The
     `ignorePitch` / `ignoreYaw` / `ignoreRoll` flags are read too.
   - Corpus test: 1 airbrake entry with these values; the 15 control surfaces are unchanged.
2. **Airbrake deflection.**
   - While the brake input is on (the existing `FlightControls.Brake`), an airbrake's target deflection is
     +`ctrlSurfaceRange`; otherwise 0. It moves at `actuatorSpeed`.
   - It does not take part in pitch, yaw or roll control: those are ignored by its flags, and roll authority from
     `ctrlRangeFactor` is out of scope [H].
3. **Deflection cubes.** For every control surface and airbrake with `neutral` / `fullDeflectionPos` /
   `fullDeflectionNeg` cubes, the cube flown is the blend at fraction `|δ| / range`: toward `fullDeflectionPos` for
   δ > 0 and `fullDeflectionNeg` for δ < 0. It goes through plan 111's `DeployCubeOverrides` / `DragCubeBlend`. Which
   sign maps to which cube is [H]; check it against the cube data, since the Pos and Neg Z-faces differ in sign of
   their centre.
4. **Lift path.** The airbrake's lifting-surface sample with `SpeedBrake` stays as it is (lift 0, small induced
   drag); the cube carries the braking.

## Verification

- Sim tests:
  - the airbrake entry parses;
  - brake on deflects it to 70° at 20°/s, brake off returns it;
  - its drag at 100 m/s is several times its neutral drag (state the factor);
  - an elevon at full deflection flies its deflection cube;
  - no deflection gives the plan 112 drag exactly.
- Live: stock `Mallard` (2 airbrakes), or another stock craft with them.
  - On the runway at speed (or in flight at 150 m/s), `DescribeAero` drag with brakes off and on.
  - Deceleration with brakes over 5 s, compared with wheel brakes alone if on the ground.

## Outcome

- **Data.** `ModuleAeroSurface` parses into a control-surface entry: `IsAirbrake`, the ignore flags, the curve from
  `liftingSurfaceCurve`. Corpus: 1 of 1 (`airbrake1`). All 16 surface parts carry the three deflection cubes with
  `neutral` first.
- **Deflection.** An airbrake targets +range while `Brake > 0.5` (the wheels' threshold), at `actuatorSpeed`. It is
  excluded from steering, and the control law ignores airbrake-only authority.
- **Cubes.** `DragCubeBlend.ForDeflection` blends `neutral` toward `fullDeflectionPos` for δ ≥ 0, else `Neg`, at
  |δ|/range. It is merged into `CubeOverrides` in `FlightSession` after the surfaces advance.
  - At neutral there is no override, so plan 112's drag is bit-identical.
  - Sign [P]: +δ moves the trailing edge toward assembly −Z, and `fullDeflectionPos` has its centre at −Z on 13 of 15
    control surfaces.
  - A deflected elevon can drag *less* than at neutral (the shipped cubes shrink its broad face): `elevon2` at
    100 m/s gives 3,605 N neutral and 2,913 / 2,927 N deflected.
- **Tests.** 10 new.
  - `airbrake1` at 100 m/s: neutral 209 N, full 5,472 N (×26).
  - 4 s from 150 m/s: 145.5 m/s with brakes off, 139.0 m/s with brakes on.
  - One whitelist test gained `SpeedBrake`; no flight test moved.
  - `dotnet test`: Data 715, Sim 1967.
- **Live, stock Mallard.** The brake input deploys both airbrakes to 70.0° with cube blend +1.00, and `DescribeAero`
  shows it.
  - A deceleration comparison was not achieved: the Mallard did not move on one staging press, and `PlaceOnReentry`
    "prograde" left the plane tumbling (pitch 76°, roll 90°). Both runs fell 150 → 77 m/s, differing by 0.3 m/s,
    which is noise under the tumble.
  - The deceleration evidence is the sim test.
