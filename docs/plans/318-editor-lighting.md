# 318-editor-lighting.md — Godot editor: the VAB and SPH interiors lit by their own lights

**Status:** DONE (2026-10-17). Godot head only (Unity frozen, ADR-017). **Branch:** `318-editor-lighting`

## Problem

The Godot VAB and SPH halls looked dark and flat (the plan 317 screenshot). Two causes, found by toggling every interior light off and comparing pictures of the same view:

1. **No light reached the editor camera at all.** The interior's kept lights (plan 276) carried `LightCullMask = EditorLayer` but sat on the default visual layer. A Godot light is culled by the camera's cull mask like any visual instance, and the editor camera sees only the editor layer, so every light was invisible to it; the scene's stand-in directional light had been switched off because lights existed. Lights on or off gave the same picture to the pixel (craft 0.3455 both ways, hall 0.2452 both ways). Only the ambient lit the room.
2. **Too few lights besides.** The Unity editor's rule (four kept lights, brightened by up to 4) was kept for parity. The interiors author 52 realtime lights in the assembly building (3 in the hangar); their lightmaps are not loaded (docs/14), so the hall's bounce light is missing too.

## What the interior data defines

From the shipped scenes (the harness prints the list: `harness-editor-light.json`, `lightList`):

- **VAB, 52 `Light` components (51 positional, none directional):** `SpotlightSun` (spot, intensity 5, range 1000, 105 deg, white, 450 m up and 414 m east, soft shadows), `SpotlightCraft` (spot 3.5, range 125, 62 deg, a cool white, above the craft), `Spotlight top` (1.75, 103, 44 deg), `DoorLight` (point 1.0, 53), 4 `Spotlight` (1.0, 81, 37 deg) and 12 `Point light` (2.31, range 2: the ceiling lamps), 12 `WindowPaneLight` (point 0.5, 15; two grey), 11 `Area Light` (type 3, 2.0, 75; no realtime area light exists in a forward renderer, so they are points), 8 orange `Point light` (1.0 / 0.79, ranges 10 to 15: the wall lamps). Shadow types: the sun, the top spot and the lamps ask for hard or soft shadows; the rest none.
- **SPH, 3 components (2 positional):** `Realtime_Spotlight` (spot 1.7, 125, 75 deg, above the build) and `ExteriorSun` (spot 6, range 400, 105 deg, 264 m up).
- **Materials:** three emissive scenery materials in the two interiors: `KSP/Scenery/Emissive/Specular` (VAB, `_Emission` 5, `_EmissiveColor` 1.0 0.99 0.89), `KSP/Scenery/Emissive/Lightmapper` (VAB, `_Emission` 8, `_EmissiveColor` 0.35 0.35 0.35; SPH, `_Emission` 4, 0.60 0.60 0.60). The rest are `KSP/Scenery/Diffuse` and `Bumped` (one Specular with a gloss), lit by the lights and the ambient.
- **Ambient and lightmaps:** the interior scene data carries no ambient setting that this repo decodes and no lightmaps (docs/14: out of scope), so the ambient is a project choice.

## Solution

- **Shared rules, `data/Scene/EditorLightRules` (hand-value tests, `EditorLightRulesTests`):** `Energy` (Godot energy = authored intensity x `EnergyPerIntensity` 1.0), `RangeOf` (own or 10), `SpotHalfAngle` (the file's full angle halved, 1 to 89 deg, 15 when absent), `IsSpot` (point and area are omni), `Select` (every positional light with a positive intensity, in the interior's order; above `MaxLights` 64 the most important by intensity x range squared), `StrengthAt`, `SideStrengths` (each light credited to the compass side it stands on, by how horizontal it is) and `KeyRig` (below), `EmissiveEnergy` (a fifth of the authored `_Emission`, at most 2), the ambient constants. `EditorInteriorPlan.AllLights` lists every positional light so the rule can choose; `KeptLights` and `IntensityScale` (the Unity editor's rule) are unchanged, still the parity numbers.
- **Key rig (project choice, stated):** the files author no light that shades the craft's sides (the lamps hang above it, the windows are far). For each compass side whose summed strength at the build centre is below `MinSideStrength` (0.5), one point light, energy 1.0, at the build volume's wider half extent (at least 4 m) from the centre, half the volume's half height above it, range three times that. The VAB gets one, the hangar four.
- **Ambient (project choice):** colour (0.62, 0.66, 0.74), energy 0.75, set on the editor camera's environment when the interior is up (`EditorCamera.UseInteriorAmbient`).
- **Emissive materials (`FacilityTreeBuild`):** a material whose shader name contains `Emissive` gets `_EmissiveColor` as its emission, through the main texture, at `EmissiveEnergy(_Emission)`. This builder is shared with the space centre, which has the same shaders (checked by the `hub` scenario).
- **Godot (`EditorInterior`):** every selected light becomes an `OmniLight3D` or `SpotLight3D` with its own colour, range and half cone, attenuation 1, no shadows (cost: the VAB has 51), on the editor layer (**the fix of cause 1**); the rig's lights likewise. The scene's stand-in directional light stays off.
- **Harness `editor-light` (`EditorCheck.Light.cs`):** see the task doc's report.

## Outcome

See the task doc.

## Open

- (Plan 383 added two shadow-casting key lights and lowered the ambient.) The authored shadows are not drawn (51 lights: cost), so the sun and the window panes shine through the walls as far as their range; the hall is lit but not shadowed.
- The emissive scale (a fifth) is a guess: the original shader's emissive mask (a separate texture) is not loaded, so a whole surface glows.
- The ambient, the rig and the emissive scale are project choices with no reference reading; the owner may want them brighter or dimmer (constants in `EditorLightRules`).
