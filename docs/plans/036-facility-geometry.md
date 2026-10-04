# 036-facility-geometry.md — Read the ground facilities out of the reference install

> **Status: planned.** Umbrella plan. Implementation is split into five milestones: **036a** (container
> tail, externals, hierarchy readers), **036b** (Unity `Mesh` reader), **036c** (facility catalogue and
> model extraction), **036d** (placement in the space-centre site), **036e** (materials and textures).
> a and b are pure parser work; c is loading; d is placement; e is appearance. Each milestone is
> separately mergeable and leaves the tree green.
>
> Task docs (`NNN-…-task.md`, the delegation handoff per `how-to-implement-a-plan.md`) are written **one
> milestone at a time**, when that milestone starts. Only `036a-…-task.md` exists so far. 036e's own
> research (`Material.m_SavedProperties`, `Renderer.m_Materials`) has since landed (`docs/14` §7.18–§7.19),
> and 036c's one open format question — `SkinnedMeshRenderer`'s tail, `classId 137` — is now closed too
> (`docs/14` §7.19.9, all 12 facility instances reached). Writing 036c/036d/036e's task docs was still
> deferred until each milestone starts, per the same rule; the point of doing this research early is that
> 036c no longer has an open format question hanging over its own task doc when that time comes.

## Goal

Walking into the space centre shows the real buildings — the assembly building, the hangar, the pad, the
runway, the tracking station — read out of the player's own install of the reference game, standing at
their real positions and their real sizes, instead of the two grey placeholder cubes that stand in for
them today.

Success is visual and it is the player's: the site recognisably *is* the space centre, from the pad
looking back at the assembly building, at the right scale, with a vessel sitting on the pad deck rather
than floating above a guess at it.

## Problem

### What exists today (verified)

`docs/plans/022b-space-center-site.md` is marked **"implemented (placeholder site)"**, and that is
exactly what is in the tree:

- `unity/Assets/Periapsis/Scripts/SpaceCenter/SpaceCenterController.cs` — `BuildStructures` pre-wires
  **two** `StructureEntry` records when the serialized list is empty (`assembly_building`, an 8×10×8 m
  cube at (−28, 0, −16); `launch_pad_marker`, a 10×1×10 m cube at (24, 0, 18)) and
  `BuildStructuresInternal` instantiates them with `GameObject.CreatePrimitive(PrimitiveType.Cube)`.
  The comment at the creation site says so outright: *"Placeholder cube mesh — real models are a later
  plan."* The offsets are described in the same comment as *"approximate — they mimic real KSC layout"*.
- `BuildTerrain` is a procedural flat disc of radius 90 m with a 256×256 noise texture, not terrain.
- `sim/Presentation/DemoFreePlaySession.cs` carries the pad position as **hardcoded constants** —
  `StockPadLatitudeDegrees = -0.096910`, `StockPadLongitudeDegrees = -74.557674`,
  `StockPadHeightAbovePlateauMetres = 24.835` — each with a `docs/17` citation. They were transcribed
  from the spec by hand; nothing in the running game reads them out of the install.
- `RelocateSessionPadToSiteMarker` recovers a pad position by searching `structures` for the entry
  whose `id` is `"launch_pad_marker"` and reading back the placeholder's own offset. The session pad is
  therefore derived from a guess that the same plan wrote in.
- There is **no** runway, **no** facility roster, **no** upgrade tier and **no** secondary site anywhere
  in `sim/` or `data/`.

### Why it could not be done before

`docs/17-ksc-facility-data.md` §6 is an exhaustive negative result: the ground facilities are **not**
built from the `.mu` model container that every vehicle part uses. **0 of 702** `.mu` files in the
reference install is a facility model, and **0 of 337** distinct facility mesh names matches any `.mu`
basename. The geometry is inline Unity `Mesh` objects (`classId 43`) inside the scene asset files —
**578** in-file references plus **37** external ones plus **1** null, totalling **616** `MeshFilter`s and
**22,283,948** bytes. §6 closed with the sentence that blocked this work: *"the `.mu` reader is not a
path to the ground facilities. Rendering them requires reading Unity `Mesh` objects out of
`SerializedFile`, which is a different and currently unspecified format."*

Two commits on `main` removed that blocker:

