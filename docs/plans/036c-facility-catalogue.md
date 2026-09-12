# 036c-facility-catalogue.md — Read the facility roster and extract the buildings

> **Status: planned.** Milestone **c** of `docs/plans/036-facility-geometry.md`. Read that umbrella plan
> first. Depends on **036a** (workspace, hierarchy, composed TRS, frame remap) and **036b** (mesh decode).
> This is the loading milestone: it produces data, still nothing on screen.

## Goal

Given a reference install, `Periapsis.Data` produces the space centre as data: the eleven facility nodes
and their metre positions in the space-centre-local frame, the three upgrade-tier prefabs behind each, the
spawn markers with their composed offsets, the site's own surface position, and — on demand — any tier
prefab extracted into the same neutral `ObjectNode`/`MeshData` shape the `.mu` pipeline already emits, so
the Unity side needs no new conversion.

Cached, loaded off the main thread, and reproducible: every count in `docs/17` §5, §6, §7 and §11 comes
back out of production code with its denominator.

## Problem

Nothing in `data/` or `sim/` knows the space centre has structure. `docs/17` specifies all of it and none
of it is implemented:

- **The roster.** `842C23C1…` has **18** instances — 9 under the space-centre prefab, 9 as stubs in the
  level scenes — and each real one holds exactly **three** `PPtr<GameObject>` tier prefabs plus one
  `PPtr<Transform>` to its own `Facility` child (§5.1). `1DA4B41F…` (**12** instances) is the same idea for
  non-upgradable structures: `FlagPole` and `Crawlerway` at three tiers each, and eight paved connectors
  holding **2** references into a shared pool of four prefabs.
- **The placements.** The eleven facility nodes sit at fixed `Transform.m_LocalPosition` values in metres
  (§5.3), on what that section calls a flat shared frame; the prefab root's rotation is the identity and
  every `Facility` child is at the origin with identity rotation, so the frame composes trivially.
  `FlagPole` carries scale **0.15** and `monolith00` scale **8** — non-unit scales that a naive walk loses.

  > **The spec's coordinate tables are not to be trusted, and this milestone is where that gets acted on.**
  > Umbrella decision 10 removes `docs/17`'s published coordinates as acceptance targets. The concrete
  > reason, found while writing this plan: §5.3's prose says *"every one is at `y = 24.8` except
  > `TrackingStation` at 24.65583"*, §5.3's closing paragraph says *"`y = 24.8` on 10 of 11 facilities"*,
  > and §11's measurements table repeats **10 of 11** naming only `TrackingStation` — but §5.3's own
  > per-node table, three lines below the prose, puts **`FlagPole` at `y = 21.4`**. Counting the table gives
  > **9 of 11**, with two exceptions. A table that cannot count its own rows is not an oracle, and it is not
  > the only coordinate claim in that document that predates the 2026-09-12 re-validation.
  >
  > So: **read every position, rotation, scale and marker offset out of the install, and treat §5.3/§7's
  > numbers as hints for review only.** This milestone re-measures those tables, reports the divergence, and
  > **rewrites them in `docs/17`** with the measured values, following `3dfefbe`'s precedent for flowing
  > implementation-side corrections back into the specs. No test asserts a coordinate copied from that
  > document.
- **The tier-index gaps are real.** Tier three is `Level4` for `VAB`, `LaunchPad` and `Crawlerway`,
  `Level3` for six others, and the `RnD` sequence is `1, 3, 4`. The *count* is invariant at three; the
  *names* are not a sequence (§5.1). A loader that assumes contiguity is wrong.
- **The spawn markers.** Exactly **6 of 33** tier prefabs contain one — the three pad tiers and the three
  runway tiers — and `MarkerAnchor` on **30 of 33**, absent on exactly the three `Crawlerway` tiers (§7.1).
- **The site position.** `0C1973EC…` stores a `float32` surface direction vector at `customLen − 256`,
  present on **44 of 45** instances, its magnitude within ±1.2 % of the owning body's independently derived
  radius on **26 of 29** non-template instances and **exactly** equal on **4** (§3.1).
