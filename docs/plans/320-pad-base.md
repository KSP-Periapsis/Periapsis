# 320 - The launch pad's base is missing in the Godot head

**Status:** DONE (2026-10-16).

**Reported by the owner, 2026-10-16** (screenshot): in the Godot head the pad deck floats at its correct height; the structures around the flame trench, the raised
concrete that fills from the ground up to the deck and the upper part of the crawlerway ramp (the ramp walls ended in mid-air) were not drawn.

## Where the pieces were lost: nowhere before the draw

Plan 287's census compared the Godot build with the extractor's own output, so a loss in the extractor would have been invisible to it. The tier-3 pad prefab
(`LaunchPadLevel4`) was walked straight from the scene file instead: every GameObject, active or not, with its MeshFilter and MeshCollider mesh and its world bounds
composed down the transform chain; every mesh was decoded and its header bounds compared with the decoded bounds.

| Object | Mesh | World size (m, Unity axes) | Extracted | Drawn |
|---|---|---|---|---|
| `obj_pad` (`ksp_pad_launchPad/launchpad`) | `obj_pad`, 1274 vertices, 1230 triangles | X 40.5, Y 4.9 (591.6 to 596.5), Z 82.4 | yes | **almost all of it cut away** |
| `launchpad_shoulders` | 390 vertices, 2 submeshes | X 40.0, Y 4.8, Z 54.9 | yes | drawn |
| `launchpad_ramps` (prefab root's `model_launchpad_ground_v46n`) | 372 vertices, 2 submeshes | X 59.7, Y 1.3, Z 25.1 | yes | drawn (the ramp walls) |
| `Launch Pad Grate` | 8 vertices | 12.8 x 12.8 | yes | drawn: this was the "deck" floating in the picture |
| `Launch Pad` (collider only) | `collider_pad`, 161 vertices | same bounds as `obj_pad` | collision only, by design | not drawn, by design |

`obj_pad` is the whole pad: the deck plate with its slotted pattern, the flame trench, the trench's side walls and the raised concrete block under all of it (4.88 m
from ground to deck, 622 upward-facing and 570 wall triangles). Nothing was lost to tier choice (the harness builds tier 3, the install's top tier), LOD selection
(the pad has no LOD group), the inactive flag (all of these are active; the only inactive pad objects are `wreck`, `VHS_camcoder` and a flare), a skip filter, mesh decoding
(header and decoded bounds agree for all nine meshes checked), the material lookup or the placement.

## Cause

The Godot facility builder drew any material that has a `_Cutoff` property as an alpha cutout (`AlphaScissor` at that value). `obj_pad`'s material is a
`KSP/Scenery/Bumped Specular` (read from the Shader object it points at, `sharedassets0.assets` 1911): its shader never reads `_Cutoff`, the property is a leftover with
the value 0.481, and the alpha channel of its texture is not a cutout mask. Cut by it, everything but the slotted deck plate's brightest texels disappeared, which is the plate
in the owner's picture; the grass of the ground showed through where the base should be. Rendering the same scene with the scissor off (a diagnostic run) gave back the whole
base, the trench, the trench walls and the ramp top at once, so no other piece was missing.

The rule was wrong for every facility, not only the pad. Of the material entries in the tier prefabs only the shaders `KSP/Alpha/Cutoff`, `KSP/Alpha/Cutoff Bumped` and the
engine's `Legacy Shaders/Transparent/Cutout/Bumped Diffuse` (the pad grate) cut by alpha; the others that carry a `_Cutoff` value use `KSP/Bumped` (15 entries),
`KSP/Scenery/Bumped` (54: building walls and rooms), `KSP/Scenery/Bumped Specular` (1) and `Legacy Shaders/Bumped Diffuse` (12), counted over the three tiers of every facility
(the data test pins "more of them are not cutouts than are").

## Fix

- `data/Scene/ShaderObjectName.cs` (new): reads a compiled Shader object's declared name (`m_ParsedForm.m_Name`) from its bytes, without a type tree. The name sits behind
  the sub-shaders, so it is found by its tail: the chain of `m_CustomEditorName`, `m_FallbackName`, `m_Dependencies` and the bool, ending on the `platforms` array `{4, 15}`
  that follows it in all 243 player-file shaders (docs/27 section 3.5). Checked against the shader bundle's own index of 243 names (read through the type tree): 243 of 243
  equal. It also reads the four shaders the scene materials use from the install's `Resources/unity_builtin_extra`.
- `FacilityModelExtractor` resolves each material's shader pointer to that name (cached per file and path id) and sets `MaterialData.ShaderName` and `Family`
  (`MuMeshExtractor.FamilyFromShaderName`, made public; it now also reads the engine's `Cutout` in a shader name as the cutout family).
- `godot/Scripts/FacilityTreeBuild.cs`: a surface is alpha-scissored only when its shader is a cutout (still by `_Cutoff` when no name could be read), and a material whose
  shader blends by alpha (`Legacy Shaders/Transparent/Diffuse` on the level-2 service bars, `KSP/Alpha/Translucent`) is drawn with alpha blending instead of opaque.

## Check

- Data test `PadBase320Tests` (real install): the base objects are extracted with mesh data (vertex counts) and every material of `obj_pad`, `launchpad_shoulders` and
  `launchpad_ramps` names a non-cutout shader; the deck's `_Cutoff` property is present yet its shader is `KSP/Scenery/Bumped Specular`; the grate is the cutout; every
  facility material resolves a name; every one of the 243 player shaders reads. With the name resolution switched off the first two fail (`ShaderName` is null), as before the fix.
- Godot `site` pad from the crawlerway side (`PERIAPSIS_SITE_CLOSE=crawler`, 62 m west of the vehicle and 34 m up): before, the deck was a floating slotted plate with the
  ramp walls ending in mid-air; after, the raised pad fills from the ground to the deck, with the trench, its side walls and the ramp top reaching the deck edge.
- `site` JSON `padBase` (new): deck top to base bottom 4.88 m; a ray cast down just inside each of the deck's four edge vertices hits the base top 0.0000 m under that vertex
  (east, west, north, south; limit 0.5 m); no alpha-cut surface in the base meshes. The ray cast alone passes before the fix too (the geometry was always there): the
  alpha-cut check is what fails before.
- Other facilities: the object census (`PERIAPSIS_FACILITY_CENSUS`, 645 lines) is identical before and after once Godot's auto-numbered node names are normalised: no object,
  mesh or surface count changed, as expected for a draw-mode fix. What changed is the draw mode of the materials listed under Cause.

## Regression (once, at the end)

`dotnet test Periapsis.sln`: Data 1028 passed, Sim 2877 passed. Godot `site` (exit 0, deck gap 0.1187 m against 0.1208 m, within 5 mm), `hub` (passed), `grass` (green
53.2 %, grey 36.4 %, 29 of 29 ground surfaces with their mask), `decalfight` (exit 0), `pad-idle` (13.7071 m at start and end), `launch` (30 s: 3895.4951 m, 264.8435 m/s;
plan 294 had 3895.4963 m, 1 mm of earlier drift).
