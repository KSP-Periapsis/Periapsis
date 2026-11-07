# 1530 — The Near Future nuclear fuel containers draw pure black

**Status:** done. **Owner:** pre-approved by the orchestrator (2026-11-07).
**Fixes:** known-bugs "Modded part visuals", the bullet on the three black nuclear fuel container pictures (the other bullets of that entry stay open).

## Problem

`nfe-nuclearfuel-0625-1`, `-125-1` and `-25-1` (Near Future Electrical) drew pure black in the editor catalogue (`-harness editor-catalogue -install <KSP-modtest>`: every opaque
sample RGB 0). Plan 1529 had ruled out the albedo, the mesh data, the material mapping and the specular path.

## Cause (by numbers)

`editor-part-mods -mods-parts 0 -mods-shots nfe-nuclearfuel-125-1` lists the placed meshes that draw through an additive override: `Container`, `FuelLights`, `FuelLightsGlow`,
`WasteLights`, `WasteLightsGlow`. The hull (`Container`) was one of them, so it was drawn as an additive unshaded surface with a black colour: nothing, over the dark hall, and black in the
catalogue's transparent-background picture. The cause is the part's two `ModuleSystemHeatColorAnimator` modules: they name their surfaces with `includedTransformList = WasteLights,WasteLightsGlow`
(and `FuelLights,FuelLightsGlow`), a key `StateDriverModules.Renderers` did not read (it read `includedRenderer` and, since plan 1472, `includedRenderers`). A colour on `_TintColor` with no filter
colours every surface, and a base-colour driver turns a surface into an additive plane (plan 1403): the whole part. The same family of fault as plan 1472's plural keys.

## Fix

`StateDriverModules.Renderers` also reads the `includedTransformList` / `excludedTransformList` keys (same comma-separated list, same meaning). General, no per-part case. The Near Future
pod's `ModuleAdvancedColorChanger.includedTransformList` is another path (an emissive changer, `AdvancedColorChangerBehaviour`) and is unchanged.

## Outcome

- Placed-mesh additive list of the container: only the four light meshes now (before: also `Container`); the picture shows the textured hull with the radiation sign and the fuel lights.
- `editor-catalogue` on the modded copy: failures 3 to 0 (`passed: true`).
- New test `A_heat_colour_animators_included_transform_list_filters_the_surfaces_it_colours`.