- **The geometry is spread across three files.** `docs/17` §6's correction: 578 mesh references resolve
  inside `sharedassets9.assets`, 33 into `sharedassets0.assets`, 4 into
  `<data>/Resources/unity default resources`. One of the 33 (`RnD_ap_cylinderRoom_01`) is referenced
  **15 times**.

One gap the specs used to leave open, now closed before implementation starts:

- ~~`SkinnedMeshRenderer` (`classId 137`) has no specified layout.~~ **Closed — `docs/14` §7.19.9.** A skinned
  mesh's geometry is referenced by the `SkinnedMeshRenderer`, **not** by a `MeshFilter` — so §6's exhaustive
  `578 + 37 + 1 = 616` accounting was always complete only *for `MeshFilter`s* and said nothing about the 12
  facility `SkinnedMeshRenderer`s. §7.19.9 specifies the tail past `m_Materials` (`m_Mesh`, `m_Bones`,
  `m_BlendShapeWeights`, `m_RootBone`, `m_AABB`) at **8,507 of 8,507** exact byte consumption corpus-wide, and
  reproduces the facility cohort's own **12 of 12** — 8 `Flag` nodes at 15 bones, 4 `Rope` nodes at 2 bones,
  every `m_Mesh` resolving to a real `Mesh` and every `m_Bones`/`m_RootBone` entry to a `Transform`. The
  extractor can therefore reach these 12 the same way it reaches every `MeshFilter`-based mesh — `m_Mesh` in
  place of `MeshFilter.m_Mesh` — and build a bind-pose skeleton from `m_Bones` + `m_RootBone`, which is as far
  as umbrella decision 8 commits to for skinned content. `m_BlendShapeWeights` is empty on all 8,507 corpus-wide,
  so there is nothing to read there for this feature.

## Solution

### Roster first, geometry second

Two separate types, because they have wildly different costs and different consumers:

- **`data/Scene/FacilityCatalogue.cs`** — the *roster*. Metadata only: facility nodes, their local TRS,
  their tier-prefab references, spawn markers with composed offsets, the site's surface position, and per
  prefab the counts (nodes, mesh references by disposition). Cheap: it reads object tables, `GameObject`
  names, `Transform`s and a handful of `MonoBehaviour` payloads. No vertex data. This is what a test can
  assert the whole of `docs/17` §11 against, and what the Unity side consults to decide *what* to load.
- **`data/Scene/FacilityModelExtractor.cs`** — the *geometry*. Given one tier prefab reference, walk its
  `Transform` tree into an `ObjectNode`, resolve every `MeshFilter.m_Mesh` (internal or cross-file),
  decode through 036b, and attach `MeshData` per node. Expensive: this is the 22 MB. Called per prefab, on
  a worker thread, never for all 33 at once.

The split matters for memory. The roster can be built eagerly and held; the geometry is built on demand and
released after the Unity `Mesh` objects exist, because those are the retained form.

### Locating things structurally, not by `pathId`

`docs/17` quotes concrete `pathId`s (`5898` for the placement node, `5726` for the prefab template) and
concrete `scriptId` hex values. **`pathId`s must not be hardcoded** — they are per-file and per-build. The
locators, in order of preference:

1. **By component `scriptId`**, using the existing `CelestialBodyReader.MatchesScript`. The nine real
   facility instances are the nine `842C23C1…` components in `sharedassets9.assets`; the other nine are in
   `level5` (§2.4), which this milestone does not open at all. Their parent `Transform` is the
   space-centre prefab. That reaches the roster without ever naming a `pathId`.
2. **By structural distinction** where two objects share a name — `docs/17` §2.2's whole point is that
   three `GameObject`s are named `KSC` and two of them are in the same file. They are told apart by
   structure: the placement node has four children including `SpaceCenter`; the prefab template has
   `m_IsActive == false` and fourteen children. The link between them is a real reference — the
   `126E5F3B…` component on `SpaceCenter` is the **only** referrer to the template corpus-wide — so the
   chain is followed, not guessed.
