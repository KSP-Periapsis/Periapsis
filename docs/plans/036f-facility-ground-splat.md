# 036f-facility-ground-splat.md — Textured ground surfaces

> Follow-on bug fix to **036e**. Buildings now show their real materials; the ground surfaces under
> them, and the paved connectors between them, do not. This plan renders the ground's own splat
> materials rather than the flat tint they fall back to today.

## Goal

The ground belongs to the building surfaces: runways read as dark tarmac with markings, the
surrounding ground reads as grass, and the connector fillers between buildings read as grass/tarmac
pavement — instead of 036d's flat per-facility tint.

## Problem

### Observed symptom

"Buildings look textured correctly, but the ground part of the buildings are not textured correctly."
Every ground-plane mesh in the KSC cohort renders as a flat tint: the building groundplanes
(`AC_lev1_groundplane`, `VAB_lev2_groundPlane`, `LP_ground`, …), the runway sections
(`End09_Mesh`, `Section1_Mesh`, …), the crawlerway, and all eight connectors' shared fillers
(`grounds_3sided`/`grounds_4sided`).

### Root cause

A probe over sharedassets9 (all 33 tier prefabs + the 4 distinct connector prefabs) shows that
**every ground material uses a splat terrain shader**, not a simple textured shader:

- Texture properties are `_BlendMaskTexture`, `_FarGrassTexture`, `_NearGrassTexture`,
  `_TarmacTexture`, and there is **no `_MainTex`** on any of them.
- `FacilityMaterialBuilder.BuildMaterials` (`unity/Assets/Periapsis/Scripts/SpaceCenter/FacilityMaterialBuilder.cs:38`)
  builds every material as `Shader.Find("Standard")` and only binds `_MainTex` and `_BumpMap`
  (lines 41–42). A material with neither falls through to the flat per-facility tint (line 45).
  Since the splat materials have no `_MainTex`, every ground mesh renders tinted.

The data pipeline is **not** the blocker — verified by probe:

- `_BlendMaskTexture`: 2048×2048 `DXT1Crunched`, 12 mips, name `x1FillerGRassMask`.
- `_NearGrassTexture` / `_FarGrassTexture`: 2048×2048 `DXT1`, name `terrain_grass00_new`
  / `terrain_grass00_new_detail`.
- `_TarmacTexture`: 256×256 `DXT1`, name `ksc_exterior_terrain_asphalt`.
- All four decode via the existing `FacilityTextureDecoder`, and all four are carried in
  `FacilityModelResult.TextureReferences` (the extractor collects texenv PPtrs irrespective of
  property name — `data/Scene/FacilityModelExtractor.cs:560`). `FacilityTextureLoader.CreateUnityTexture`
  already handles `DXT1Crunched` via `LoadRawTextureData` on a `DXT1Crunched` texture.
- Texenv scale/offset on these materials is identity for mask/grasses, `(0.5,0.5)` for tarmac;
  the explicit tiling factors live in `m_Floats`: `_Tiling`=0.3, `_NearGrassTiling`=0.5,
  `_FarGrassTiling`=0.005, plus `_FarGrassBlendDistance`=125, `_Cutoff`=0.5.

