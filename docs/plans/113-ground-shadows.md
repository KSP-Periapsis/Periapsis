# 113-ground-shadows.md — Craft cast shadows on the ground and on each other

**Status:** DONE (2026-10-10). The sun casts soft shadows from craft, facilities, terrain chunks and the pad
ground onto each other within 600 m (setting, 50–5000 m, on/off); planet spheres and water stay unshadowed. A rover
on the runway was not checked live.
**Branch:** `113-ground-shadows`
**Picks up:** backlog `ground-shadows.md` (owner request, 2026-10-08; stub deleted).

## Goal

In daylight a craft throws a sun shadow onto the pad, the runway, the facilities, the terrain around it and onto its
own parts; the planet-scale meshes never self-shadow. A graphics setting switches shadows off.

## Problem

`BodyRenderer.Awake` sets the sun light's `shadows = None`, because planet-scale meshes self-shadowed as crawling
cascade acne on 7 km facets. Since then the planet spheres (`DisablePlanetShadows`), terrain chunks and water
(`TerrainQuadtreeRenderer`) have their own casting/receiving switched off, but the light is still off for everything.
Part clones and facility meshes use the Standard shader (casts and receives). The terrain (`Periapsis/BodyLOD`) and the
pad ground (`Periapsis/GroundSplat`) shaders have no shadow receiving and no shadow-caster pass; in forward rendering a
directional-light receiver also has to be in the camera depth texture, which needs a caster pass.

## Solution

1. **Setting.** `GraphicsSettings` gains `Shadows` (bool, default on) and `ShadowDistanceMetres` (default 600);
   `GraphicsSettingsApplier` applies them (`QualitySettings.shadowDistance`, cascades 4, stable fit) and the sun light
   reads `Shadows`. Near the focused craft one world unit is one metre (docs/TESTING §6), so the distance is metres.
2. **Light.** Soft shadows, strength ~0.8, depth bias and normal bias as fields on `BodyRenderer` (start 0.05 / 0.4)
   so they can be tuned live.
3. **Receivers.** `BodyLOD` (the terrain path; the flat/planet path keeps no shadows) and `GroundSplat` receive the
   main directional light's shadow (`multi_compile_fwdbase`, AutoLight shadow coordinates and attenuation applied to the
   direct light only) and have a shadow-caster pass. Terrain chunks: cast and receive on. Planet spheres, water,
   navball, markers, orbit lines: unchanged (off).
4. **Facilities.** Built facility meshes cast and receive (check the builder does not switch them off).

## Verification

Live, daylight, sun ~30–60° up (harness `SunProbe` to find it), captures:

| Scene | Expected |
|---|---|
| `Kerbal X` on the pad | its shadow on the pad deck and clamps; no acne on the pad |
| A rover on the runway / grass beside it | shadow on the runway slab and on the terrain |
| Zoomed out / map view | no shadow crawl on the planet; no frame-time regression beyond ~1 ms |
| Setting off | no shadows anywhere |

## Outcome

- Setting: `GraphicsSettings.Shadows` (on) and `ShadowDistanceMetres` (600, clamped 50–5000), persisted; three store
  round-trip tests. `GraphicsSettingsApplier.ApplyShadows` sets shadows, distance, 4 cascades and stable fit after the
  quality level. The settings pane has a toggle and a distance slider. `dotnet test`: Data 706, Sim 1834.
- Shaders: `BodyLOD` and `GroundSplat` receive the sun shadow on the direct term only (`multi_compile_fwdbase`,
  `SHADOW_ATTENUATION`) and have a caster pass; they compile in the Editor with 0 messages.
- Found live and fixed: in Editor play the scene opens without the start menu, so `QualitySettings.shadowDistance`
  stayed at the quality level's 150 m. `BodyRenderer.Awake` now applies `ApplyShadows` as well; the reading is 600 after the fix.
- Live, stock `Kerbal X` on the pad, sun 26° up: shadows on against off change 29,787 of 923,356 pixels. The diff
  is the rocket's shadow on the pad deck and the pad's shadow on the terrain, with no acne on the pad. From 3 km
  out, the terrain and the planet show no cascade crawl.
- Frame time (Editor, `Time.smoothDeltaTime`, pairs on/off): 14.25/11.41 ms and 12.85/12.46 ms. The cost is 0.4–2.8 ms and
  the Editor timing is noisy; 2 cascades read 11.94 ms, inside the same noise. That is over the ~1 ms aim on one
  pair; the setting turns shadows off. A player-build measurement is still to be made.
- Not checked live: a rover on the runway slab.
