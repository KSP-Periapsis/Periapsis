# 318 task — editor interior lighting (VAB and SPH)

Read `docs/plans/318-editor-lighting.md`, `AGENTS.md` (hard rules; targeted runs while working, full tests and the regression list once at the end), plans 276 and 306 (the interior layout), `data/Scene/EditorInteriorLayout.cs`, `godot/Scripts/Editor/EditorInterior.cs`.

## Blocks

1. `data/Scene/EditorLightRules` + `EditorInteriorPlan.AllLights`, tests with hand values (`EditorLightRulesTests`).
2. `EditorInterior`: all chosen lights and the rig on the editor layer; `EditorCamera.UseInteriorAmbient`; emissive materials in `FacilityTreeBuild`; `VesselEditor.SetUiVisible`; the `editor-gizmo` light check follows the new selection.
3. Harness `editor-light` (`EditorCheck.Light.cs`, `BootFlow` registration, README row).
4. Finish: `dotnet test Periapsis.sln` (`PERIAPSIS_KSP_INSTALL` set), `editor`, `editor-plane`, `editor-catalogue`, `hub` (and `editor-gizmo`) at 1600x900.

## Report

### Harness `editor-light` (1600x900, temp saves and settings, passed)

Per building the stock craft is loaded (Kerbal X, Aeris 4A), the panels hidden, the camera put on the craft's four sides (10 degrees above, 3 radii out); each view is rendered with the room and without it, so the craft's pixels are the ones that differ from the empty background. Luminance is the Rec. 709 weighting of the rendered sRGB picture, 0 to 1.

| | VAB | SPH |
|---|---|---|
| lights authored / positional / created (of which rig) | 52 / 51 / 52 (1) | 3 / 2 / 6 (4) |
| hall mean (bound 0.18 to 0.55) | 0.245 | 0.318 |
| craft mean (bound 0.25 to 0.70) | 0.383 | 0.336 |
| craft, four sides (each above 0.22, darkest at least half the brightest) | 0.380 0.375 0.393 0.382 | 0.324 0.348 0.333 0.341 |
| blown-out craft pixels (at most 8 %) | 0 | 0 |
| same last view, lights off: craft / hall | 0.313 / 0.224 | 0.319 / 0.295 |
| same view, lights on: craft / hall | 0.382 / 0.276 | 0.341 / 0.319 |
| frame ms, lights on / off (vsync off, mean) | 6.1 / 5.1 | 6.0 / 5.9 |

Before (main at a0516024, the lights culled by the camera, ambient energy 0.7): VAB hall 0.193, craft 0.310; SPH hall 0.275, craft 0.291; lights on or off gave identical pictures. The checks also assert that the created lights equal the rule's selection plus the rig, that more than the earlier four lights are used in the VAB, that no light casts shadows and that the lights add at least 5 % to the craft.

### Tests and regression (once, at the end)

`dotnet test Periapsis.sln` (`PERIAPSIS_KSP_INSTALL` set): Data 1055 passed (+6: `EditorLightRulesTests`, hand values for the unit conversions, the selection and its cap, strengths, side strengths, the rig, emission), Sim 2901 passed. Godot at 1600x900: `editor`, `editor-plane`, `editor-catalogue`, `hub`, `editor-gizmo` all passed (the gizmo scenario now compares the drawn lights with the shared selection plus the rig; its Unity kept-light numbers are the layout plan, unchanged).
