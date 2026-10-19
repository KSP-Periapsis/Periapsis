# 381-hub-highlight-craters: hub hover glow without z-fighting; craters on airless bodies that read by size and sun (Godot head, shared `data/`)

**Status:** DONE (2026-10-19). Branch `381-hub-highlight-craters`.

## Goal (owner)

1. The hover glow on space-centre buildings flickered on the surface. 2. The large airless moon looked like it had measles: craters as a dark circle in a light rim with a hard contrast. Craters should be shaded by the sun (one inner wall lit, the other in shade, stronger at a low sun), small ones shallow and invisible from far away, small ones brighter than the ground (fresh ejecta) and never dark dots, edges soft, contrast moderate.

## Diagnosis

- **Glow:** `FacilityPicker` put an additive standard material as `MaterialOverlay` on the facility meshes: the same triangles at the same depth as the surface, so the depth test flickered. The Unity head drew an inflated ghost (outline shell).
- **Craters:** switched off in turn at 100 km over the large moon (`PERIAPSIS_RELIEF=off`, `bodylook -look-heights 100000`): the picture is the same with relief off, so it is not plan 372's relief (2x exaggeration stays) and not plan 339/349's shader craters (they fade out by 30 m per pixel and are gone from orbit). It is **the body's colour map itself**: the install's map has its craters painted in as dark floors inside light rims with hard edges, and both the far globe and the far terrain (`base`, beyond the shader craters' range) draw it at full contrast.

## Change

1. **Glow** (`godot/Scripts/Hub/FacilityPicker.cs`): a spatial shader overlay per mesh that pushes each vertex out along its normal by a small amount, between 0.15 % and 0.8 % of the mesh's size in the world and 0.03 % of the camera distance (depth precision falls with distance), unshaded additive, no depth write. `PERIAPSIS_HIGHLIGHT=flat` draws the old coincident overlay for comparison. `ForceHover` (harness) hovers a facility by name; `-harness hub` with `PERIAPSIS_HOVER_SWEEP=1` takes `sweep-<facility>-near|far.png` of all 19 built facilities.
2. **Map craters from orbit** (`GlobeShader.Chunk.moon_map`, used by the globe and by the far terrain's `base`): the colour map is read at a blurred level (a texel `MapBlurPixels` = 9 pixels wide, never finer than mip 3, so a crater a few pixels across is gone and the screen-size fade is automatic) and at a level 1.3 octaves sharper (wide, soft edges); only 25 % of the band between them is kept (`MapCraterContrast`). The same band read as a height (a rim is higher than a floor) gives a slope added to the relief slope (`MapCraterBump`), so the light catches one inner wall and shades the other, with the sun taken from the light as the relief already does (a low sun makes it strong, an overhead sun none). Depth keeps to diameter because the slope is a contrast ratio, not a gradient per metre. Only bodies whose `BodyLook.Crater` is above 0 (strength scales both).
3. **Shader craters near the ground** (`TerrainShader.crater_layer`): visible only when wider than 4 pixels and whole at 18 (`CraterVisibility`); a **small** crater (radius under 70 m, mixing to 260 m) is fresh: a brighter floor and a faint halo (+30 % and +15 % before the 0.6 strength scale, youngest most), never darker; a **large** one has no tone of its own, its inner walls are lit or shaded by the sun along the ground (`WallShade`, with `WallSunStrength` going to 0 overhead), outer flank the other way, wide smooth edges. The sun is `relief_sun` in the body frame.
4. Rules and tests in `data/Geometry/TerrainShadingRules.cs` (`MapCraterContrast`, `MapCraterBump`, `MapBlurLod`, `CraterVisibility`, `SmallShare`, `WallSunStrength`, constants); `TerrainShadingRulesTests` (3 new). `PERIAPSIS_CRATERS=old` leaves the map unsoftened (before pictures).

## Not changed

Relief exaggeration (2x) and the horizon shadows: the pictures showed them not to be the cause. The lattice craters' cast shadow is the Lambert falloff of the lit wall, not a separate shadow map.

## Verification (pictures in the scratchpad `before-*`, `after-*`, `sweep-*`)

Moon (id 6) from `bodylook -look-heights 1000,20000,100000,600000`, map view from `-harness map`: before, craters read as hard dark dots in rims; after, small ones are gone, large ones are soft and lit from one side. 20 km and 1 km look the same as before at the chosen point (no craters in view there); near-ground lattice craters checked at 100 to 1500 m with `-look-biomes 0` (bright small craters, subtle). Hub: all 19 facilities near and far, no flicker or coincident-depth pattern; the glow outline now follows the building. Tests: see Outcome.

## Outcome

Targeted `TerrainShadingRulesTests` 35 of 35; full `dotnet test Periapsis.sln` with `PERIAPSIS_KSP_INSTALL` set: Data 1259 of 1259, Sim 3373 of 3373; `sim/` and `data/` build for net8.0 and netstandard2.1 (`Math.Log2` is not in netstandard2.1: `Math.Log(x, 2)`), `godot/` builds. Hub sweep: 19 facilities, no failures.
