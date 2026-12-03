# 1811-scansat-map.md — SCANsat's big and zoom maps open from the toolbar

**Branch:** `1811-scansat-map` (from `experimental-native-modssupport`). **Task doc:** `1811-scansat-map-task.md`.
**Builds on:** 1800 (the strip opens; its toggles do nothing, cause left open there), 1628 (the scaled-space fader), 1798 (its colour map).

## Goal

A player in a flight presses SCANsat's toolbar toggles: the big map and the zoom map open and draw the body's altimetry, with the track of a radar scanner that is scanning the body. Fixed generically in the native host's stand-in (no mod name in core, ADR-019).

## Problem

**Observed symptom.** The toolbar strip opens, but its toggles do nothing. The host logs `NullReferenceException` in `SCANappLauncher.get_ZoomMap()` once per open, from the strip's setup (`SCANsat.Unity.Unity.SCAN_Toolbar.Setup`). The big and zoom maps never appear.

**Root cause (measured, plan 1800 left it open).** The mod's own catch-all hid it. In a flight, `SCANcontroller.Start()` creates the UI objects in order (main map, big map, zoom map, ...) inside one `try`. The big map's constructor throws inside `SCAN_UI_BigMap.initializeMap` → `SCANmap.setBody` → `LoadVisualMapTexture_Renamed` → `GetVisualMapTexturesForBody`, at `material.shader.name`. That material is the body's scaled-space renderer, made by `ScaledSpaceFader.r` (`modhost/Stubs/Assembly-CSharp/World.cs`, plan 1798) with `new Material((Shader)null)`. The engine never hands out a material without a shader. The `try` then logs "Something Went Wrong Initializing UI Objects" through SCANsat's `Log.Message`, which the host records as an Info line that the head does not write. So the zoom map is never constructed, `SCAN_UI_ZoomMap.Instance` stays null, and `SCANappLauncher.ZoomMap` (`get { return SCAN_UI_ZoomMap.Instance.IsVisible; }`) throws in the strip's setup. The big map is never constructed either, so its toggle has nothing to open.

**Why it matters.** Every flight map of SCANsat (the thing the owner asked for in plan 1800) depends on this; the mod's own error path hides the cause from the log, so the symptom looked like a toolbar problem.

Evidence (harness `scansat-flight`, install copy of KSP-modtest): before the fix, the caught line names the frames above (`caught Info: [SCANsat] Something Went Wrong Initializing UI Objects ... GetVisualMapTexturesForBody ... SCANmap.setBody ... SCAN_UI_BigMap..ctor ... SCANcontroller.Start`). After the fix, no caught line; the big map and zoom map windows open (`SCAN_BigMap`, `SCAN_ZoomMap`); the picture at 62 s draws both (`scansat-flight-map.png`).

## Solution

