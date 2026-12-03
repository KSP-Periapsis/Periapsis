# Task 1811: SCANsat's big and zoom maps open from the toolbar

Read `docs/plans/1811-scansat-map.md` for the cause and the reasoning. This task doc lists what to change; it contains no code.

## Blocks

1. **Stand-in shader for the scaled-space material.** `modhost/Stubs/Assembly-CSharp/World.cs`, class `ScaledSpaceFader`: the material the fader makes on its first read gets a named stand-in shader (`UnityEngine.Shader.Find` of the public constant `ScaledShaderName`), not a null shader. Keep the colour map as the material's main texture and the renderer's behaviour otherwise unchanged.

2. **Install-tier test.** `modhost/Tests/ScansatFlightTests.cs`:
   - In `FlyInOrbit`, the provider's log callback also counts a line of kind `Info` whose text contains "Something Went Wrong" (SCANsat's caught setup exception), keeping the first line and the first two frames.
   - New `[ModCorpusFact]` `Toolbar_big_and_zoom_maps_open_in_a_flight_and_the_body_has_a_shader`: fly in orbit, read the body's scaled renderer's material shader name (equal to the constant), press the toolbar button, click the strip's toggles 1 and 2 (big map, zoom map), step, and check: both `SCAN_BigMap` and `SCAN_ZoomMap` are among the open windows, the controller's `appLauncher` getter `ZoomMap` answers true, and the exceptions list is empty.

3. **Harness scenario.** `godot/Scripts/Harness/Flight/ScansatFlightCheck.cs`:
   - Constants: the big map toggle clicked at 8 s, the zoom map toggle at 10 s, the map picture at 62 s, the rail button closes at 64 s, the engineer picture at 68 s. The strip's toggle order is main map, big map, zoom map, overlay, instruments, settings (verify in the log's window titles).
   - Log every SCANsat caught line (Info lines starting with "[SCANsat]" or containing "Something Went Wrong") through a wrapper around the provider's `Log` set in the constructor, and write them before the clicks and before the picture.
   - A build probe every 4 s until the picture: the controller's build flags and the count of height-map rows filled, read by name (reflection, no SCANsat source). The one-time member-name dump is removed before the commit.
   - Window titles after the zoom click (`LogWindowTitles`).

4. **Compatibility row.** `sim/Docs/ModCompatibilityNotes.cs`, the SCANsat row: the map windows open in a flight from the strip (plan 1811); keep the rest of the text, drop the sentence that says the toggles do nothing, and add 1811 to the plan list.

## Acceptance

- [ ] `ScansatFlightTests` all pass against the install copy (`PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL` set); the new test fails on the code before block 1.
- [ ] `-harness scansat-flight` run: no SCANsat caught line in the log; `scansat-flight-map.png` shows the big map and the zoom map drawn (I looked at it).
- [ ] `scansat-flight-engineer.png` still shows Kerbal Engineer's readouts.
- [ ] Quick tier: both `Passed!` lines.
- [ ] `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings.

## Conventions

- Stand-in files keep their existing headers. No new file is needed.
- No mod name in core code; the shader name is the stand-in's own.
- Do not change the stand-in `Material` or `Shader` classes.
- Harness runs: `--log-file <out>/godot.log`, `--max-fps 30`, `--audio-driver Dummy`, a fresh temp `-saves`, `-content-settings` and `-game-settings` per run, background only.
- Commit only on the branch `1811-scansat-map` (the owner asked for one commit there); never push, never merge.
