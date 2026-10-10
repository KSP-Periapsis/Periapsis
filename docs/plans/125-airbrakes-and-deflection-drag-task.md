# 125 task — airbrakes and deflection drag

Read:
- `docs/plans/125-airbrakes-and-deflection-drag.md`, `docs/plans/112-control-surfaces.md`,
  `docs/plans/111-*.md` (glob; deploy-state cubes) and `AGENTS.md`;
- `data/Parts/LiftingSurfaceData.cs`, `sim/Aero/ControlSurfaces.cs`, `sim/Aero/DragOcclusion.cs`
  (`DeployCubeOverrides`, `ControlSurfaceDeflections`), `DragCubeBlend`;
- how the session advances control-surface state and builds the cube overrides (grep `ControlSurfaceState`,
  `DeployCubeOverrides` in `sim/Presentation`);
- the brake input in `FlightControls`.

## Block 1 (data + sim)

1. Plan §1–§3, with tests per the Verification.
2. `dotnet test Periapsis.sln`: report every existing test that moves (plane tests will, since deflected surfaces
   now drag more), with the before and after numbers and why. Then `powershell -File unity/sync-plugins.ps1`.

## Block 2 (unity, small)

3. If `DescribeAero` (harness) does not show the airbrake deflection and the cube blend, add it. Offline compile the
   scratch project at
   `<scratchpad>\unitycheck\unitycheck.csproj`
   with 0 errors. Keep to C# 9, with no raw newline in a string literal.

Do not commit, and do not open the Unity Editor.

## Acceptance

- [x] Airbrake entry; brake deflection; deflection cubes for all surfaces; tests; moved tests explained
- [x] Harness readout; offline compile 0 errors; `dotnet test` green
- [x] Live: airbrake deploys on brake (reviewer); deceleration live not achieved, sim test instead