- The body's scaled-space material gets a stand-in shader with a name of the stand-in's own choosing (`Periapsis/Scaled Body`). The name carries no parallax or Hapke word, so SCANsat takes its plain colour-map branch (`_MainTex`, which is the body's colour map, set on the material as today).
- Alternatives: give every stand-in material a placeholder shader (a wider behaviour change; a mod's `shader == null` checks would change meaning for every material). Naming the body's real scaled shader needs data the install does not hold in one place. Chosen: the narrow fix at the one place the stand-in makes the material.
- Harness and tests are changed so the scenario exercises the real strip: the big map toggle and the zoom map toggle are clicked through the GUI input path at 8 s and 10 s, the picture is taken at 62 s (the height-map build of 180 rows finishes near 55 s of flight at the harness rate), and any SCANsat caught line is logged and counted by the install test.
- The host keeps its behaviour otherwise: no mod name in core, no change to the stand-in's `Material` or `Shader` classes.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `modhost/Stubs/Assembly-CSharp/World.cs` | Modify | The scaled-space fader's material gets a named stand-in shader (`ScaledShaderName`). |
| `modhost/Runtime/ScaledSpaceTextures.cs` | Modify | The colour-map cache is keyed by the install's data folder as well as the body: a null made for the plugin copy (which holds no textures) was handed to the real install in the test. |
| `modhost/Tests/ScansatFlightTests.cs` | Modify | Caught SCANsat setup exceptions (Info lines) count as exceptions in the flight fixture; new install-tier test `Toolbar_big_and_zoom_maps_open_in_a_flight_and_the_body_has_a_shader`. |
| `godot/Scripts/Harness/Flight/ScansatFlightCheck.cs` | Modify | Big map toggle at 8 s, zoom map toggle at 10 s, picture at 62 s; logs SCANsat's caught lines and the height-map build's progress (rows filled, built flags) by name. |
| `sim/Docs/ModCompatibilityNotes.cs` | Modify | SCANsat row: the map windows open in a flight (plan 1811). |
| `docs/plans/1811-scansat-map.md`, `docs/plans/1811-scansat-map-task.md` | New | This plan and its task doc. |

## Implementation Order

1. Stand-in shader on the scaled-space material (`World.cs`).
2. Install test and fixture change (`ScansatFlightTests.cs`), run it against the install copy.
3. Harness scenario (`ScansatFlightCheck.cs`), one run, picture taken and read.
4. Compatibility row (`ModCompatibilityNotes.cs`).
5. Quick tier, targeted tests, both builds with `--no-incremental`.

## Verification

- **Install test** (`Tier=Install`, `PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL` set to the install copy): the body's material has the stand-in shader; the toolbar strip's big and zoom toggles open `SCAN_BigMap` and `SCAN_ZoomMap`; the strip's `ZoomMap` getter answers and is true; no SCANsat caught line (the test fails on the old code).
- **Harness** `-harness scansat-flight` with a scanner pod in a 100 km orbit: the log holds no caught SCANsat line; the picture shows the big map (altimetry legend, scanned track) and the zoom map; the engineer picture still shows Kerbal Engineer's readouts.
- **Regression:** the other `ScansatFlightTests` pass (the existing windows and coverage test now also fails on any caught SCANsat setup line).
- **Quick tier** `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: both `Passed!` lines.
- **Builds:** `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|------------|
| A mod branches on `material.shader.name` for other shapes | Low | The name has no `Parallax` or `Hapke`; checked against SCANsat's branch. |
| The height-map build takes about 55 s of flight at the harness rate, so a picture taken earlier shows the "Map Database Generating" label | Low | The scenario waits for it; the label stayed at 0.1 % in an earlier run while the build was running (see Future enhancements). |
| SCANsat's own caught exceptions go to Info and are invisible to the player and the log | Medium | Not changed here; the harness and the install test read them. A generic log option is a follow-up. |

## Outcome

- Install test `Toolbar_big_and_zoom_maps_open_in_a_flight_and_the_body_has_a_shader` passes; with the shaderless material put back it fails (the big map window is not opened, and SCANsat's caught line is counted). `ScansatFlightTests` 5 of 5 and `ScaledSpaceFader` tests pass on the install copy.
- Harness `scansat-flight` (run after the fix): zero "Something Went Wrong" lines; the big map and zoom map windows open after the strip's toggles at 8 s and 10 s; the height map of Kerbin completes at about 55 s ("All Height Maps Generated"); `scansat-flight-map.png` at 62 s draws both windows (the altimetry palette legend, the scanned track in colour across the big map and the zoom map). The zoom map has a dark rectangle at its centre that was not identified. The engineer picture at 68 s still shows Kerbal Engineer's readouts.
- Quick tier: Data 1330 of 1330, ModHost.Native 122 of 122, Sim 6188 of 6189 (1 skipped, install tier). `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Measured timing: the height-map build runs at about 3 rows a second in the harness (40 rows at 6 s, 120 at 30 s, done at about 55 s).

## Future Enhancements

1. The height-map label read 0.1 % for the whole build in one run while the build was progressing; find what the label reads (its progress is not the build's row count).
2. The height-map build runs at about 3 rows a second in the harness (360 `GetSurfaceHeight` calls a row); measure the PQS cost per call before changing the budget.
3. Mods' Info lines (`Debug.Log`) are not written to the head's log; a log option that writes them would have shown this cause at once.
