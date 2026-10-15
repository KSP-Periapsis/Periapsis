# 269 task — Map view and orbit lines in the Godot head

Read `docs/plans/269-godot-map-view.md` first, then `AGENTS.md`, `godot/README.md`, `docs/23-axes-and-handedness.md`, and the
step-4 **Look** section of `docs/plans/godot/README.md` for UI elements. Branch `269-godot-map-view` is checked out. Stay inside this repo except for the tool paths below.

## Read for context

- `unity/Assets/Periapsis/Scripts/OrbitLineRenderer.cs`, `SolarSystemCamera.cs`, `SolarSystemCameraLateRig.cs`, `FocusTarget.cs`,
  `BodyRenderer.ComputeTier`, `WorldScale`
- `sim/Orbit/ForwardOrbitPath.cs`, `OrbitalElements.cs`, `sim/Presentation/CloseUpFactor.cs`, `HudText.cs`
- `godot/Scripts/BodyNodes.cs`, `OrbitCamera.cs`, `FlightInput.cs`, `Hud.cs`, `Harness.cs`, `Ui/*`

## Tools

- Godot: `<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe --path godot -- -install "C:/Program Files (x86)/Steam/steamapps/common/Kerbal Space Program" -craft <craft> -harness <scenario> -out <temp dir>` (`-site orbit` available).
- Unity offline compile: `AGENTS.md` recipe; Unity `C:/Program Files/Unity/Hub/Editor/6000.3.21f1`; csproj in temp.
- Unity MCP via ToolSearch ("unity"): `Unity_ManageEditor` Play/Stop, `Unity_RunCommand` calling `PeriapsisHarness` (e.g.
  `LaunchStock`, existing orbital spawn helpers). Use it for the before/after map readings; if impossible, say so.

## Blocks

0. **Baseline:** Godot `launch`, `navball`. Unity (MCP, play mode, a craft in orbit, map view on): vessel line point count, Ap/Pe marker positions.
1. **`OrbitLines`** + unit tests per the plan; Unity `OrbitLineRenderer` consumes it (drawing, widths, colours stay); offline compile.
2. **`MapCameraRules`** + tests; Unity `SolarSystemCamera` calls it.
3. **Godot map**: `MapView`, `MapCamera`, `OrbitLineNodes`, `MapMarkers`; M toggles, Tab cycles, drag orbits, wheel zooms; HUD panels
   hidden/shown as Unity does; style in `UiTheme`.
4. **Harness** `map` (orbit read-back, transfer patch, focus cycle), screenshots viewed. Rerun `launch`, `navball`.
5. **Finish:** `dotnet test Periapsis.sln`; `powershell -File unity/sync-plugins.ps1`; Unity offline compile (+ MCP after);
   Godot build no new warnings; README; roadmap step 5 progress; plan Outcome with numbers.

## Acceptance criteria

- [x] Sampling, cache, LOD, Ap/Pe and map-camera rules in `sim/Presentation`; Unity readings unchanged (vessel line 2049 points, Ap-Pe 1,499,999.6 m before and 1,499,999.5 m after; map camera interaction not driven after the refactor)
- [x] Unit tests against independent values (circular radius, a(1±e), SOI crossing): 11 tests
- [x] Godot drawn Ap/Pe radii within 0.1 % of the sim's elements: 4.4e-8 and 1.9e-7 relative
- [x] Transfer patch drawn (381 points about the moon); Tab cycles focus to the moon in 7 presses
- [x] `dotnet test` green (Data 925, Sim 2563); plugins synced; Unity offline compile OK; Godot build no new warnings; `launch` and `navball` unchanged
- [x] Docs updated (`godot/README.md`, roadmap step 5 progress, plan Outcome)

## Notes

- Unity C# 9; `sim/` no engine types; SPDX headers; one Godot class per file.
- Do not tick an unmet criterion; write the number instead.
- Do not commit. Report files, tests, numbers, screenshot paths, and every check not run.