- `4198fc8` added **`docs/20-unity-mesh-format.md`**, specifying `Mesh` field by field and validating it
  at **zero anomalies across 2,156 of 2,156** objects (96,763,236 bytes), with an oracle independent of
  the parse: decoded vertex positions reproduce each mesh's own stored `m_LocalAABB` bit-identically on
  **2,155 of 2,156**. §10 demonstrates it on named facility meshes — `VAB_lev1` at 12,190 vertices /
  8,748 triangles / 27 submeshes, a bounding box 72.6 × 70.4 × 57.7 m; `runway_lev1_polySurface4` at
  190 m × 2,745 m × 25 m. Buildings, at building scale, in metres.
- The same commit added **`docs/14` §7.17**, the `SerializedFile` externals table, which resolves the 37
  external references and **refutes** §6's own earlier `[P]` reading of them: only **4 of 37** are
  engine-builtin primitives; the other **33** are authored meshes in `sharedassets0.assets`, including
  `obj_tower` at 165,380 bytes and `RnD_ap_cylinderRoom_01` at 25,756 bytes referenced 15 times.

### What is still missing in code

| Gap | Where | Consequence |
|---|---|---|
| `SerializedFile.Parse` stops at the end of the object table | `data/Scene/SerializedFile.cs` | No metadata tail, so **no externals table** and no `EndPos`. Two readers already bail out on a cross-file reference: `data/Scene/BodyHeightMapCatalog.cs:76` returns `null` when `mapFileId != 0` citing *"`docs/14` §8 item 8"* — an item §7.17 has since closed — and `data/Scene/LaunchSiteDecalCatalog.cs:78-83` does the same without the citation |
| No cross-file `PPtr` resolution at all | `data/` | 33 of the 616 facility mesh references are unreachable. Rendering a higher-tier prefab completely needs `sharedassets0.assets` **and** `<data>/Resources/unity default resources` (`docs/17` §6's correction) |
| No `Mesh` (43) reader | `data/` | Zero production code for `classId` 4, 23, 33, 43. `classId 1` is read **only for its name**, by two duplicated private helper pairs (`CelestialBodyReader.cs:186-215`, `OrbitReader.cs:100-125`) |
| No facility roster | `data/`, `sim/` | The 11 facility nodes, their metre positions (`docs/17` §5.3) and the tier arrays (§5.1) exist only as spec tables |
| `Material.m_SavedProperties` is not decoded anywhere | — | `docs/analysis-tools/assetprobe/Material.cs:4` says it plainly: *"Only reads m_Name + m_Shader"*. Facility **texturing is still blocked**, and by a format nobody has specified |
| Whole-file reads of a 552 MB asset file | `unity/.../BodyHeightMapLoader.cs:107` | The existing elevation path deliberately avoids a second read of `sharedassets9.assets`. A facility loader over the same file must not naively add one |

### Why this matters

Beyond the obvious — the space centre currently looks like two boxes — three things downstream depend
on real facility data:

1. **The pad spawn stops being a transcription.** `DemoFreePlaySession.StockPad*` becomes a value measured
   from the install, and the spec gets checked against *that* rather than the other way round — which
   matters, because the constants were copied out of a document by hand and decision 10 no longer trusts it.
2. **Runway launches become possible.** `docs/17` §7.1 finds two spawn markers on each runway tier, at
   parents named `End09` and `End27`, kilometres apart and further apart at each tier. There is no runway in
   the game today at all.
3. **`docs/00-project-plan.md` item 25 becomes answerable.** Which horizontal axis of the
   space-centre-local frame is east is `[P]` (`docs/17` §7.3) and settles with two in-game coordinate
   readings. You cannot take those readings against a placeholder cube; you can against a multi-kilometre
   runway whose ends are named for their compass headings.

## Solution

### Architecture

Five milestones, ordered so that each one is testable without the next and nothing visual is attempted
before the data underneath it is corpus-validated.

```
036a  container + hierarchy          036b  geometry
      SerializedFile metadata tail         Mesh (classId 43) reader
      externals table                      channels, derived stride, streams
      cross-file PPtr resolution           index buffer, submeshes, .resS
      GameObject / Transform /             m_LocalAABB oracle
      MeshFilter readers                   tools/Validate module
      file-backed open (no 552 MB)
        \                                   /
         \                                 /
          036c  facility catalogue + extraction
                locate prefab KSC and the 33 tier prefabs
                tier arrays, facility placements, spawn markers
                hierarchy -> ObjectNode / MeshData
                blob cache + parallel load with ms budget
                            |
          036d  space-centre site build
                real buildings under KscTransform
                pad spawn from data, not constants
                axis remap, scale, orientation
                in-Editor verification
                            |
          036e  materials and textures
                specify Material.m_SavedProperties (research)
                resolve texture PPtrs, reuse SceneTexture2D
                replace the neutral material
```

036a and 036b are independent of each other and could be done in either order or in parallel; the
numbering puts the container first because 036b's cross-file validation (the supplementary
`unity default resources` corpus, `docs/20` §9.3) wants 036a's resolver. 036c needs both. 036d needs c.
036e needs a spec that does not exist yet, which is why it is last and why it is a milestone of its own
rather than a task inside 036c.