3. **By name pattern only as a cross-check.** `docs/17` §5.2's exact closure — 33 scene roots matching
   `/(Level[0-9]+$|_lvl[0-9]+$)/` against 27 + 6 reached through the reference graph, zero on either side
   the other misses — is the acceptance test, and it only works because the two enumerations are
   independent. Building the roster by name pattern would destroy that.

`scriptId`s are data literals a loader must byte-match, so they live in one constants file with each value
cited to its spec section. **A zero-instance result is a hard diagnostic, not an empty site**: if the
component counts come back 0 where the spec says 9 and 18, the install differs from the corpus the spec was
derived from, and the loader must say so loudly with the counts it did find.

### The site's surface position

`0C1973EC…` carries a leading aligned string, so **absolute offsets shift between instances** — the trap
`docs/14` §7.15 records. The field is located the way the spec located it: relative to the object's **end**
(`customLen − 256`), then validated by an oracle external to the scan — the vector's magnitude against the
owning body's radius, derived independently in `docs/15` §4.

The reader **reports** these cohorts with their denominators rather than silently filtering. Per umbrella
decision 10 they are reported, not asserted: §3.1's figures are coordinate findings from the same
2026-08-17 research, so a divergence is a result to surface, not a test failure. What *is* asserted is the
part that is not a coordinate — that the field sits at a **single recurring offset relative to the object's
end** across instances, which is a structural property of the layout.

| Cohort | `docs/17` §3.1's figure, as a hint |
|---|---|
| Instances with a radius-band `float32` triple | 44 of 45 |
| Candidates at `−256` (vs the sliding-window shadows at `−260`/`−252`/`−248`) | 44 (vs 43 / 43 / 1) |
| Non-template instances within ±1.2 % of the owning body's radius | 26 of 29 |
| Instances whose magnitude equals the radius exactly | 4 |
| Template copies excluded (`Randolith` instances sharing one byte-identical vector) | 15, reported not dropped |
| Unexplained residuals | 3 `RockArch` at ×0.1006–0.1012 and 1 at ×1.2145 |

Then `CorpusFrame` (036a) turns the direction vector into `(lat, lon, alt)`. **The published values in §3.2
are not targets.** The reader emits what it computes for the three home-body installations, and the
divergence from §3.2's table is reported in degrees and in surface metres. That report is the input to the
decision in the next subsection, not an assertion.

The `6A102EB8…` named-location component (§2.3) supplies the display strings and localization keys — **8**
instances, **7** of them on the home body. Those counts are structural and *are* asserted. Read the strings;
the site's own label should come from data rather than from a literal in a Unity script.

### The divergence report, which is the point of this milestone's measurements

Umbrella decision 10 and risk R10: `sim/Presentation/DemoFreePlaySession.cs` positions the pad from
`StockPadLatitudeDegrees` / `StockPadLongitudeDegrees` / `StockPadHeightAbovePlateauMetres`, hand-transcribed
from `docs/17` §7.2/§7.3. If those findings are wrong, the pad is in the wrong place on the home body, and
036d would anchor every building to it and produce a site that looks internally perfect while sitting on the
wrong terrain.

So 036c emits one **report**, not a test:

- the data-derived site position under §3.2's convention, in `(lat, lon, alt)` and in body-fixed metres;
- the position `DemoFreePlaySession.ResolvePadBodyFixedPosition` currently produces;
- the **separation between them in metres**, and separately the ground elevation at each from
  `data/Scene/BodyElevationSampler.cs`, so a pad that has drifted into the ocean or into a mountain shows up
  as a number rather than as a surprise in the Editor.

A material separation reshapes 036d — fixing the pad becomes a task there, not a follow-up. A small one
leaves the constants alone. Either way the measurement is written into `docs/17` as a correction and into
the milestone's entry in `docs/00-project-plan.md`, with its magnitude.

