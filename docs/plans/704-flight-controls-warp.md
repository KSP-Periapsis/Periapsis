# 704 - Flight controls and warp: plane layout by launch site, modifier-only refusal, warp ladder top

**Status:** DONE (2026-10-28). The plane layout rule below was replaced by plan 708 (vessel type only).
**Fixes:** known-bugs entries "Flight: landing gear makes a rocket fly as a plane (east/west on Q/E)", "Flight: a modifier key alone shows 'partial control only' without signal", "Time warp capped at 1000x high above the home planet" (all deleted from the list).

## Causes
1. **Plane layout.** `PrimaryIsPlane` decided from the parts only (a jet engine and no powered wheels, or vessel type Plane). A pad rocket with a jet (or a rover with unpowered gear and an air-breather) swapped A/D with Q/E. Parts cannot decide: an SSTO plane carries rocket engines, a rocket may carry gear or jets.
2. **Modifier refusal.** `ApplyNetworkGate` counted the throttle-down key (Ctrl) as a throttle command; AltGr is Ctrl+Alt on Windows, so it posted "partial control only".
3. **Warp cap.** The player ladder `TimeWarp.Steps` ended at 1000x; the body limits (home planet 240 km for 1000x, 480 km and 600 km for 10000x and 100000x) were never the cause. A node stop, thrust or transmission do not hold the cap (the node stop returns 1x once, not 1000x).

## Change
- `PlaneControlLayoutRules.IsPlane(..., bool? launchedFromRunway)`: type Plane wins; else the launch site decides (runway = plane, pad or any other surface site = rocket); unknown site (old save) falls back to the parts. `PrimaryIsPlane` passes the saved launch site.
- `ControlRules.RampKeyIsDeliberate`: Ctrl with Alt held (AltGr) is not a throttle-down press for the refusal message.
- `TimeWarp.Steps` gains 10000 and 100000 (the install's top rates); each body's altitude limits still decide where they open.

## Tests
`FlightControlsWarp704Tests` (new), `TimeWarpTests`, `FlightInputRulesTests`, `Plan436Tests`, `TimeOfDayLoad366Tests` (the last four updated for the longer ladder).
