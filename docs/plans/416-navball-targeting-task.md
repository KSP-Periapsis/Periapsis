# 414 - task: navball marker fix, targeting, burn bands' order

Implementation order (done, in this branch):

1. Reproduce the flip in a test (`NavballTargeting414Tests`: a transfer 6,000 km out, speed scaled 1.00 to 0.80) and in the harness (`navballarc`, also on a baseline worktree of `origin/main`); `SpaceBoundary.UseRadialCameraUp` gets the ceiling; the whole-arc marker and hold tests.
2. Targeting in the sim: `DemoFreePlaySession.Target.cs` (body target, relative motion, target-view auto switch, closest approach cache, saved key), `TargetApproach`, `NavReference` target-relative prograde, HUD snapshot fields, `HudText.TargetReadout`, `WorldVessel.Target` and the save key `PERIAPSIS_TARGET`, `TrackingStationRules.Target`, `SuggestedTransferTarget`, the Docking tool's words for a body.
3. Targeting in the Godot head: `TargetMenu` and `TargetReadout` (HUD), the vessel popup on a right click on another craft, the map (`MapView.Target.cs`: other vessels' dots, target colours, the target vessel's orbit, closest-approach markers, click and path pick), the tracking station's buttons, the Transfer panel following the target.
4. Burn bands: `BurnBandLayout` (strip and arc), `BurnBar.StripSegments`, `NavballView.BurnArcSegments`.
5. Tests, harness scenarios (`navballarc`, `targeting`, `burnbands`, the map's `PERIAPSIS_MAP_PHASE=targeting`), pictures, README and project plan.

Acceptance: the tests named in the plan's Verification pass; `dotnet test Periapsis.sln` prints two `Passed!` lines; `sim/` builds for all targets and `godot/` builds; the four harness runs exit 0.
