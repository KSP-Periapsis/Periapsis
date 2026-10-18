# 354 - Island airfield and placed-scenery materials

**Status:** DONE (2026-10-18). Godot head and shared `data/` (Unity frozen, ADR-017). Branch `354-island-materials`.
**Fixes:** nothing in `known-bugs.md`.

## Goal (owner)

At the island airfield (plan 346) the runway is a grey blob without texture or markings and the control tower carries a big red square. Find the cause of each (a missing texture lookup, a shader family not mapped, wrong UVs),
fix the rule in the shared material and shader mapping, not per object, scan every plan 346 object for the same failure classes and report the counts before and after. Extra item from the owner, same area:
black streaks on the steepest slopes south of the runway.

## Method

`docs/analysis-tools/placedscan` gained three modes: `materials [regex]` (every material of every placed object: shader name, family, each texture slot with whether its pointer resolves and which texture it is, the scalar and colour values, the
per-submesh triangle counts, heights and vertex colours, and a summary of the failure classes), `shaderstates <regex>` (the shaders' own render state: blend factors, depth write, cull, queue tags, read through the type tree of `ShaderBundleBuilder`)
and `shaderdump <name>` (the whole `m_ParsedForm`). The Godot head gained diagnostics: `PERIAPSIS_FACILITY_TEXDUMP=<folder>` writes every facility texture as a PNG, `PERIAPSIS_SCENERY_HIDE=<words>` leaves out the materials whose
shader or name contains a word (to see which layer makes a picture), `PERIAPSIS_TERRAIN_NANCHECK=1` reports non-finite or zero normals, elevations and family weights per terrain chunk and the first steep vertex's latitude and longitude, and
`PERIAPSIS_TERRAIN_WEIGHTFIX=0` draws the terrain as it was before this plan (the before pictures). The `surface-objects` scenario gained the views `island-tower`, `island-runway` and `island-slope-a..d`.

## What the dump of the island says

`IslandAirfield` has 21 material entries over its meshes. Every texture slot that names a texture resolves (**0 unresolved of 752 slots; the 47 `_MainTex` slots that are null belong to colour-only materials**: the black monolith, pontoon
and strut metal, the UFO), so the cause is not a texture lookup in a second file or bundle. The textures sit in `sharedassets9.assets` (and `sharedassets0.assets` for the flare). The causes are in how the shaders are drawn:

| What the owner sees | Cause | Evidence |
|---|---|---|
| **Red square on the tower** | The tower beacon `model_runway_new_fx_flare_wide_02` (a 1.7 x 1.5 m quad on the mast) is a `MaskedTexture` material. The Godot builder drew it as a solid lit surface and ignored the texture's alpha, so the whole quad showed the flare's red RGB. The same quad is on each of the four mobile pads (twice each) and the shader `MaskedTexture`'s own state is `SrcAlpha OneMinusSrcAlpha`, depth write off, queue Transparent. | `placedscan materials`, `shaderstates MaskedTexture`; picture `island-tower` |
| **Runway a flat blob** | The whole deck (flat at 17.87 m, 2,739 of the ground mesh's triangles, 0.97 km2) is one submesh, material `KSP/Scenery/Diffuse Multiply`, texture a 1024 square dark asphalt noise (`terrain_grass00_new`, path id 1128) tinted by `_Color` (0.29, 0.40, 0.18, 0.40). The apron's paving, lines and the hangars' decals are the other submeshes and all draw. **There are no runway markings in the placed object's meshes or materials** (the `_decals` mesh is 6 m2 at the tower, a patch of the VAB decal atlas; the lines texture is used by 46 triangles of the apron). What the player sees is the deck's one dark, finely grained surface, which under a bright sky reads as a grey blob. | `materials IslandAirfield` (sub-mesh table: sub4 2,739 triangles, y -155 to 0, area 965,461 m2; sub0-3 the apron, 17 to 282 triangles) |
| (own find) A decal drawn as a solid or a glow | The island's structures mesh carries a `KSP/Scenery/Decal/Blended` material (the apron's painted squares) whose name does not contain "decal". The builder decided "decal" by the material name, and a material with a `_TintColor` property by "glow": this one was drawn **additively**. | `materials`: old glow -> new decal blend |
| (own find) Every tiled texture stretched once over its mesh | The facility builder did not apply a material's texture scale and offset (plan 222 did it for Unity only). **142 of 439** material entries have a non-unit `_MainTex` tiling (the mobile pads' deck `Wall` at 6 x 6, the ramps at (1, -1)). | `materials` summary |
| (own find) Standard-shader glass solid | 2 entries use `Standard` with `_Mode` 3 (transparent). | `materials` summary |

