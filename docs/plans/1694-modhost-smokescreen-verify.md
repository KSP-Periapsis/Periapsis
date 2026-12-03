# 1694: SmokeScreen plume in the editor part sweep, verified and fixed

Branch `1694-smokescreen-verify` from `origin/experimental-native-modssupport` (ADR-020, experimental branch only). Follows plan 1690, whose
Not done item was the harness screenshot of the VS1's particles in the head. Task doc: `1694-modhost-smokescreen-verify-task.md`.

## Goal
Run the owner's check from plan 1690 (`-harness editor-part-mods -mods-part-sweep 1`) on a double-precision Godot build, read
`particlesThrottled` and `partsweep-throttle.png`, and fix what stops the smoke from showing. Move the stack-fed test's craft folder under the
test run folder and delete it after the test.

## Findings
- **The sweep showed no smoke [C, measured].** First run: `particlesThrottled` 0, `thrustingThrottled` false, the VS1 `Engine: 0 / 100 kN [active]`,
  and the feed tank full before and after the throttle step (LiquidFuel 180, Oxidizer 220). The picture showed no plume.
- **Cause: the throttle set by the harness lasted one frame [C].** `FlightInput` (the head) writes the throttle from its own state every frame, so a
  `SetControls(Throttle = 1)` in the harness is overwritten by the next frame. The sweep's record three seconds later reads throttle 0
  (`stackFedThrottled`). The aero-fly check already holds its controls with the `Flight.ScriptedControls` hook; the throttle step now does too.
- **Fixed: the throttle step holds throttle 1.0 and one stage press through the hook, then releases it after the picture
  (`EditorCheck.ModParts.cs`).** Measured after the fix: `particlesThrottled` 223 (0 before), the VS1 at 99,645 of 100,000 N, the tank draining
  (LiquidFuel 180 to 174,943 and falling; Oxidizer 220 to 213.82), HUD thrust/weight 1.60. `partsweep-throttle.png` shows the white plume rising
  behind the pad on the right. Part windows the sweep left open cover part of the view.
- **Ruled out for the test craft [C].** A temporary modhost experiment (removed before the commit) burned the stack-fed VS1 (output 0.871,
  thrusting) under every variant tried: a VTOL toggle first (angle 90), the probe core instead of the Mk1 pod, the window's Activate press before the
  stage press, and no `istg` (the sweep's parts are unstaged). A sweep with only the VS1 in the craft also showed no thrust before the hook fix, which
  is the same cause, not a craft difference.
- **Open: `thrustingThrottled` reads false in the fixed run** while the VS1 reads 99.6 kN and the craft reads landed on the pad. Not investigated;
  the particle count and the engine's own thrust are the evidence used here.
- **Not related to the fix, recorded for the owner.** The fixed sweep reports `modExceptions` 0 (plan 1687 recorded 704, 703 of them the magnetometer
  overflow). Not investigated.

## Design
- `godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs`: the throttle step uses `Flight.ScriptedControls` (throttle 1.0, stage on the first frame)
  and clears it after the picture; `StackFedState` writes the stack-fed engines and their feed tank into the report before and after the throttle
  (session throttle and flags, the part's window state, the engine's active, flamed-out and thrust values).
- `modhost/Tests/SmokeScreenEffectsTests.cs`: the stack-fed test's craft folder is `periapsis-1690-vs1-<guid>` under `CorpusCopy.RunRoot`
  (`C:\tmp\periapsis-tests\run-<pid>-<id>`, the modhost test base; the modhost project does not reference `TestTemp`), added to a list and deleted in
  `Dispose`. `Path.GetTempPath` stays in the other SmokeScreen and modhost tests (plan 1631's jet pod test writes there too; not changed here).

## Outcome (2026-11-15)
- Sweep (`-mods-part-sweep 1`, the 1687 mod list, a temp install copy, `--max-fps 30`, `--audio-driver Dummy`, `PERIAPSIS_QUALITY=0`, fresh saves,
  `-sun-elevation 70`): passed, 13 parts swept, `leftInQueue` 0, `particlesThrottled` 223, smoke visible in `partsweep-throttle.png`.
- `SmokeScreenEffectsTests`: 2 passed (jet pod and stack-fed VS1), no craft folder left in `C:\tmp\periapsis-tests`.
- Godot head `--no-incremental` build: see the task doc for the warning count.

## Not done
- The fixed sweep's `thrustingThrottled` false reading is unexplained (above).
- The plume's flame is not separately confirmed in the picture; the screenshot shows the smoke cloud. The engine's own thrust (99.6 kN) and the drain
  show the burn.
- The sweep's part windows stay open over the view when the throttle picture is taken; a clean picture needs them closed first.
- `Path.GetTempPath` in the other SmokeScreen and modhost tests (plan 1631 and others) is not moved to the test base.
