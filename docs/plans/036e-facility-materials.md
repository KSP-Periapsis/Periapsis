# 036e-facility-materials.md — Textured buildings

> **Status: planned; research complete, implementation not started.** Milestone **e** of `docs/plans/036-facility-geometry.md`.
> Depends on **036d**. This was the only milestone in the set that could not start from a finished
> specification — `Material.m_SavedProperties` and `Renderer.m_Materials` were both undecoded. Both now
> are (see below), so every block here is implementation against a finished spec.
>
> **UNBLOCKED — the research landed.** `docs/14` §7.18 (`Material.m_SavedProperties`, and the texture
> census) and §7.19 (`Renderer`/`MeshRenderer`, `m_Materials`, and the material→submesh rule) close
> §8 item 19 in full. **Blocks 1 and 2 collapse into reading those two sections**; blocks 3–5 proceed.
> Three findings change this plan's text, so read them before starting:
>
> 1. **`m_TexEnvs` is `PPtr<Texture>`, not `PPtr<Texture2D>`.** 10 of 2,678 corpus references resolve to
>    `Texture2DArray`, `Cubemap` or `RenderTexture`, each under a property name implying that class.
>    Block 3's `SceneMaterial` must not hard-cast; block 1's stated oracle ("must resolve to `classId 28`")
>    was too narrow and is corrected in §7.18.
> 2. **Block 2's cardinality check needs the static-batch window.** The 51 renderers with fewer materials
>    than submeshes are statically batched into a shared mesh, not anomalies; the rule is
>    `material i → submesh m_StaticBatchInfo.firstSubMesh + i`. A plain equality test reports false
>    failures. The 616/603 question this plan raises is answered in §7.19.8: all 13 are collision/FX
>    nodes with a filter and no renderer, so **iterate renderers, not filters**.
> 3. **Block 4's memory budget:** the facility cohort is **441.4 MiB resident** against 179.5 MiB stored,
>    a 2.5× gap caused entirely by 28 crunched textures (9.1 MB → 283.8 MB). `StreamingInfo.size`
>    under-counts by ~275 MB. This is the risk register's High item, now measured rather than assumed.
>
> Original registration, kept for provenance: `docs/14-planetary-scene-data.md` §8 item 19 and
> `docs/00-project-plan.md` §10 item 37.

## Goal

The buildings have their own surfaces — the assembly building's concrete, the hangar's cladding, the
runway's tarmac and its painted markings — instead of the neutral material 036d ships them with.

## Problem

`docs/17` establishes that facility geometry is inline `Mesh` data, and `docs/20` made it readable. It
says almost nothing about *appearance*, and what it does say stops one field short of useful:

- **`Material` is decoded as far as `m_Shader` and no further.** `docs/14` §7.11 gives `m_Name` (aligned
  string) then `PPtr<Shader>`, and then states plainly: *"`m_ShaderKeywords`, `m_LightmapFlags`, …,
  `m_SavedProperties` follow — not decoded here."* `m_SavedProperties` is where the texture references,
  colours and floats live. Without it a material is a name and a pointer.
- `docs/analysis-tools/assetprobe/Material.cs:4` says the same from the tooling side: *"Only reads `m_Name` + `m_Shader`;
  `m_SavedProperties` (texture/float/colour property maps) is not decoded here."*