### Milestone summaries

| # | Milestone | Plan doc | Deliverable | Verified by |
|---|---|---|---|---|
| **036a** | Container tail, externals, hierarchy | `036a-scenefile-externals-hierarchy.md` | `SerializedFile` reads its metadata tail and resolves any `PPtr` in the corpus; `GameObject`/`Transform`/`MeshFilter` readers; file-backed open | Metadata tail lands exactly on `20 + metadataSize` for **39 of 39** files; **13,919 of 13,919** external references resolve; the 37 facility refs land on the **8** targets `docs/17` §6 tabulates. Hierarchy verified by parent↔child reciprocity and TRS round trips — *not* by §4.2's coordinate oracle, per decision 10 |
| **036b** | Unity `Mesh` reader | `036b-unity-mesh-reader.md` | `classId 43` decode into neutral vertex/index buffers, inline and `.resS`-streamed; a `tools/Validate` module so the corpus result stays true | **2,156 of 2,156** parse with zero slop; stride arithmetic exact on **2,155 of 2,155**; `m_LocalAABB` reproduced bit-identically on **2,155 of 2,156**; supplementary builtin file **13 of 13**. Unaffected by decision 10 — `m_LocalAABB` is stored by the authoring tool, not published in a table |
| **036c** | Facility catalogue and extraction | `036c-facility-catalogue.md` | The eleven facility nodes, their placements **as measured**, the 33 tier prefabs, the spawn markers, and each prefab extracted to `ObjectNode`/`MeshData`; cached and loaded off the main thread | **33 of 33** prefabs reached two independent ways with zero on either side; **616** mesh references accounted as 578 + 37 + 1; placements and marker offsets re-measured and written back into `docs/17` §5.3/§7, with the divergence from `StockPad*` reported |
| **036d** | Space-centre site build | `036d-space-center-site-build.md` | Real buildings parented under the KSC anchor at measured positions and scale; markers re-anchored; placeholder cubes gone | In-Editor checks whose correct answers come from the assets themselves — each mesh's own stored `m_LocalAABB`, a runway's box versus the separation of its two end markers, a vessel resting on the pad deck |
| **036e** | Materials and textures | `036e-facility-materials.md` | `Material.m_SavedProperties` specified and validated, then wired: buildings textured | A new spec section with corpus denominators; buildings visibly textured in the Editor. **Blocked on research already requested of the spec writer** — `docs/14` §8 item 19, `docs/00-project-plan.md` §10 item 37 |

### Cross-cutting decisions

These bind every milestone. They are recorded here once rather than repeated five times.

**1. Port the research probes; do not ship them.** `docs/analysis-tools/assetprobe/` already contains working
implementations of everything 036a and 036b need — `Objects.cs` (a `Parse` that yields `EndPos`),
`Externals.cs` (`ExternalsParser`, `MetadataTail`, `FileIndex`, `ResolveExternalPath`), `GameObject.cs`,
`Transform.cs`, `Mesh.cs` (`MeshParser`, `MeshMode.Streams`, `GetVertexBytes`, `BboxFit`), `KscProbe.cs`
(`Maps`, `MeshOfFilter`, `FacilityMap`). It is a net10.0 console project deliberately outside
`Periapsis.sln`. The milestones **port the parse logic into `Periapsis.Data`** and leave the probes in
place as the research instruments that produced the specs. What must not happen is the port drifting
from the probe silently — so each ported reader's tests assert the *published corpus numbers*, which is
what makes divergence a test failure rather than a mystery.

**2. Never allocate the 552 MB file.** `sharedassets9.assets` is 552 MB (`docs/14` §9) and holds the
facility prefabs. `SerializedFile.Parse(byte[])` requires the whole file in memory, and
`BodyHeightMapLoader.cs:107` documents why a second such read is unacceptable. 036a therefore adds a
**file-backed open** that reads only the metadata region — `20 + metadataSize` bytes, which is where the
header, type table, object table and the new tail all live — and reads each object's bytes on demand by
seek. Cross-file targets get the same treatment through a prefix index, exactly as
`docs/analysis-tools/assetprobe/Externals.cs:91` already does so the 552 MB file can participate in a corpus-wide check
without being loaded. The existing `Parse(byte[])` overload stays for every current caller; nothing
regresses.

