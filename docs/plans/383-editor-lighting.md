# 383-editor-lighting.md - VAB and SPH key lights with shadows (Godot head)

**Status:** DONE (2026-10-19). Godot head only (Unity frozen, ADR-017); shared rules in `data/Scene/EditorLightRules`. **Branch:** `383-editor-lighting`
**Builds on:** plan 318 (every interior light on the editor layer, ambient 0.75), plan 299 (the hangar craft frame), plans 313/329/345/359 (shadow levels, the quality presets), plan 373 (part lights).

## Goal

The Vehicle Assembly Building and the Spaceplane Hangar look lit. A strong key light from above casts shadows onto the floor, the walls and the craft itself (part onto part), a softer fill and a lower ambient keep the shadow side readable, and the craft's forms read with contrast. The shadow quality follows the graphics preset.

## Problem

Plan 318 made the interiors visible (the lights had been culled by the editor camera) but left them flat:

- **Ambient 0.75 filled every shadow.** The lit and unlit sides of a part differed by a few percent; the craft's contrast (p90 minus p10 of its luminance, a new harness metric) was 0.32 in the VAB.
- **The authored lamps hang straight above the craft.** A lamp straight above a vertical cylinder lights its top and nothing of its sides; the rocket could not be shaded by them whatever their energy.
- **The authored energies are not usable as they are.** Godot's omni and spot attenuation exponent 1 gives energy over distance, so a lamp 20 m up delivers a twentieth of its energy (measured: the key-only view of the Kerbal X had a craft luminance of 0.06 at energy 5 to 7 with attenuation 1).
- **No light cast a shadow** (51 lights in the VAB; cost). The hall's trusses, the craft and the floor never shadowed each other.

## Solution

All in `EditorLightRules` (shared, hand-value tests `EditorKeyLight383Tests`) and `EditorInterior`:

- **Two key lights, spots with no distance falloff inside their range** (`KeyAttenuation` 0; the energy is the light that reaches the craft):
  - **The oblique key** (`ObliqueKey`, a project choice): 50 degrees above the horizontal, on the compass bearing of the strongest ceiling lamp over the build (the bearing is the layout's, so the light is on the side the building's own lamp is), 12 to 24 m from the build centre (never nearer than twice the volume's reach), aimed at the centre, wide enough to cover the volume, energy 1.4. This is the light that shades the sides.
  - **The authored lamp** (`KeyLightIndices`): the strongest spot that stands above the build, aims down (at least 0.5 of its forward vector), reaches the centre and is within 80 m of it (this drops the 450 m "sun" spot the VAB authors outside the roof). It keeps its authored place, cone and range; its energy is a quarter of the authored one, between 0.4 and 1.0 (`KeyEnergy`: 3.5 gives 0.875, 1.7 gives 0.425). The VAB's is `SpotlightCraft`, the hangar's `Realtime_Spotlight`.
- **Shadows** (`ShadowProfile`, from the shared `ShadowQualityRules` table): Low one hard caster (the oblique key, 1024 texels), Medium and High two soft casters (both keys, 2048; High's 4096 is capped, a spot covers a narrow cone). **Off is treated as Low** (project choice): the editor draws one craft in one hall, the cost is under 0.4 ms of GPU time in the VAB at Low (below), and a machine at the default preset Low (shadows Off) would otherwise never see them. Only the two key lights ever cast; the other 51 lights, the rig and the windows stay shadowless (cost). The craft and the building cast and receive (the interior's meshes were already on the editor layer).
- **The viewport's positional shadow atlas** is sized for it on entering the editor (two quadrants of one map each, the others disabled; the soft-filter quality follows the profile) and given back on leaving (`EditorInterior.ReleaseShadows`), because it is a viewport property shared with the hub and flight. The editor reads the level through `VesselEditor.ShadowQuality` (the hub passes `Settings.Graphics.ShadowQuality`) when the room is ready and each time it is entered, so a preset change shows on the next entry.
- **Ambient 0.75 to 0.32, key rig energy 1.0 to 0.2** (the rig's lights keep the engine's attenuation 1, so they are a weak fill at the craft; plan 318's constants are otherwise unchanged). The ambient is what lights the shadow side and the hall's walls; the hall mean stays between 0.20 and 0.37.
- **The shadow bias** is 0.04 with normal bias 1.0, blur 2 (soft) or 1 (hard): no acne or peter-panning at the craft's scale in either hall (looked at on all four sides).

## Result

Mean craft contrast (p90 minus p10 of the craft's luminance, four sides), the lit-to-shadow split:

| | VAB | SPH |
|---|---|---|
| before (plan 318, the same metric on the old lighting) | 0.319 | not measured |
| after, Medium preset (one hard shadow) | 0.403 | 0.664 |
| after, High preset (two soft shadows) | 0.425 | 0.715 |

Cost, GPU ms per frame at 1600x900 (vsync off, means of 3 s; the machine's GPU was shared with other agents' runs, so read the differences inside one run):

| Preset (editor shadow profile) | VAB with lights | VAB, shadows off | SPH with lights | SPH, shadows off |
|---|---|---|---|---|
| Low (Off treated as Low: 1 hard) | 9.99 | 9.78 | 6.82 | 6.11 |
| **Medium** (Low level: 1 hard, 1024) | 9.91 | 9.53 | 6.39 | 6.32 |
| High (Medium level: 2 soft, 2048) | 11.80 | 10.42 | 7.91 | 7.05 |
| all lights off | 3.8 | | 3.3 | |

The shadows themselves cost 0.4 ms (VAB) and 0.1 ms (SPH) GPU at Medium and 1.4 and 0.9 ms at High; the 52 lights (plan 318, unchanged) are the bulk of the editor's cost, 6 ms in the VAB.

## Not done / open

- The 12 ceiling lamps and the 8 wall lamps of the VAB, the window panes and the 11 "area" lights still shine through walls (no shadows: 51 lights).
- The rig is a weak fill (attenuation 1 at 8 to 12 m); a stronger fill with no falloff would flatten the shadow side again. The ambient is the fill.
- The oblique key's distance cap (24 m) is a guess at the smallest hall; a modded interior narrower than 24 m could put it outside a wall (its shadows would then be the wall's).
- The hall's own emissive lamps and window panes are unchanged (plan 318).

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Scene/EditorLightRules.cs` | Modify | Key light rules, shadow profile, ambient and rig energies |
| `godot/Scripts/Editor/EditorInterior.cs` | Modify | Key lights, shadows, atlas set and released |
| `godot/Scripts/Editor/VesselEditor.cs` | Modify | `ShadowQuality` provider, apply on ready and enter, release on leave |
| `godot/Scripts/Hub/Boot.Hub.cs` | Modify | Pass the shadow level |
| `godot/Scripts/Editor/EditorCheck.Light.cs` | Modify | Contrast, shadow-on versus off, GPU time, key light checks |
| `tests/Periapsis.Data.Tests/EditorKeyLight383Tests.cs` | New | Hand-value tests |
| `docs/plans/383-editor-lighting*.md`, `godot/README.md`, `docs/00-project-plan.md`, `docs/plans/318-editor-lighting.md` | Modify/New | Docs |