**What was tried and ruled out for the runway:** a true multiply blend for `Diffuse Multiply` (the name suggests one): it turned the deck pure black, and the shader's own state says it is not one (`shaderstates`: `Diffuse Multiply`
is `SrcAlpha OneMinusSrcAlpha` in the *opaque* queue with depth written, the same state as `Diffuse`, and its `_Opacity` is 1; only `Decal/Multiply` and `Mobile/Particles/Multiply` are products, `Zero SrcColor`). It is drawn
as the lit surface it is. Whether the original's deck is meant to be paler (the 0.4 in `_Color.a`) is not in the bytes; a reading of the original game would settle it (follow-up 1).

## Solution

- `data/Scene/SceneryMaterialRules` (new, shared by the heads): `DrawOf(MaterialData)` returns how a scenery material is composited (`Opaque`, `Cutout`, `AlphaBlend`, `Additive`, `Multiply`, `DecalBlend`) from the shader it names:
  `Decal/Multiply` and `Particles/Multiply` multiply; any other `Decal` blends; `MaskedTexture` blends; `Standard` reads its `_Mode`; the engine's cutout family cuts; additive families add; `Diffuse Multiply` and the rest are solid.
  `TilingOf` returns a texture slot's scale and offset. Plan 320's principle (the shader decides, not a stray `_Cutoff` value) is now the rule for every family, not only the alpha cut.
- `data/Shaders/ShaderBlendSummary` and `ShaderBundleBuilder.ReadParsedShaders` (new): the first forward pass's blend factors, depth write and queue of every player-file shader, read through the type tree already used to build the part-shader bundle.
  Not used at run time (the rule is a name rule, cheap); the test pins the rule against it.