**3. One frame remap, written down and tested once — and kept off the critical path.** Three frames are in
play and getting this wrong is the single most likely way this feature ships broken.

| Frame | Convention | Source |
|---|---|---|
| Corpus scene frame | Unity `Transform`, **y up**, metres | Unity's own engine layout (`docs/14` §7.9), not a coordinate finding |
| Corpus site placement | **y polar**, longitude `atan2(z, x)`, altitude from the datum radius | `docs/17` §3.2 — **unverified per decision 10** |
| `sim` body-fixed | **Z polar**, longitude `atan2(Y, X)` | `sim/Frames/BodyFixedFrame.cs` — authoritative, it is our code |
| `sim` → Unity display | `Vector3(X, Z, Y)` | `unity/.../DisplayScale.cs`, everywhere — authoritative |

The remap from corpus placement to `sim` body-fixed is `(x, y, z) → (X, Y, Z) = (x, z, y)`: corpus latitude
`asin(y/r)` becomes `asin(Z/r)` and corpus longitude `atan2(z, x)` becomes `atan2(Y, X)`. Composing that with
the display swap `(X, Z, Y)` gives `(x, y, z)` — **the identity**, which is what makes it testable without
any document: a corpus `Transform` position and a Unity display position are the same kind of quantity in
the same orientation, so the round trip must come back unchanged. That identity is a property of our own two
conventions and survives decision 10 intact.

