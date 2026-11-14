# Plan 1674: camera and tracking harness scenarios fail at their pad and runway steps

**Status:** done. **Fixes:** harness drift only; no game bug.

## Problem

On clean `origin/main` (c805e280) two Godot harness scenarios exited 1:

- `-harness camera`: the right-drags on the pad and runway steps turned the camera by 0 degrees (expected -28.648 yaw, +11.459 pitch), and "runway: the craft must stand landed in flight".
- `-harness tracking`: "timed out waiting for the flight from the pad click" (the last step, after the station is left).

## Diagnosis

- **Drag reads 0.** The scenario pushed the drag at the window centre plus 120 px down. At the default harness window (1152x648) that point is the navball's mode chip (`NavballView`'s `PanelContainer`, "SURFACE" on the pad, "ROVER" on the runway, rect (571, 444) 75x23, `MouseFilter.Stop`; clickable since plan 1515). The GUI took the press, so `OrbitCamera._UnhandledInput` never saw it: a temporary print showed `_Input` received the right press in flight but `_UnhandledInput` did not, while in the hub (no navball) it got both. The hub drag kept passing. A player whose drag starts on the chip gets the chip, which is correct UI behaviour.
- **Runway "not landed".** The runway craft was landed (`landed: true` in the report); the check also required `VesselCount == 1`, but the Kerbal X launched on the pad earlier in the same run is still in the world, so the count is 2. A launch clears only its own site.
- **Tracking timeout.** Plan 1608 made a hub pad click always open the craft list (it no longer resumes the flight). `HubCheck` was updated then; `TrackingCheck`'s last step still waited for the flight after a pad click.

## Change

- `godot/Scripts/Harness/Hub/CameraInputCheck.cs`: the drag starts 120 px above the centre (open sky); the scenario lists every visible control that would take a press there (`DragStartBlockers`) and fails if there is one, so a HUD element moving under it is named instead of reading as a camera fault. The flight check expects 1 vessel on the pad step and 2 on the runway step and reports `<where>VesselCount`.
- `godot/Scripts/Harness/Tracking/TrackingCheck.cs`: after the station, a pad click must open the craft list and stay in the hub (`padClickOpensCraftList`); the list is cancelled and the hub's Resume flight button must resume the flight (`flightResumedFromHub`), as `HubCheck` does since plan 1608.

## Outcome

- `-harness camera` (1152x648, `--max-fps 30`, Dummy audio, temp saves/settings): exit 0, 0 failures; drag yaw -28.648 in hub, pad and runway.
- `-harness tracking --resolution 1600x900`: exit 0, 0 failures; `padClickOpensCraftList` true, `flightResumedFromHub` true.
- Godot build `--no-incremental`: 0 warnings. Quick tier: Data 1,346 of 1,346 passed; Sim 6,086 passed, 6 failed of 6,093 (1 skipped). The 6 failures are all `ChuteWobble329Tests` (three `Broadside_deploy_peaks_stay_low_and_settle`, three `Aligned_deploy_swings_once_and_settles` cases); this branch changes only two Godot harness files, which the Sim tests do not build, so they fail on `origin/main` c805e280 as well and are not this plan's.
- The backlog stub `tracking-pad-click-timeout.md` named in the request does not exist on `origin/main`; nothing to delete.
