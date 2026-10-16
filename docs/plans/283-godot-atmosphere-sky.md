# 283-godot-atmosphere-sky.md — Atmosphere shell, sky and starfield in the Godot head (Godot step 8, part B)

**Goal.** The look of flight that plan 277 left out: the atmosphere shell around a body with air, the sky colour from the ground
to space, the starfield, and the sun's shadows on the craft and the space centre. Roadmap step 8.

**Diagnosis so far (2026-10-16, plan 277).**
- Plan 277 did part A: engine plumes per nozzle, smoke, RCS puffs, all through shared rules (`sim/Presentation/ExhaustRules`,
  `SmokeRules`, `RcsPuffRules`). The Godot head still draws a flat black background (`Boot` sets a colour `WorldEnvironment`)
  and a body sphere with no atmosphere, so a climb to 30 km looks the same as a pad shot.
- Unity side to read: `AtmosphereShell`, `StarfieldSkybox`, `MenuBackdrop`, `GraphicsSettingsApplier`. Plan 240 has the
  atmosphere rules and the harness set (`CaptureAtmosphereSet`). As with the plumes, move the rules (shell radii, colours by
  sun elevation, the altitude fade) into `sim/` or `data/` first and call them from both heads.
- The Godot graphics options (`Ui/SettingsWindow`, plan 273) already carry a shadows switch that `SunLight.Shadows` obeys; plan 280 added the shared shadow-distance
  slider (`SunLight.ShadowDistance`, 600 m by default, four blended cascades) and the `shadows` scenario; what is still missing is the shadow cost at flight scale
  (frame time with shadows on) and terrain shadows.
- The smoke puffs are lit by a constant colour in this head (`SmokeNodes.SetLight` exists, nothing calls it): the sun level
  should come from the same rule as the sky.

**Done when.** Atmosphere and sky from the ground to space read as in the Unity head in the same screenshots; the starfield shows
above the atmosphere; shadows fall on the craft and the pad; frame time recorded. If precision issues show up, run
[`300-godot-double-positions.md`](300-godot-double-positions.md).

**Process (owner rule, 2026-10-16):** targeted tests while working; full `dotnet test` and the regression list once at the end.

## Outcome (2026-10-16)

**Done.** Rules in `sim/Presentation/AtmosphereRules.cs` (shell size and constants, the CPU scattering integral, sunlight colour, sun visibility at the horizon, star fade), hand-value tests `AtmosphereRules283Tests` (11). Unity's `AtmosphereShell`, `StarfieldSkybox` and `BodyRenderer.SunVisibilityAtCameraFocus` call them; the Unity scripts compile offline against the real DLLs (C# 9). Godot: `AtmosphereNodes` (shell per body with air), `AtmosphereShaders` (shell integral and procedural starfield), sun light level and smoke light from `SunVisibility`, star disc tinted by the sunlight colour; harness `atmosphere` (`AtmosphereCheck`); `-shadows on` and the renderer's GPU time in every harness report.

**Godot against Unity** (same pose over the pad, Kerbal X, sun 70 degrees, looking away from the sun 45 degrees up; display value 0..255 at the top-centre; Unity from `CaptureSky`, Godot from `atmosphere`):

| Height | Godot RGB | Unity RGB |
|---|---|---|
| 15 m | 34, 67, 114 | 45, 78, 125 |
| 5 km | 20, 43, 82 | 30, 53, 94 |
| 20 km | 4, 9, 20 | 13, 18, 30 |
| 40 km | 1, 1, 2 | 10, 10, 11 |
| 70 km, 150 km | black with stars | black |

Unity reads a near-constant 9 to 11 higher in every channel at noon. With that taken off the two agree to 1 to 2 levels. The offset is not in this head and was not traced (the Unity sun light measured 88 degrees up in that run, not 70; the site sun was 70). Sun 4 degrees: top third looking up, 15 m Godot (0.071, 0.086, 0.047) against Unity (0.075, 0.090, 0.051); 20 km (0.012, 0.024, 0.051) both. Level views at the low sun differ by up to 0.05 in the warm glow. Limb from 2.2 outer radii, lit rim: Godot (0.148, 0.245, 0.358), Unity (0.161, 0.268, 0.393), 8 to 9 % under; the dark rim differs by the same Unity offset. Rules at those poses (zenith brightness): 0.307 at 15 m, 0.209 at 5 km, 0.047 at 20 km, 0.005 at 40 km, 0 from 70 km; star brightness 0, 0.17, 0.81, 0.98, 1.

**Frame time** (1600x900, Kerbal X on the pad, GPU time from the renderer; noisy with other processes running): pad, shadows off 7.7 ms, on 9.5 ms (600 m distance); `launch` flight to 3.9 km 8.1 ms off, 8.5 ms on (`-shadows on`); `plumes` to 30 km 6.6 ms; the ascent to orbit 3.9 ms mean (wall 7.6 ms mean, 15.6 ms p95).

**Not done.** The aerial-perspective haze on terrain (Unity plan 240 block 4), terrain shadows, the Unity offset above. Regression (once, at the end): `dotnet test` 993 Data and 2721 Sim passed; Godot `launch`, `shadows`, `map`, `plumes`, `ascent` (orbit held, 113.7 x 73.1 km), `atmosphere` all exit 0.