What does **not** survive decision 10 is the middle row. The corpus site-placement convention comes from
`docs/17` §3.2 as fixed by §4.2's cross-check, and both are coordinate findings now treated as unverified.
So the remap is **provisional**, and — this is the design consequence that matters — **036d must not depend
on it.** Anchoring the site to the session pad (036d's load-bearing decision) means building placement never
converts a corpus direction vector into a geodetic position at all: facility local positions are Unity
`Transform` values parented under the anchor unchanged. The remap is used in exactly one place, 036c's
comparison of the data-derived site position against `DemoFreePlaySession.StockPad*`, and that comparison is
a **reported measurement, not an assertion** (decision 10).

Note this is also not the same question as which way the site faces. `docs/17` §7.3 leaves the space-centre
frame's compass orientation at `[P]`, and no amount of parsing settles it — see risk R1.

**4. No game content in the repository, in any milestone.** `CLAUDE.md` rule 6 and `docs/20` §14's own
note: an extracted mesh *is* game content. Concretely: no mesh, vertex buffer, texture or asset name
table lands in a commit; tests assert counts, sizes, bounding boxes and oracle agreement against the
install **at runtime** and skip when it is absent (the `tests/Periapsis.Data.Tests/KspCorpus.cs` pattern —
nullable return plus early `return`, not xUnit `Skip=`); synthetic-byte tests hand-build objects laid out
per the spec section they cite. The decoded-geometry cache goes under `%LOCALAPPDATA%/Periapsis/Cache`
via `data/Cache/CacheLayout.cs`, which is derived data from the player's own install and already how
`.mu` meshes are cached.

**5. Reuse the neutral DTOs; extend them only where a channel is genuinely missing.** `data/Model/
ModelExtract.cs`'s `MeshData` / `SubmeshData` / `ObjectNode` are `.mu`-shaped but engine-free, and
emitting them buys the Unity-side conversion (`PartLoader.ConvertMeshDataListToUnityMesh`,
`BuildObjectHierarchy`) for free. One real gap: `MeshData` has no vertex-colour slot, and `docs/20` §5
records `Color` (`UNorm8 × 4`) on **125** meshes. 036b adds an optional colour array rather than
dropping the channel. The other gap is on the Unity side — `unity/.../Cache/MeshCache.cs` stores only
name, vertices, normals, uv0 and triangles, so it would silently discard tangents, uv1 and colour; 036c
therefore writes its **own** blob format with a revision integer, copying `data/Cache/DecodedTextureCache.cs`.

**6. Cache invalidation needs no new fingerprint.** `data/Cache/InstallFingerprint.cs` covers
`GameData` only, not `KSP_x64_Data`. That is fine here: `CacheManager.GenerateCacheKeyForNamedEntry
(containerPath, entryName)` already keys on container path + inner name + container mtime, which is the
correct shape for "a named `Mesh` inside a `.assets` container" and invalidates on any install update.

**7. Load off the main thread, with a millisecond budget.** 22.3 MB of mesh object bytes decoding into
vertex and index buffers is not a frame-boundary operation. `unity/.../LoadingSceneManager.cs` already
has the machinery — `RunParallelPhase<T>` (a refilling worker pool bounded by `_maxInFlightDegree`,
faulted tasks logged without stalling) and per-frame **millisecond** budgets (`MillisecondsPerFrame = 5f`
for construction, `16f` for previews), plus the `BodyTextureLoader.PreheatTextureAsync` →
main-thread-apply split. 036c uses that pattern: decode on workers, upload on the main thread. Per
`CLAUDE.md`'s presentation-performance rules, nothing in this feature runs at framerate.

**8. Skinned, animated and compressed content is reported, not silently mangled.** `docs/17` §8.3 counts
**12** `SkinnedMeshRenderer`, **31** `Animator`, **8** `Animation` and **7** `ParticleSystem` components
across the 33 tier prefabs; `docs/20` §12 item 7 records that `m_BindPose` element order (row- vs
column-major) is **not determined**, because nothing in the corpus discriminates. A skinned facility
mesh therefore cannot be posed correctly in this milestone set. The rule: 036c renders skinned meshes in
bind pose, **counts them, and logs the count against a denominator**; it does not pretend they are
right. Same for the corpus's single compressed mesh (`docs/20` §8) and for the unexercised branches
(32-bit indices, `baseVertex != 0`, non-triangle topology, baked collision blobs — `docs/20` §11): the
branches are implemented where they are five lines and explicitly labelled untested where they are not.

**9. House rules that bite here.** No float `==` anywhere — the `m_LocalAABB` "bit-identical" check is
expressed as an integer comparison of `BitConverter.SingleToInt32Bits` patterns, and every tolerance
check uses an epsilon chosen for the quantity (1e-5 relative for bounding boxes, per `docs/20` §13;
1e-9 for angles). `data/` and `sim/` stay free of `UnityEngine`. `unity/Assets/**/*.cs` is **C# 9**.
Any `sim/`/`data/` change is followed by `unity/sync-plugins.ps1` before anyone is asked to look at the
Editor. New identifiers avoid marks; asset names like `"VAB_lev1"` and `"LaunchPadLevel2"` are quoted
data literals and are fine, and `Ksc`/`SpaceCenter`/`LaunchPad` are already established in this codebase
(`KscTransform`, `SpaceCenterController`, `LaunchPad.cs`) with the justification `docs/17`'s own filename
note gives.

**10. Coordinates come out of the data. `docs/17`'s coordinate tables are not acceptance targets.** This
overrides any number quoted below that is a *position*, and it applies to every milestone.

`docs/17`'s coordinate work dates from `e06f717` (2026-08-17). The recent `4198fc8` re-validated that
document's mesh-source and externals findings and left the coordinate sections untouched — and §5.3
contradicts itself there: its prose and §11 both say ten of eleven facility nodes sit at `y = 24.8` naming
only `TrackingStation` as the exception, while §5.3's own per-node table puts `FlagPole` at `y = 21.4`. A
table that cannot count its own rows is not an oracle. The working assumption for this feature is that
`docs/17`'s coordinate findings — §3's geodetic reading, §4's `float64` triple and §4.2's cross-check,
§5.3's local frame table, §7.1–§7.3's marker offsets and composed spawn — **may be wrong and are to be
re-measured, not reproduced.**

What that means concretely:

- **Read every coordinate from the install.** Facility positions, rotations, scales, marker offsets and
  site placement are whatever the bytes say. No test in this feature asserts a coordinate value copied out
  of `docs/17`.
- **`docs/17`'s tables are hints for review, not targets.** They are still worth reading — they say what
  shape to expect — and a large divergence from them is worth *reporting*, but divergence is not failure.
- **Replace the lost oracles with ones that need no document.** The rule from
  `how-to-implement-a-plan.md` still binds: a test that asserts an expression it recomputes itself tests
  nothing. The doc-free oracles available here are (a) `m_LocalAABB`, stored by the authoring tool and
  already 036b's primary check; (b) exact byte consumption against the object table's own `byteSize`;
  (c) round trips — compose a marker offset through the facility node's TRS and invert it; (d) internal
  consistency between two independently stored quantities, such as a runway mesh's own stored bounding box
  versus the separation of the two markers parented to its ends; (e) physical plausibility observed rather
  than asserted. Each milestone's verification table is written in those terms.
- **Structural findings are unaffected.** The 33-prefab closure, the `578 + 37 + 1 = 616` mesh-reference
  accounting, the component instance counts, the collider and marker tallies are counts and reference
  graphs, not coordinates, and several were re-run by `4198fc8`. They stay as targets.
- **Where measurement disagrees with the spec, the spec gets corrected.** 036c re-measures §5.3's table and
  rewrites it, and records the `FlagPole` discrepancy, following `3dfefbe`'s precedent for flowing
  implementation-side corrections back into the specs.

**One live consequence, and it is not only about tests.** `sim/Presentation/DemoFreePlaySession.cs` carries
`StockPadLatitudeDegrees`, `StockPadLongitudeDegrees` and `StockPadHeightAbovePlateauMetres` transcribed by
hand from `docs/17` §7.2/§7.3 — including §7.3's `[P]` east-axis assumption. If those coordinate findings
are wrong, **the pad is currently in the wrong place on the home body**, and because 036d anchors the whole
site to the pad, every building would follow it and the site would still look internally correct while
sitting on the wrong terrain. 036c therefore *measures* the difference between the data-derived site
position and those constants and **reports** it with its magnitude, rather than asserting they agree. A
material disagreement is a finding that reshapes 036d, and is the reason that check exists.

### What this feature does NOT do

- **No colliders on buildings.** The shipped collider components — **425** `MeshCollider`, **173**
  `BoxCollider`, **73** `CapsuleCollider` across the 33 prefabs (`docs/17` §8.3) — are counted in the
  spec but their **layouts are not specified anywhere**. Adding them is new reverse-engineering, not
  implementation. Buildings are visual; a vessel can fly through the assembly building. Recorded in
  `docs/plans/known-bugs.md` by 036d rather than left implicit.
- **No destruction, no wrecks, no upgrade progression.** `docs/17` §8.1 pairs **76** destructible
  structures with **76** wreck spawners and §5.1 gives three tiers per facility; 036c *reads* all 33
  tier prefabs (the closure check needs them) but 036d instantiates **tier 1 only**, with the tier index
  a plain parameter so a career save can drive it later. The `661100F7` destructible payload is
  undecoded (`docs/17` §10 item 4).
- **No secondary sites.** The secondary complex, the island airfield and the four expansion-era launch
  sites (`docs/17` §2.1, §4.3) use the `float64` (lat, lon, alt) placement mechanism and are a different
  job. Listed under Future Enhancements.
- **No interior spaces, no facility entry beyond the two existing markers.** The two click targets that
  exist today (assembly → vessel editor, pad → launch) are re-anchored onto the real buildings; no new
  facility interactions are added.
- **No LOD.** `docs/17` §8.4 establishes that facility prefabs carry **no** `LODGroup` — structurally
  impossible, since `classId 205` is absent from `sharedassets9.assets`'s own type table. The `*_occlusion`
  geometry under its own `Animator` is occlusion proxy, not distance LOD. If 22 MB of static geometry
  turns out to cost frames, the fix is culling by distance in the site builder, not an LOD system.

## File Changes Summary (umbrella)

Per-milestone manifests live in the sub-plan docs. The shape of the whole:

| File | Milestone | Change | Rationale |
|---|---|---|---|
| `data/Scene/SerializedFile.cs` | a | Modify | Metadata tail, `EndPos`, externals, file-backed open |
| `data/Scene/SerializedFileMetadata.cs` | a | New | `MetadataTail`, `ExternalEntry`, `ScriptTypeEntry` (`docs/14` §7.17.1) |
| `data/Scene/AssetWorkspace.cs` | a | New | Cross-file `PPtr` resolution, prefix index, shared opens |
| `data/Scene/SceneGameObject.cs` | a | New | `classId 1` reader (`docs/14` §7.5) |
| `data/Scene/SceneTransform.cs` | a | New | `classId 4`/`224` reader with full TRS (`docs/14` §7.9) |
| `data/Scene/SceneMeshFilter.cs` | a | New | `classId 33` reader + reference disposition (`docs/17` §6) |
| `data/Scene/SceneHierarchy.cs` | a | New | Parent/child maps over a file's `GameObject`+`Transform` sets |
| `data/Frames/CorpusFrame.cs` | a | New | The one corpus↔`sim` axis remap (cross-cutting decision 3) |
| `data/Scene/BodyHeightMapCatalog.cs`, `data/Scene/LaunchSiteDecalCatalog.cs` | a | Modify | Drop the two stale "externals undecoded" bail-outs |
| `data/Scene/CelestialBodyReader.cs`, `data/Scene/OrbitReader.cs` | a | Modify | Delete the duplicated `GameObject`-name helpers in favour of `SceneGameObject` |
| `data/Scene/SceneMesh.cs` | b | New | `classId 43` reader (`docs/20` §2–§8) |
| `data/Scene/SceneMeshVertexData.cs` | b | New | Channel/stride/stream derivation and unpacking (`docs/20` §5, §6) |
| `data/Model/ModelExtract.cs` | b | Modify | Optional vertex-colour array on `MeshData` |
| `tools/Validate/Program.cs` + a new module | b | Modify/New | `mesh-43` corpus mode so the 2,156/2,156 result is re-runnable |
| `data/Scene/FacilityCatalogue.cs` | c | New | Roster: 11 facility nodes, placements, 33 tier prefabs, spawn markers |
| `data/Scene/FacilityModelExtractor.cs` | c | New | Tier prefab → `ObjectNode`/`MeshData` |
| `data/Cache/CacheLayout.cs`, `data/Cache/CacheManager.cs` | c | Modify | A `facilities` subdir and registration for facility mesh blobs |
| `data/Cache/FacilityMeshBlob.cs` | c | New | Revisioned blob format (copies `DecodedTextureCache`) |
| `unity/.../LoadingSceneManager.cs` | c | Modify | A facility-extraction phase using `RunParallelPhase` |
| `unity/.../SpaceCenter/FacilityModelBuilder.cs` | d | New | `ObjectNode`/`MeshData` → `GameObject` tree for a site |
| `unity/.../SpaceCenter/SpaceCenterController.cs` | d | Modify | Replace placeholder cubes; re-anchor markers; per-frame scale on the site root only |
| `unity/.../DemoFreePlayHost.cs` | d | Modify | Feed the data-derived pad into the session |
| `sim/Presentation/DemoFreePlaySession.cs` | d | Modify | Pad position from data, constants kept as the cross-check |
| `unity/.../Editor/SceneBuilder.cs` | d | Modify | Only if a new serialized field must exist in the scene |
| `docs/plans/known-bugs.md` | d | Modify | Building collision, skinned meshes, untextured surfaces |
| `docs/00-project-plan.md` | each | Modify | Check off, with numbers and denominators |
| `docs/observations/QUEUE.md` | d | Modify | Queue the compass observation item 25 asks for |
| `docs/14-planetary-scene-data.md`, `docs/17-ksc-facility-data.md`, `docs/20-unity-mesh-format.md` | e | Modify | Implementation-side corrections flow back to the specs, as `3dfefbe` did |

## Verification

Each milestone carries its own verification table. The umbrella-level checks, which no single milestone
can claim on its own:

| Check | Expected | Where |
|---|---|---|
| `dotnet test Periapsis.sln` | green, no new warnings, existing data + sim suites unregressed | every milestone |
| `unity/sync-plugins.ps1` | both plugin DLLs rebuilt for `netstandard2.1` | after any `sim/`/`data/` change |
| Unity-side compile harness | clean at `LangVersion 9` | c, d, e |
| Corpus anomalies | **0** unexplained, every denominator stated | a, b, c |
| Cold-cache space-centre entry | no frame spike large enough to see; load reported through the loading scene | c, d |
| Warm-cache space-centre entry | site built without a visible stall | c, d |
| Buildings visible and correctly proportioned | human, in the Editor — **cannot be delegated** | d |

The last row is the one that decides whether this feature worked. `docs/plans/how-to-implement-a-plan.md`
is explicit that every Unity-side defect this project has had was found by a person looking at the
screen, and 036d's verification table is built accordingly: each check has a correct answer known
independently of the code that produced it.

## Risk / Trade-offs

| # | Concern | Impact | Mitigation |
|---|---|---|---|
| **R1** | **The site faces the wrong way.** `docs/17` §7.3 leaves "local `+x` is east" at `[P]`. The anchor's rotation comes from `Quaternion.LookRotation(localTangent, localUp)` in `DemoFreePlayHost.PlaceKscAnchor`, so a wrong compass assignment rotates the entire complex about the local vertical — every building still correct *relative to every other building*, which is precisely why it is hard to spot | **High** | Expose the site yaw as one serialized field so the correction is a number, not a refactor. 036d's verification includes the two readings `docs/00` item 25 asks for, taken against the loaded runway (whose ends are named `End09`/`End27`, i.e. headings 090°/270°) — which both fixes the site and closes a spec open item |
| **R2** | **Memory.** 552 MB container, 22.3 MB of mesh objects, decoded buffers larger again | **High** | Cross-cutting decision 2 (file-backed open, prefix index, no whole-file read) and 7 (decode on workers, upload on the main thread, tier 1 only by default). Report peak allocation during the load, don't assume it |
| **R3** | **Two implementations of one format.** The ported readers and `docs/analysis-tools/assetprobe/` can drift | Medium | Tests assert the *published corpus numbers* rather than self-computed ones, so drift fails a test. `tools/Validate`'s new `mesh-43` mode makes the whole-corpus claim one command |
| **R4** | **Untextured buildings look wrong enough to be mistaken for broken geometry** | Medium | 036d uses a neutral material with a per-facility tint so silhouettes read clearly, and the plan says so in advance. 036e is the fix, and it is a milestone precisely because it needs new spec work |
| **R5** | **Skinned meshes render in bind pose** (12 `SkinnedMeshRenderer`; `m_BindPose` element order undetermined, `docs/20` §12 item 7) | Medium | Count and log them against a denominator (decision 8). If any is prominent, `docs/20` §12 item 7 already names the measurement that settles it — compose a bind pose against the bone `Transform` chain and require it to land on `m_LocalAABB` |
| **R6** | **Frame cost of ~1,556 static transforms** under a body-mesh parent whose `lossyScale` changes every frame. The existing `LateUpdate` calls `FitWorldScale` per structure | Medium | Apply the per-frame fit to the **site root only**, never per building. `CLAUDE.md`'s presentation-performance rule: only the final display projection is per-frame. Measure with `Time.smoothDeltaTime` bisecting the field, per the same doc's recipe |
| **R7** | **No colliders means a vessel can land inside a building** | Low | Documented in `known-bugs.md`, not hidden. The pad deck keeps its existing collider, so the one surface that matters for play still works |
| **R8** | **Spec gaps discovered mid-implementation.** `docs/20` §11 lists five layout sections confirmed in position but untested in content | Low | They have **0** occurrences in this corpus, so an implementation meeting this install cannot hit them. Implement the cheap branches, label the rest, and do not invent behaviour |
| **R9** | **Scope creep into career/upgrade state** | Low | Tier is a parameter, not a system. 036d instantiates tier 1 and stops |
| **R10** | **The pad may already be in the wrong place on the planet.** `DemoFreePlaySession.StockPad*` were hand-transcribed from `docs/17` §7.2/§7.3, whose coordinate findings decision 10 treats as unverified. Because 036d anchors the site to the pad, a wrong pad moves every building with it and the site still looks internally perfect while sitting on the wrong terrain | **High** | 036c measures the data-derived site position against those constants and **reports the divergence in metres** instead of asserting agreement. 036d's Editor checks include the one thing that cannot be faked by a consistent frame error: the site must sit on plausible terrain — on land, at an elevation matching the ground sampler, not in the ocean or inside a mountain. If the divergence is material, fixing the pad becomes a task in 036d rather than a follow-up |

## Future Enhancements

1. Secondary sites — the northern complex, the island airfield, and the four expansion-era launch sites
   via `docs/17` §4's `float64` (lat, lon, alt) mechanism.
2. Building collision, once `MeshCollider` (64) / `BoxCollider` (65) / `CapsuleCollider` (136) layouts
   are specified — the authored proxies are hand-built per tier and will not match the render meshes.
3. Upgrade tiers driven by a career save, and the `842C23C1` facility payload's capability limits
   (`docs/17` §10 item 5).
4. Destructible structures and wrecks (`docs/17` §8.1's 76 : 76 pairing; the `661100F7` payload is
   undecoded, §10 item 4).
5. Runway launch: the two `End09`/`End27` markers per tier give a heading-selectable spawn.
6. Animated facility geometry — the 31 `Animator` / 8 `Animation` components, and the `*_occlusion`
   proxy sets.
7. Launch-exhaust effects at `PadFXReceiver` (`docs/17` §8.4, layer 30, five `ParticleSystem` children).
8. The terrain-decal component's own placement (`docs/17` §3.3) so the site sits on a flattened plateau
   instead of a procedural disc — which would also retire `BuildTerrain`'s 90 m disc.
9. Retire `BodyHeightMapLoader`'s whole-file 552 MB read in favour of 036a's file-backed open.
10. A `Material`/`Shader` reader general enough for scaled-space materials too (`docs/14` §7.17.5).
