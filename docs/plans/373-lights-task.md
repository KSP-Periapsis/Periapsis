# 373-lights-task.md - task for the implementer

Read `docs/plans/373-lights.md` first (diagnosis, solution, decisions). Godot head and shared `sim/`, `data/` only; the Unity head is frozen. No decompiled source; install content is read at run time.

## Blocks

| Block | File | Responsibility |
|---|---|---|
| 1 data | `data/Parts/ModuleLightData.cs` | `ModuleLightSpec`: diffuser name, brighten and dim speeds, EC rate |
| 1 data | `data/Parts/ColorChangerData.cs` (new) | `ColorChangerSpec`: a light colour changer's curves and rate; `ColourAt` |
| 1 data | `data/Parts/EcConsumerData.cs` | A lamp with no draw is a light; a colour-changer light is a light with draw 0 |
| 1 data | `data/Parts/PartGlowData.cs`, `sim/Presentation/PartGlow.cs` | `LightSwitch` driver, `ParseLights`, `CreateForLight`, `GlowInputs.LightLevel` |
| 1 data | `data/Settings/GraphicsQualityRules.cs`, `GodotGraphicsSettings.cs` | `MaxLights` per preset, `MaxActiveLights` setting (options 4 to 64) |
| 2 sim | `sim/Presentation/ActiveLightSelector.cs` (new) | Score, keep factor 1.3, `Select`, `Fade` |
| 2 sim | `DemoFreePlaySession.Power.cs`, `PartActions.cs` | `IsLightPart` takes both kinds; the "no power" rule only for a part that draws EC |
| 3 godot | `Scripts/PartLightNodes.cs` | `PrepareTemplate`, `Capture`, the fade, flare, lens, cabin surfaces, `SetReal`, `Restore` |
| 3 godot | `Scripts/PartGlowNodes.cs` | `CaptureLight` |
| 3 godot | `Scripts/VesselNodes.cs`, `PartHeatNodes.cs`, `Editor/EditorPartModels.cs` | Prepare templates, capture, carry the level across a rebuild, choose the real lights, skip flare and lens in highlight and picks |
| 3 godot | `Scripts/Boot.cs`, `Hub/Boot.Hub.cs`, `Boot.Tour.cs` | Camera and setting to the vessel nodes; harness accessor |
| 3 godot | `Scripts/Ui/SettingsGraphicsPage.cs` | "Maximum active lights" row |
| 4 check | `Scripts/LookCheck.cs`, `LookCheck.Lights.cs` (new), `AnimationCheck.cs`, `Hub/SettingsCheck.cs` | `PERIAPSIS_LIGHTS_SCRIPT` aeris, hover, many; fade-aware waits and light comparison; the preset and row check |
| 5 tests | `tests/Periapsis.Sim.Tests/Lights373Tests.cs`, `tests/Periapsis.Data.Tests/MaxLights373Tests.cs` | As listed in the plan |
| 6 docs | `godot/README.md`, `docs/00-project-plan.md`, `docs/plans/known-bugs.md` | Scenario rows, project plan item 61, the solved bullet deleted |

## Acceptance

- [x] Switching the lights lights the stock lamps (all eight of the models that stored intensity 0), the gear lamps and the cabin, pod and docking-port glow; EC is the config rate; an empty pool puts lamps out and not cabin lights.
- [x] Flare quads are drawn only while lit; flare and diffuser are out of the hover overlay, the selection outline and a click's target (`hover` script, editor mesh list).
- [x] "Maximum active lights" on the Graphics page, 8 / 16 / 32 per preset, stored, applied at once; real lights never exceed it; no per-frame flicker (unit tests, `many` walk).
- [x] Targeted tests pass; `gearlights`, `deploy`, `settings`, `partwindow`, `editor-fixes` still pass; `sim/` and `data/` build for net8.0 and netstandard2.1, `godot/` builds.

## Notes

- Never `==` on floats; fade and levels use tolerances. Every new file has the licence header.
- A harness run uses temp saves and settings (`-saves`, `-content-settings`, `PERIAPSIS_GAME_SETTINGS`); `-harness` runs in the background window.
- The pictures are not committed (install content).