### Spawn markers, composed

Walk each tier prefab for descendants named `*_spawn` or `SpawnPoint`, and compose their offsets through
036a's world-TRS walk — rotation and scale, not just translation — excluding the prefab root's own residual
transform (§7.1's table is explicit about that exclusion).

The **counts** are structural and are asserted; the **offsets** are coordinates and are measured, reported,
and written back into the spec:

| Check | Treatment |
|---|---|
| Tier prefabs containing a spawn marker — §7.1 says **6 of 33**, the 3 pad tiers and the 3 runway tiers | **Asserted.** Which prefabs carry a marker is a name-and-graph fact, not a coordinate. So is the independent corroboration in §2.4 — `LaunchPad` and `Runway` being the only two facilities sharing a component type in `level5` |
| Tier prefabs containing a `MarkerAnchor` — §7.1 says **30 of 33**, absent on exactly the `Crawlerway` tiers | **Asserted**, same reasoning |
| Runway markers per tier — §7.1 says **2**, parents named `End09` and `End27` | **Asserted** on the count and the names |
| Pad marker offsets within the prefab, and composed into the site frame | **Measured and reported.** §7.1/§7.2's numbers are hints only |
| Pad marker composed `z` — §7.2 claims **0** exactly on all three tiers | **Reported, not asserted.** It was that document's emergent result; whether it survives re-measurement is precisely what is in question |
| Runway end-to-end separation, and whether it grows monotonically with tier | **Reported** |

The doc-free oracle for the composed offsets is **the meshes themselves**. Each runway mesh carries an
`m_LocalAABB` stored by the authoring tool (036b reproduces it bit-identically on 2,155 of 2,156), so the
separation of the two end markers must be consistent with the long axis of the runway geometry they sit on —
two independently stored quantities that a composition error would separate. Likewise the pad marker must
fall **inside** the pad mesh's own bounding box, and near its top: a marker composed into the wrong frame
lands outside the geometry entirely. Neither check quotes a document.

### Extraction, and the skinned-mesh question

For each node in a tier prefab's `Transform` tree: read the `GameObject` name and layer, take the local
TRS, resolve every `MeshFilter.m_Mesh` through the workspace, decode it through 036b, and attach. The
per-prefab result is an `ObjectNode` tree with `MeshData` per node — the same shape
`PartLoader.BuildObjectHierarchy` already consumes.

Then the honest accounting, per prefab and in aggregate:

| Check | Expected |
|---|---|
| `MeshFilter`s across the 33 tier prefabs | **616** = 578 internal + 37 external + 1 null, **0** dangling |
| Distinct mesh names | **337** |
| Distinct mesh object bytes referenced (summed per prefab) | **22,283,948** |
| Descendant `GameObject`s | **1,556** |
| `Transform` / `MeshRenderer` / `MonoBehaviour` | 1,556 / 603 / 442 |
| Colliders: `MeshCollider` / `BoxCollider` / `CapsuleCollider` | **425 / 173 / 73** — counted, **not** built |
| `Animator` / `Animation` / `ParticleSystem` / `Light` | 31 / 8 / 7 / 1 — counted, not played |
| `SkinnedMeshRenderer` | **12** — see below |

**`classId 137`'s new format work is done, and the clean outcome landed.** What was planned as a bounded
blind-scan investigation with a fallback is now `docs/14` §7.19.9: `m_Mesh` is a real field at a fixed
position past `m_Materials` (not a scanned offset), it resolves to a `classId 43` object on **8,507 of
8,507** corpus-wide, and the facility cohort reproduces exactly the same result on its own **12 of 12** —
8 `Flag` nodes at 15 bones, 4 `Rope` nodes at 2 bones, every `m_Bones`/`m_RootBone` entry resolving to a
`Transform`. The extractor implements the reachable branch: read `SkinnedMeshRenderer.m_Mesh` in place of
`MeshFilter.m_Mesh` wherever a node carries the former and not the latter, exactly as §7.19.8's 616/603
accounting already requires iterating renderers rather than filters.

Skinned geometry that *is* reached still renders in bind pose: `m_BindPose` element order is undetermined
(`docs/20` §12 item 7) and nothing in this milestone interprets skinning. Count and report, per umbrella
decision 8. `m_BlendShapeWeights` is empty on 8,507 of 8,507 corpus-wide (`docs/14` §7.19.9), so there is
no blend-shape data to carry either.

### Cache and load

- **Cache per mesh, not per prefab.** 337 distinct names behind 616 references means heavy sharing, and one
  external mesh is referenced 15 times. Keying per prefab would decode `RnD_ap_cylinderRoom_01` fifteen
  times. Use `CacheManager.GenerateCacheKeyForNamedEntry(containerPath, entryName)` with the mesh's
  **`pathId`** as the entry name — unique within a container by construction, whereas `m_Name` is not
  guaranteed to be.
- **A new blob format.** `unity/.../Cache/MeshCache.cs` stores only name, vertices, normals, uv0 and
  triangles — it would silently discard tangents, uv1 and the colours 036b just added. Write
  `data/Cache/FacilityMeshBlob.cs` copying `data/Cache/DecodedTextureCache.cs`: magic bytes, a
  **format-revision integer** so a decoder change invalidates every entry, then per-channel arrays and
  per-submesh indices. Add a `facilities` subdirectory to `data/Cache/CacheLayout.cs`.
- **No new fingerprint needed.** `InstallFingerprint` covers `GameData` only, but
  `GenerateCacheKeyForNamedEntry` already folds in the container's mtime, which invalidates on any install
  update (umbrella decision 6).
- **Decode on workers, upload on the main thread.** `unity/.../LoadingSceneManager.cs` already has
  `RunParallelPhase<T>` (a refilling pool bounded by `_maxInFlightDegree`, faulted tasks logged without
  stalling) and per-frame **millisecond** budgets (`MillisecondsPerFrame = 5f` for construction). Add a
  facility phase using them, following the `BodyTextureLoader.PreheatTextureAsync` → main-thread-apply
  split. Build **pad first** — it is what the player is looking at — then outward.
- **Never hold all 33.** Tier 1 of the eleven facilities by default. The roster is complete; the geometry
  is not, and does not need to be.

### Deliberately not in this milestone

- Nothing rendered — 036d.
- No materials or textures — 036e. Extraction leaves `MaterialIndices` null and the material list empty.
- No colliders built. The shipped collider components are counted, and their **layouts are not specified
  anywhere** — building them is new reverse-engineering (umbrella "What this feature does NOT do").
- No secondary sites instantiated. The `0C1973EC` reader is general and its corpus figures are asserted,
  but the `D112EBFB` (lat, lon, alt) mechanism and the four expansion-era sites are a different job.
- No destruction, wrecks or `*_DemolitionFX`. The `661100F7` payload is undecoded (`docs/17` §10 item 4).
- No animation. The 31 `Animator` / 8 `Animation` components are counted, not played; `*_occlusion` proxy
  geometry is extracted like any other and 036d decides whether to show it.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `data/Scene/FacilityScriptIds.cs` | New | The `scriptId` data literals, each cited to its spec section |
| `data/Scene/FacilityCatalogue.cs` | New | Roster: facility nodes, placements, tier arrays, spawn markers, site position, counts |
| `data/Scene/FacilityModelExtractor.cs` | New | Tier prefab → `ObjectNode`/`MeshData`, with disposition accounting |
| `data/Scene/SceneStaticObjectPlacement.cs` | New | The `0C1973EC` direction-vector reader (`docs/17` §3.1) |
| `data/Scene/SceneNamedLocation.cs` | New | The `6A102EB8` display-name/localization-key reader (`docs/17` §2.3) |
| `data/Scene/SceneSkinnedMeshRenderer.cs` | New | `classId 137` reader per `docs/14` §7.19.9: `m_Mesh`, `m_Bones`, `m_RootBone` |
| `data/Cache/CacheLayout.cs` | Modify | A `facilities` subdirectory and blob path helper |
| `data/Cache/FacilityMeshBlob.cs` | New | Revisioned blob format, copying `DecodedTextureCache` |
| `data/Cache/CacheManager.cs` | Modify | Register/lookup for facility mesh blobs |
| `unity/.../LoadingSceneManager.cs` | Modify | A facility extraction phase with a millisecond budget |
| `tests/Periapsis.Data.Tests/FacilityCatalogueTests.cs` | New | The structural `docs/17` §11 figures with their denominators; coordinate rows reported, not asserted |
| `tests/Periapsis.Data.Tests/FacilityPlacementReportTests.cs` | New | Emits the measured coordinate tables and the site-vs-`StockPad*` divergence |
| `tests/Periapsis.Data.Tests/FacilityModelExtractorTests.cs` | New | The 616 accounting, cross-file resolution, dropped-channel counts |
| `tests/Periapsis.Data.Tests/FacilityMeshBlobTests.cs` | New | Round trip including tangents, uv1 and colours; revision invalidation |
| `docs/17-ksc-facility-data.md` | Modify | **Rewrite §5.3's and §7's coordinate tables from measurement**, correct §5.3's prose and §11's "10 of 11" row, record the site-vs-`StockPad*` divergence |
| `docs/plans/known-bugs.md` | Modify | Skinned meshes render in bind pose (reached, not posed) |
| `docs/00-project-plan.md` | Modify | Record the milestone with its numbers |

## Implementation Order

1. `FacilityScriptIds` and the `842C23C1` / `1DA4B41F` component readers. Assert **9** real instances and
   **18** total before going further — if those are wrong, nothing downstream is.
2. The roster walk: facility nodes, local TRS, tier arrays. Assert the §5.1 table row by row, including the
   non-contiguous tier names.
3. The §5.2 closure check — 33 by name pattern against 33 by reference graph, zero on either side.
4. `SceneStaticObjectPlacement` and `SceneNamedLocation`, reporting the §3.1 cohorts including the excluded
   and unexplained ones.
5. **The divergence report** — data-derived site position versus `DemoFreePlaySession.StockPad*`, separation
   in metres, ground elevation at both. Produce this before going further: if the separation is material,
   036d's scope changes and the user should see the number now rather than after four more blocks.
6. Spawn markers and the composed offsets, with the mesh-bounding-box oracles.
7. `FacilityModelExtractor` over `MeshFilter`s; the 616 accounting.
8. `SceneSkinnedMeshRenderer` per `docs/14` §7.19.9; the 12 facility skinned nodes, bind-pose bones.
9. `FacilityMeshBlob` + `CacheLayout` + `CacheManager` registration.
10. The `LoadingSceneManager` phase.
11. Rewrite `docs/17` §5.3/§7's coordinate tables from the measurements, and record the divergence.
12. Full `dotnet test`, `unity/sync-plugins.ps1`, Unity compile harness.

## Verification

Umbrella decision 10 splits this table in two. **Structural** figures — counts, reference graphs, byte
sizes, name sets — are asserted with their denominators in the test's XML doc. **Coordinate** figures are
measured, reported, and written back into `docs/17`; no test asserts them.

### Asserted (structural, not coordinates)

| Check | Expected | Source |
|---|---|---|
| `842C23C1` instances / real instances holding exactly 3 tier `PPtr`s | **18** / **9 of 9** | `docs/17` §5.1 |
| `1DA4B41F` instances — 2 × 3-tier + 8 × 2-reference connectors + 2 stubs | **12** | §5.1 |
| Tier prefabs by name pattern / by reference graph | **33 / 33**, exact closure, **0** either way | §5.2 |
| Tier names are read, not generated — the third tier is `Level4` for three facilities, `Level3` for six, and the `RnD` sequence is `1, 3, 4` | asserted per facility | §5.1 |
| Facility node count under the space-centre prefab | **11**, of the root's **14** children | §5.3, §2.2 |
| Non-unit scales are **not** dropped — the number of facility/prop nodes whose scale differs from `(1,1,1)` | measured count, non-zero | §5.3 |
| `MeshFilter` disposition across the 33 prefabs | **578 + 37 + 1 = 616**, **0** dangling | §6, re-run by `4198fc8` |
| The 37 external references | **8** distinct targets, **33** authored + **4** builtin, **8 of 8** `classId 43` | §6's correction |
| Distinct mesh names / distinct mesh bytes | **337** / **22,283,948** | §6, §11 |
| Descendant `GameObject`s / `Transform` / `MeshRenderer` / `MonoBehaviour` | 1,556 / 1,556 / 603 / 442 | §8.3, §11 |
| Colliders: `MeshCollider` / `BoxCollider` / `CapsuleCollider` | **425 / 173 / 73** — counted, **not** built | §8.3 |
| `Animator` / `Animation` / `ParticleSystem` / `Light` | 31 / 8 / 7 / 1 — counted, not played | §8.3 |
| `SkinnedMeshRenderer` | **12 of 12** resolved to a `classId 43` mesh via `docs/14` §7.19.9 | §8.3, `14` §7.19.9 |
| Spawn markers / `MarkerAnchor` | **6 of 33** / **30 of 33**, the 3 absences exactly the `Crawlerway` tiers | §7.1 |
| Runway markers per tier, and their parents' names | **2**, `End09` and `End27` | §7.1 |
| `6A102EB8` named locations | **8**, of which **7** on the home body | §2.3 |
| The `0C1973EC` direction vector sits at **one recurring offset from the object's end** | single offset across all candidates | §3.1 |
| Meshes decoded once | the mesh referenced 15 times decodes **once** | §6 |

### Measured and reported (coordinates — **no assertions**)

Each of these is emitted with its value and, where `docs/17` publishes a competing number, the divergence.
Each is then written back into the spec, replacing the table it contradicts.

| Measurement | `docs/17`'s hint |
|---|---|
| All eleven facility node local positions, rotations and scales | §5.3's per-node table — which contradicts its own prose on `FlagPole`'s height |
| How many facility nodes share one height, and the spread of those that do not | §5.3's prose and §11 say "10 of 11"; §5.3's table says 9 |
| Pad marker offsets within the prefab, and composed into the site frame | §7.1, §7.2 |
| Whether the composed pad marker's `z` is zero | §7.2 claims exactly 0 on all three tiers |
| Runway end-to-end separation per tier, and whether it is monotone | §7.1: 2133.9 / 2191.0 / 2427.8 m |
| Site direction vectors → `(lat, lon, alt)` for the three home-body installations | §3.2's table |
| The §3.1 cohorts: radius-band hits, ±1.2 % of body radius, exact matches, template copies, residuals | 44 of 45 / 26 of 29 / 4 / 15 / 3 + 1 |
| **Data-derived site position vs `DemoFreePlaySession.StockPad*`, separation in metres, plus ground elevation at both** | the divergence report described above — the one measurement here that can change 036d |

### Oracles that are not restatements of the input

Per `docs/plans/how-to-implement-a-plan.md`: a test that asserts an expression it recomputes itself tests
nothing. Three here are independent, and **none of them is a published coordinate** — the two that were
(§7.2's `z = 0`, and agreement with `StockPad*`) are removed by decision 10 and survive only as reported
measurements:

1. **`m_LocalAABB` per extracted mesh** — stored by the authoring tool, reproduced bit-identically by 036b
   on 2,155 of 2,156. Re-run on the facility subset, it is an end-to-end check that extraction did not
   corrupt what the decoder produced.
2. **Markers against the geometry they belong to** — the pad marker must land inside its pad mesh's own
   stored bounding box and near its top; the two runway end markers' separation must be consistent with the
   long axis of the runway mesh's stored box. Two independently stored quantities. A composition error puts
   the marker outside the building, which no coordinate table is needed to see.
3. **The two-traversal composition** (036a's H2) re-run over the facility prefabs specifically — downward
   from the prefab root versus upward from each marker node must agree.

### Cache and load

| Check | Expected |
|---|---|
| Blob round trip | positions, normals, tangents, colours, uv0, uv1 and every submesh survive byte-for-byte |
| Revision bump | changing the revision integer invalidates every entry |
| Cache key stability | the same `(container, pathId)` produces the same key; a different `pathId` in the same container does not |
| Cold load, tier 1 of the eleven facilities | completes off the main thread; no single frame exceeds the phase's millisecond budget |
| Warm load | no decode work; measured, not assumed |

### Regression

| Check | Expected |
|---|---|
| `dotnet test Periapsis.sln` | green, no new warnings |
| `.mu` pipeline, elevation, body catalogue, textures | unchanged |
| `tools/Validate --profile m1-gate` | still passes |
| `netstandard2.1` leg of `data/` | builds |
| `unity/sync-plugins.ps1` + Unity compile harness at C# 9 | clean |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| **Silent holes from the 12 skinned meshes** | Low, now that `docs/14` §7.19.9 reaches all 12 — the residual risk is only an implementation bug in `SceneSkinnedMeshRenderer`, not a spec gap | `FacilityCatalogueTests` asserts **12 of 12** resolved, matching §7.19.9's own facility-cohort figure; never ship an extractor that silently drops the branch |
| `scriptId`s differ on another game version | Medium | Counts are asserted against documented denominators; a zero result raises a diagnostic naming the counts found, not an empty site |
| Memory: 22 MB of mesh objects decoding into larger buffers | **High** | Roster/geometry split; tier 1 only; per-mesh cache; release data-layer buffers after Unity upload; file-backed reads from 036a |
| Load stalls hub entry | Medium | `RunParallelPhase` + millisecond budget + pad-first ordering; measure cold and warm |
| Non-unit scales lost in the walk (`FlagPole` 0.15, `monolith00` 8) | Medium | Asserted explicitly in the roster tests; a lost scale is a 6.7× error, visible but easy to misdiagnose |
| Non-contiguous tier names assumed contiguous | Low | §5.1's table asserted row by row, including `RnD`'s `1, 3, 4` |
| Writing a new blob format instead of reusing `MeshCache` | Low | `MeshCache` demonstrably loses channels; the new format copies `DecodedTextureCache`'s revision pattern. Reusing the lossy one would be the actual risk |
| **The measured pad position disagrees with `DemoFreePlaySession.StockPad*`** — i.e. the old coordinate research really was wrong, and the pad is currently in the wrong place on the home body | **High** | This is why the divergence is a *reported measurement produced early* (implementation step 5) rather than an assertion discovered late. A material separation moves "fix the pad" into 036d and gets told to the user with its magnitude in metres and the ground elevation on both sides. Do not silently update the constants to make a test pass |
| Re-measured coordinates diverge from `docs/17` and nobody notices | Medium | The rewrite of §5.3/§7 is an explicit implementation step, not a courtesy. Divergences are listed in the milestone's `docs/00-project-plan.md` entry |

## Future Enhancements

1. Instantiate all three tiers and drive the index from a career save.
2. Secondary sites via `docs/17` §4's `float64` mechanism.
3. Colliders, once `classId` 64/65/136 layouts are specified.
4. The `SpaceCenterCameraPosition` node (`docs/17` §5.3, at (−360, 64.00409, −160) with scale 0.8) is a
   stored camera pose — a candidate default for the hub camera instead of a hand-tuned one.
5. `MarkerAnchor` nodes (30 of 33) as label anchors, replacing hand-placed `InteractiveMarker` labels.
6. The `661100F7` destructible payload and the wreck prefabs.
7. Terrain decals from `C05DC8FF` (`docs/17` §3.3) so the site sits on a flattened plateau.