- `godot/Scripts/FacilityTreeBuild`: builds by `DrawOf`; a `MaskedTexture` flare is unshaded, alpha blended, double sided, no depth write; decals and real multiplies go through the overlay shader; the texture scale and offset are applied
  (`Uv1Scale` and `Uv1Offset`; the images are stored first row first like the mesh's V, so they apply unchanged). `godot/Scripts/DecalShader` takes a blend (mix or multiply), a tint and a tiling.
- Terrain (the owner's extra item): `godot/Scripts/TerrainShader`, three robustness changes, each switched together by `weight_fix` for the before pictures:
  1. the family shares are made to sum to 1 (on a slope of 38 degrees or more the rock share is 1 and `rest` is clamped at 0.0001, so the noise that lowers `rock` had no family to hand the difference to; the ground was drawn with 40 to 100 % of its colour);
  2. the detail factor `m` is floored at 0.35 (the rock detail at strength 0.8, two lookups both in a dark crack, drove it below zero, which clamped to pure black; on a steep face the triplanar projection stretches those cracks into streaks);
  3. the ground noise floor goes from 0.1 to 0.3.

## Check

Counts over the 55 placed records (`placedscan materials`), per material entry:

| Failure class | Before | After |
|---|---|---|
| Unresolved texture pointers | 0 | 0 |
| Draw mode that disagrees with the shader (solid flare, solid or additive decal, solid glass) | 12 (9 flares, 2 glass, 1 decal as additive) | 0 |
| Texture tiling dropped | 142 of 439 entries | 0 |
| Stray `_Cutoff` cut (plan 320's class) | 0 | 0 |

Tests: `SurfaceMaterials354Tests` (18 cases): the rule by shader name, a stray `_Cutoff`, the Standard modes, the tiling; on the install, the rule against every placed object's shader that the player files carry
(a shader that blends by alpha in the transparent queue is exactly what the rule calls a decal or alpha blend, a product blend a multiply, an additive blend additive) and the flares and decal of the island and the mobile pads.

Pictures (normal quality, `PERIAPSIS_HUD=off`, scratch folder `r354/../t*`): `surface-island-tower.png` (before: a red octagon the size of the cabin; after: a small soft red glow with a white core at the mast top),
`surface-island-runway.png`, `surface-island-top.png`, `surface-mobile-pad.png` (lamps as glows, the deck's paving tiled), `surface-monolith.png`, `surface-arch.png`, `surface-second-centre.png`;
terrain: `bodylook` at lat -1.6351 lon 161.913 (the steep hill south of the island, 288 to 358 m, slopes past 53 degrees), 40 m above the ground: pixels under luminance 30 **2.25 % before, 0.08 % after**, under 50 35.0 % to 28.5 %;
200 m and 700 m unchanged. A mountain face (lat 0.1649 lon 169.1643, 3,020 m, `mtn-*` pictures): the same readings before and after (0.98 % under 30 at 40 m, 0.03 % at 300 m, none at 1,500 m; mean luminance 74.0 to 74.1), so the changes
do not alter ground that was not darkened. No streak was found on it; the near-black pixels the owner describes are the ones above (a steep hill's rock detail, which is dark only close up).

## Not done, with the evidence (follow-ups)

1. **The island deck's look.** Whether the original draws the deck paler (a 0.4 opacity over the terrain) or as dark as here is not in the bytes; there are no runway markings in the placed object.
   The pale grey of the island's ground itself is the biome dressing (plan 343) there; with `-look-biomes 0` the same hill is grass.
2. **The monolith's emissive pattern** (`Shader Forge/Monolith`: `_EmissiveMask`, tint (0, 0.06, 0), animated between 0.5 and 1) is faint by its own numbers and is not drawn; the slab reads black.
3. **Distance and near fade** (`_NearAlpha`, `_FarAlpha`, `_FarDistance` on the `Diffuse` family) are not applied.

## File changes

| File | Change |
|---|---|
| `data/Scene/SceneryMaterialRules.cs`, `data/Shaders/ShaderBlendSummary.cs` | New |
| `data/Shaders/ShaderBundleBuilder.cs` | `ReadParsedShaders` |
| `godot/Scripts/FacilityTreeBuild.cs`, `DecalShader.cs`, `FacilityTextures.cs` | Draw by rule, tiling, flare, overlay blends, texture dump |
| `godot/Scripts/TerrainShader.cs`, `TerrainNodes.cs` | Share, detail and noise floors; diagnostics |
| `godot/Scripts/SurfaceObjectsCheck.cs` | Tower, runway and slope views |
| `docs/analysis-tools/placedscan/Program.cs` | `materials`, `shaderstates`, `shaderdump` |
| `tests/Periapsis.Data.Tests/SurfaceMaterials354Tests.cs` | New |
| `docs/17-ksc-facility-data.md`, `docs/00-project-plan.md`, `godot/README.md` | Spec section 13.11, plan list, switches |

## Outcome

Measured 2026-10-18. `dotnet test Periapsis.sln` with the install: Data **1195** passed (18 new in `SurfaceMaterials354Tests`), Sim **3152** passed. Godot regression, one run each, normal quality: `site -site pad` (pad base: deck to base bottom 4.88 m, four edge rays 0.0 m,
no alpha-cut surface in the base), `decalfight` (excess flicker 0 at 2 m, 0.014 % at 60 m, held under 0.2 %), `grass` (green 57.3 %, grey 41.7 %, 29 of 29 ground surfaces with their mask, no texture without a loader): all pass.