- **`Renderer`'s own field layout is not decoded either.** `docs/14` §7.17.5's scope caveat is explicit
  that the `m_Materials` `PPtr` was located by a **blind offset scan** (offset 68 in the `MeshRenderer`,
  same offset for both bodies tested) and is therefore *not* part of §7.17.2's validated 13,919
  denominator. One `PPtr` at a scanned offset is not a material **array**, and a facility mesh with 27
  submeshes (`docs/20` §10's `VAB_lev1`) needs up to 27 of them.
- **`Shader` itself is not decoded and is explicitly a substantial task.** §7.11 records that `Shader`'s
  on-disk layout does not put `m_Name` where the public type tree implies, because `SerializedShader`
  (passes → programs → property tables) is read first, and calls decoding it properly *"a substantial task
  of its own; not attempted here."*

The good news, and the reason this milestone is tractable at all: **the shader name turns out not to be
needed.** `unity/.../MaterialBuilder.cs:37` already builds every `.mu` material with
`new Material(Shader.Find("Standard"))` and maps properties onto it by name — the project's established
answer is to map onto Unity's Standard shader rather than reproduce the original's 27 shaders
(`docs/00-project-plan.md` §4.2). Property names come from `m_SavedProperties`'s own entries, not from the
`Shader` object. So `SerializedShader` can stay undecoded and this milestone sidesteps the one genuinely
large piece of format work in the area.

Also already built, and reusable unchanged: `data/Scene/SceneTexture2D.cs` (the `Texture2D` field layout,
`docs/14` §7.3), `data/Scene/SceneTextureStream.cs` (inline and `.resS`/`.resource` pixel reads),
`data/Scene/BlockDecoders.cs` (DXT/BCn and the rest), `data/Scene/BodyTextureCatalog.cs` (name-indexed
catalogue), and on the Unity side `MaterialBuilder` and `TextureLoader`.

## Solution

### Block 1 — Specify `m_SavedProperties` (research, produces a spec section)

A bounded piece of reverse-engineering under `docs/05`'s method, landing as a new `docs/14` subsection
with confidence labels and denominators, in the same style as §7.17. The shape to establish is Unity's
`SerializedMaterialProperty` set: `m_TexEnvs`, `m_Floats` and `m_Colors`, each a vector of entries keyed
by a property name, plus whatever sits between `m_Shader` and it (`m_ShaderKeywords`, `m_LightmapFlags`,
`m_EnableInstancingVariants`, `m_DoubleSidedGI`, `m_CustomRenderQueue`).

The oracles, in order of strength — a layout that satisfies these is not a plausible guess:

1. **Class agreement on every texture reference.** Each `m_TexEnvs` entry's `PPtr` must resolve, through
   036a's workspace, to a `classId 28` (`Texture2D`) object. This is the same test `docs/14` §7.17.2 used
   to settle 1-based indexing, and it is the one that makes a wrong offset fail loudly: a misaligned read
   produces references that do not resolve to textures.
2. **Property names must be plausible shader property names**, and must recur across unrelated materials —
   `_MainTex`-shaped identifiers appearing on many materials at the same relative position, not random
   strings. §7.11 already observed `_MainTex` and `Sprite Texture` sitting in shader property data.
3. **The resolved textures must parse.** `SceneTexture2D.Parse` is already corpus-validated, so a texture
   reference that lands on a real `Texture2D` yields plausible dimensions and a known `m_TextureFormat`.
   A wrong `PPtr` does not.
4. **Exact byte consumption** of the whole `Material` object against the object table's `byteSize`, the
   same bar `docs/20` §2 sets — with a slop histogram, not a tolerance.

Report the denominators: how many `Material` objects the corpus holds, how many parse exactly, how many
texture references resolve, how many property names recur and where. Facility materials specifically get
their own count, since that is the cohort this milestone consumes.

### Block 2 — Specify `Renderer.m_Materials` properly

Replace the blind-scan offset with a decoded layout: `MeshRenderer` (`classId 23`) and its
`vector<PPtr<Material>> m_Materials`. Validation is a joint constraint rather than a single offset —
the vector length must be consistent with the mesh's own submesh count read through the sibling
`MeshFilter`, and **every** entry must resolve to `classId 21`. `docs/14` §7.15.3's blind-scan
false-positive floor and `docs/17` §9 item 6 (a `PPtr`-shaped hit at the same offset in two files
resolving to two unrelated objects) are the recorded reasons a scan alone is not evidence.

Note the count mismatch to explain rather than smooth over: `docs/17` §8.3 finds **616** `MeshFilter` and
**603** `MeshRenderer` across the 33 tier prefabs. Thirteen nodes have one and not the other. Whatever the
explanation, the accounting must close.

### Block 3 — Read materials in `data/`

- `data/Scene/SceneMaterial.cs` — `classId 21` per block 1's spec, emitting the **existing** neutral DTO:
  `data/Model/MaterialData` with `MaterialProperty(name, kind, floats | textureIndex)` and
  `MaterialPropertyKind { Color, ScalarEnum, Scalar, Texture }`. That DTO already models exactly this
  content and `MaterialBuilder` already consumes it, so no new shape is invented.
- `data/Scene/SceneMeshRenderer.cs` — `classId 23` per block 2, yielding the material list per renderer.
- Texture references become `(container, pathId)` pairs rather than file paths, because scene textures are
  references, not filenames. `ModelExtract.TextureRefs` is a `IReadOnlyList<string>` of `.mu`-style paths
  and `ResolveTextures(dir)` resolves them against a directory — that path does not fit. The facility
  extract carries its own resolved-texture list alongside, and 036c's extractor is extended to populate
  `MeshData.MaterialIndices` per submesh, which is already an optional field on the DTO and already
  documented as *"used to assign correct materials to each mesh in the hierarchy."*

### Block 4 — Decode and cache the textures

Reuse, do not rebuild: `SceneTexture2D.Parse` → `SceneTextureStream.ReadPixels` → `BlockDecoders` →
`DecodedTexture`, then `data/Cache/DecodedTextureCache.cs` for the blob. `CacheLayout` already has a
`textures` subdirectory; facility textures key the same way body textures do, through
`GenerateCacheKeyForNamedEntry(containerPath, entryName)` with the `pathId` as the entry name.

Facility textures are large and there are many of them. Decode on workers through
`LoadingSceneManager.RunParallelPhase` with the existing millisecond budget, upload on the main thread —
the `BodyTextureLoader.PreheatTextureAsync` → apply split, which already exists for exactly this.

### Block 5 — Build the materials in Unity

Mirror `MaterialBuilder`: `Shader.Find("Standard")`, `_MainTex` from the texture property, `_BumpMap` where
a normal map is present, `_Color` from the colour property, scalars onto `_Glossiness`/`_Metallic` where the
mapping is defensible and left alone where it is not. `docs/plans/005-scaled-space-normal-maps.md` is the
precedent for identifying a normal map, and it did so by **position** because it had no property names;
here the property name is available, which is strictly better evidence, and the positional heuristic is not
needed.

036d's neutral per-facility tint becomes the fallback for a material that fails to resolve, so a missing
texture degrades to today's appearance rather than to magenta.

### Deliberately not in this milestone

- **No `Shader` decode.** Not needed, for the reason given above, and `docs/14` §7.11 already scoped it as
  substantial. If a material's shader identity ever becomes load-bearing, that is its own plan.
- No reproduction of the original's 27 shaders (`docs/00` §4.2). Mapping onto Standard is the project's
  established answer for `.mu` materials and stays the answer here.
- No specular/alpha/particle shader families beyond what Standard covers.
- No `SkinnedMeshRenderer` materials beyond what block 2's layout happens to share — 036c owns whether
  those 12 meshes are reached at all.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `docs/14-planetary-scene-data.md` | Modify | New subsections for `m_SavedProperties` and `Renderer.m_Materials`, with denominators |
| `docs/analysis-tools/assetprobe/Material.cs` | Modify | New probe modes for the block 1/2 research — the probe stays the research instrument |
| `data/Scene/SceneMaterial.cs` | New | `classId 21` → `MaterialData` |
| `data/Scene/SceneMeshRenderer.cs` | New | `classId 23` → material list |
| `data/Scene/FacilityModelExtractor.cs` | Modify | Populate `MaterialIndices`; carry resolved texture references |
| `unity/.../SpaceCenter/FacilityModelBuilder.cs` | Modify | Apply materials instead of the neutral tint |
| `unity/.../FacilityMaterialBuilder.cs` | New | Mirrors `MaterialBuilder` for scene-sourced materials |
| `unity/.../LoadingSceneManager.cs` | Modify | A facility-texture phase |
| `tests/Periapsis.Data.Tests/SceneMaterialTests.cs` | New | Block 1's oracles, with denominators |
| `tests/Periapsis.Data.Tests/SceneMeshRendererTests.cs` | New | Block 2's joint constraint; the 616/603 accounting closed |
| `docs/00-project-plan.md` | Modify | Record the milestone and §4.2's shader status |

## Implementation Order

1. **Block 1 research** — probe modes, then the spec section. **Stop and get the spec reviewed before
   implementing against it.** A layout that is merely plausible is the exact failure `docs/20` §8.1
   documents: 2,155 of 2,156 all-zero blocks hid a 20-byte error with no local symptom.
2. **Block 2 research**, same gate.
3. `SceneMaterial` + tests.
4. `SceneMeshRenderer` + tests, and the 616/603 accounting.
5. Texture decode and cache.
6. `FacilityMaterialBuilder` and the extractor's `MaterialIndices`.
7. Wire into 036d's site build; in-Editor verification.

## Verification

### Corpus (blocks 1–4)

| Check | Expected |
|---|---|
| `Material` objects parsed with exact byte consumption | all of them, slop histogram a single bucket at 0 — denominator measured in block 1 and stated |
| `m_TexEnvs` references resolving to `classId 28` | all of them, stated against the total |
| Property names recurring across unrelated materials | reported with counts; no name asserted from a single instance (`docs/05` §6) |
| `m_Materials` length vs the sibling mesh's submesh count | consistent, with every exception individually reported |
| `MeshFilter` / `MeshRenderer` across the 33 tier prefabs | **616 / 603**, and the 13-node difference explained or reported as unexplained |
| Resolved textures parse via `SceneTexture2D` | all of them; dimensions and formats plausible |

### In the Editor — the only check that decides whether it worked

| # | Check | Independent correct answer |
|---|---|---|
| 1 | The runway is dark tarmac with painted markings, not one flat colour | Human, and obvious |
| 2 | The assembly building reads as concrete/steel | Human |
| 3 | Normal-mapped surfaces show relief under the sun | `docs/plans/005`'s criterion: a normal map's green channel dominates and its blue channel is bright |
| 4 | No magenta anywhere | A material that failed to resolve is the only source |
| 5 | A material with no resolvable texture falls back to 036d's tint | Deliberate; check it by breaking one reference |
| 6 | Frame cost and memory | Textures are the bulk of the 22 MB+ footprint; measure cold and warm, `smoothDeltaTime` in a separate call |

### Regression

`dotnet test Periapsis.sln` green; `.mu` materials and `MaterialBuilder` unchanged (the new scene path is
separate); body textures and scaled-space materials unchanged; `tools/Validate --profile m1-gate` passes;
`sync-plugins.ps1` and the C# 9 Unity compile harness clean.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| **Block 1 produces a plausible-but-wrong layout** | **High** — `docs/20` §8.1 is the recorded precedent, and it hid behind all-zero data | Four oracles, not one, and the class-agreement test is the one a wrong offset cannot pass. Spec reviewed before implementation. Exact-consumption slop histogram, no tolerance |
| `Shader` identity turns out to matter for some materials | Medium | Degrades to Standard, which is already how every `.mu` material renders. If a specific family looks wrong, that is a follow-up, not a blocker |
| Texture memory: facility textures could dwarf the 22 MB of geometry | **High** | Measure in block 1 (count and dimensions of every resolved texture) *before* committing to loading them all; mipmap and compression choices follow from the numbers, not from guesswork |
| The 616/603 `MeshFilter`/`MeshRenderer` mismatch hides a misunderstanding | Medium | Block 2 must account for all 13, individually. `docs/05`'s rule: report the residue, do not drop it |
| Blind-scan false positives in block 2 | Medium | Joint constraint (length vs submesh count, every entry `classId 21`), per `docs/14` §7.15.3 and `docs/17` §9 item 6 |
| Shader property → Standard property mapping is guesswork for some scalars | Low | Map only what is defensible; leave the rest. A wrong `_Glossiness` is cosmetic and reversible |
| Scope creep into the original's 27 shaders | Low | Explicitly out of scope; `docs/00` §4.2 is a separate track |

## Future Enhancements

1. Decode `Shader` / `SerializedShader` and map materials onto the project's own shader set
   (`docs/00` §4.2's 27).
2. Material-driven transparency for the `LP_barsAlpha`-style alpha geometry (`docs/17` §8.4).
3. Emissive materials for the runway approach lights (`runway_light_NE/SE/SW/NW`, §8.1).
4. Scaled-space materials through the same reader (`docs/14` §7.17.5 already resolves which they are).
5. `m_ShaderKeywords` and `m_CustomRenderQueue` once something needs them.
