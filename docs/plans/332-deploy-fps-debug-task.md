# 332 — Task: deploy preview and colliders, faster tracking, FPS counter, debug window

Read `docs/plans/332-deploy-fps-debug.md` for the architecture. Godot head; the Unity head is frozen (do not touch `unity/`).

## Blocks

1. **Sim rules** — `sim/Craft/DeployableBreakage.cs` (tolerance from `impactResistance`, `isBreakable = false` skips, cover spheres, air rule), `sim/Presentation/DemoFreePlaySession.Deployables.cs`
   (colliders into `GetVesselCollisionSpheres`, fragile impact tolerance into `BuildToleranceByInstanceId`, `BreakExtendedDeployables` called each physics step), `...Debug.cs`
   (`DebugSetCircularOrbit`, `DebugLandOnSurface`), `PanelTrackingState.TrackingSpeedMultiplier`, `PartWindowModel.EditorStartsExtended`.
2. **Settings data** — `GodotGraphicsSettings.ShowFps` / `FpsCorner` with `With…` copies and the head-section round trip.
3. **Editor** — `EditorDeployPreview`, wired into `EditorScene.Rebuild` / `_Process` and `VesselEditor` (`SettingChanged`); `EditorPartWindows._Input` for the outside click; the placement controller's empty right click.
4. **UI** — `FpsCounter` owned by `BootFlow`; the two Graphics page rows; `DebugWindow`, `Boot.Debug.cs`, Alt+F12, the General page button, no flight keys while typing.
5. **Harness** — `deploy-debug` flow scenario (`Hub/DeployDebugCheck*.cs`), registered in `BootFlow`.

## Acceptance

- [ ] `dotnet test` prints two `Passed!` lines; the new tests pass.
- [ ] `deploy-debug` passes with the numbers recorded in the plan's Outcome (preview fraction mid-way and final, drawn size growth, outside-click cases, flight states, colliders, break at the tolerance,
  tracking rate, FPS in each scene and corner, orbit and landing on two bodies).
- [ ] The extended panel never changes the pad rest (probe contacts 0, drift under 0.2 m).
- [ ] Godot `selftest`, `launch`, `pad-idle`, `hub`, `editor`, `settings` as before.

## Notes

- Never launch Godot with the player's saves or settings: `-saves`, `-content-settings`, `-game-settings` are temp folders.
- Keep the editor changes to the part windows and the preview state (another plan works on the parts grid, symmetry and placement).
- Every new source file starts with the licence header.
