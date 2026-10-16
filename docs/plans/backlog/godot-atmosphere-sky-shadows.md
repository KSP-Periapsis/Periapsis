# godot-atmosphere-sky-shadows — the Godot head's atmosphere shell, sky, starfield and shadows (Godot step 8, part B)

**Goal.** The look of flight that plan 277 left out: the atmosphere shell around a body with air, the sky colour from the ground
to space, the starfield, and the sun's shadows on the craft and the space centre. Roadmap step 8; will be plan 279 (278 became the mirroring fixes).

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
[`../godot/double-positions.md`](../godot/double-positions.md).