The property family (`_deepStart`…`_snowStart`, `_steepPow`, `_UnderwaterFogFactor`, `_RimFalloff`)
is the game's planet terrain shader reused on the flat KSC grounds. Reproducing that shader's
algorithm is foreclosed by provenance (ADR-010 — compiled game code, no public spec), exactly the
reason 036e §"Deliberately not in this milestone" excludes the original's 27 shaders. So this plan
does **not** reconstruct it; it maps the splat data onto the project's own small shader, the same
working answer 036e uses for the buildings (own shader over reference data, independent of the
original's math). Ground fidelity here is an approximation, not a reconstruction — the same framing
plan 009 uses for terrain colouring.

### Why this matters

036e's acceptance criterion #1 is *"The runway is dark tarmac with painted markings, not one flat
colour."* That check is exactly what is failing. The ground surfaces are a large fraction of the
KSC site's visible area; flat-tinting them leaves the hub visibly incomplete against the now-textured
buildings.

## Solution

Add the project's own **splat shader** and teach `FacilityMaterialBuilder` to use it for any material
whose property set includes `_BlendMaskTexture`.

### New shader: `Periapsis/GroundSplat`

A single-pass Lambert shader in the same style as `BodyLOD.shader`/`Water.shader` (ForwardBase,
`#include "UnityCG.cginc"`, opaque geometry queue). Properties:

- Textures: `_BlendMaskTexture`, `_NearGrassTexture`, `_FarGrassTexture`, `_TarmacTexture`.
- Channel selector: `_MaskChannel` (float 0–3, default 0 = R) — which mask channel drives the
  tarmac/grass split. The mask is `DXT1Crunched` and cannot be inspected data-side, so the channel
  is a tunable; the human flips it in-Editor if the first choice reads inverted.
- Tiling: `_Tiling` (tarmac), `_NearGrassTiling`, `_FarGrassTiling`, each defaulting to 1.
- Blending: `_Cutoff` + soft edge (default 0.5), `_FarGrassBlendDistance` (default 125) — ramps
  near-grass into far-grass with view distance so the 2048 detail reads as texture at range.
- Tints: `_Color` (overall), `_GrassColor`, `_TarmacColor`.

Fragment: read mask channel → smoothstep split between tarmac and grass; grass = lerp(near, far,
distance ramp); albedo = lerp(grass·_GrassColor, tarmac·_TarmacColor, mask) · _Color; Lambert
diffuse with an ambient floor (as `BodyLOD.shader`). No normal map, no fog, no ForwardAdd pass in
this milestone — the ground is a large flat surface lit by the main directional light.

Deliberately **not** carried across: the terrain-fade scalars (`_deepStart`, `_snowStart`, `_steepPow`,
…) have no sensible Standard/GroundSplat mapping and are left unread, matching 036e §Block 5's
"map only what is defensible; leave the rest."

### `FacilityMaterialBuilder` splat branch

In `BuildMaterials`, detect the splat family by scanning `entry.Material.Properties` for a Texture
property named `_BlendMaskTexture`. If present:

- Build with `Shader.Find("Periapsis/GroundSplat")`.
- Bind all four textures by property name through the existing TextureIndex → `TexturePPtrs` →
  refKey → `FacilityTextureLoader.GetTexture` chain — `TryBindTexture` already takes an arbitrary
  property name, so this is four call sites, not new machinery.
- In the scalar loop, map `_Tiling`/`_NearGrassTiling`/`_FarGrassTiling`/`_Cutoff`/
  `_FarGrassBlendDistance` to the matching shader floats (still guarded by `Floats.Length`).
- In the colour loop, in addition to `_Color`, map `_GrassColor` and `_TarmacColor`.
- Never fall through to the flat tint when a splat material's textures resolve. If a splat texture
  fails to resolve, the existing `TryBindTexture`-returns-false handling degrades to the tint
  exactly as before (036e rule: missing texture → 036d tint, never magenta).

Buildings keep the current `_MainTex`/`_BumpMap` Standard path untouched; the splat branch is gated
on the `_BlendMaskTexture` marker so no `_MainTex` material is affected.

### Blob cache / decode

No data-side changes at all. The four textures are already decoded, cached under
`textures/facilities/`, and bound by refKey. The mask (crunched) uploads as `DXT1Crunched` and
decompresses on the GPU, exactly as `BodyTextureLoader` already handles crunched body textures.

### The seam to check at review (per how-to-implement-a-plan)

The two blocks agree about **the UV domain**: the shader samples `_BlendMaskTexture` in mesh UV
space (identity texenv scale), and tarmac/grasses at UV × their tiling scalars. The mesh UVs on the
ground planes are the thing that decides whether the tarmac tile (0.5 texenv scale vs `_Tiling`
0.3) lands on the runway correctly — flag a `_TarmacTiling` refinement only if in-Editor the
runway reads wrong. Also the mask channel: if the runway reads as grass and the field as tarmac,
it is the `_MaskChannel` flip, not a data error.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `unity/Assets/Periapsis/Shaders/GroundSplat.shader` | New | The project's own splat shader; `Periapsis/GroundSplat` |
| `unity/Assets/Periapsis/Shaders/GroundSplat.shader.meta` | New | Unity GUID; model on `Water.shader.meta` format |
| `unity/Assets/Periapsis/Scripts/SpaceCenter/FacilityMaterialBuilder.cs` | Modify | Splat branch: detect `_BlendMaskTexture`, bind 4 textures/5 scalars/3 colours onto `Periapsis/GroundSplat` |
| `docs/00-project-plan.md` | Modify | Record the ground-splat follow-up (number + denominator) |
| `tests/Periapsis.Data.Tests/ConnectorProbeTests.cs` | Delete | Throwaway probe; not to be committed |

No `sim/`/`data/` changes → no `unity/sync-plugins.ps1` needed (but Gate runs it anyway if any data
file moved).

## Implementation Order

1. `GroundSplat.shader` — a buildable shader with defaults that render sensibly before any binding
   (mask channel R, tilings 1, tint white).
2. `.meta` for the shader.
3. `FacilityMaterialBuilder` splat branch as specified; keep the Standard path byte-identical.
4. Delete the throwaway probe test.
5. `docs/00-project-plan.md` note.

## Verification

### Automated

| Check | Expected |
|---|---|
| `dotnet test Periapsis.sln` | green — no data-side change, all 544+1050 existing tests pass |
| `tmp-unity-compile.ps1` (C# 9 harness) | 0 warnings, 0 errors — `FacilityMaterialBuilder.cs` still compiles |
| Unity compile only, per AGENTS.md | the `.shader` itself compiles only where shaders do — the Editor |

### In the Editor — the only check that decides whether it worked

| # | Check | Independent correct answer |
|---|---|---|
| 1 | The runway reads as dark tarmac, not flat colour | 036e acceptance #1, unchanged |
| 2 | Breaking nothing else: buildings still textured, no magenta anywhere | Only a failing `TryBindTexture` yields tint; a wrong channel yields grass/tarmac swap, not magenta |
| 3 | If the field reads as tarmac and the runway as grass: set `_MaskChannel` to the other channel in the Inspector | Independent: swapping is a property edit, not a shader edit |
| 4 | Ground frame cost | one additional texture sample per ground fragment; grounds are large but static — measure with `Time.smoothDeltaTime` in a separate call if it matters |

### Regression

`.mu` materials and `MaterialBuilder` untouched; body textures and scaled-space materials
untouched; `tools/Validate --profile m1-gate` unaffected (no sim change).

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Mask channel semantics guessed (crunched, can't inspect data-side) | Low | `_MaskChannel` float; a wrong guess reads as swapped grass/tarmac, fixed in the Inspector, and only the default is at stake |
| Tarmac tiling double-scaled (texenv 0.5 vs scalar `_Tiling` 0.3) | Low | Shader uses the explicit scalar tilings; if the runway looks wrong in-Editor, add `_TarmacTiling` — one line, flagged at review |
| Scope creep toward the original's planet-terrain shader | Medium | Explicitly out of scope (ADR-010); ground fidelity is an approximation — same framing as plan 009 |
| Far-grass distance ramp is invented behaviour | Low | `_FarGrassBlendDistance` exists in the data; ramp is a defensible reuse, cosmetic at worst |
| Standard/ForwardAdd absence on huge ground planes | Low | Main-light-only is consistent with `BodyLOD.shader`'s own flat path; revisit only if unlit ground is reported |

## Future Enhancements

1. `_GrassNormal`/`_FarGrassNormal`/`_TarmacNormal` (census: 104 each) once the ground needs relief.
2. Thread texenv scale/offset through `MaterialProperty` instead of relying on scalars alone.
3. Mipmap/crunch memory tuning for the 2048 mask (036e risk register item).