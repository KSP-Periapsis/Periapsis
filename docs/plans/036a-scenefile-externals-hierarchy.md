# 036a-scenefile-externals-hierarchy.md — Container tail, cross-file references, and the scene hierarchy

> **Status: planned.** Milestone **a** of `docs/plans/036-facility-geometry.md`. Read that umbrella plan
> first — its cross-cutting decisions bind here. Pure parser work: no rendering, no facility content,
> nothing visible changes in the game.

## Goal

`Periapsis.Data` can read a Unity `SerializedFile` completely — including the metadata tail it currently
stops short of — resolve any `PPtr` in the corpus to the object it names *even when that object lives in
another file*, and walk a scene hierarchy from a `GameObject` down through its `Transform` children to
its `MeshFilter`s. Without a 552 MB allocation.

Success is measured in denominators: every published corpus figure for these structures is reproduced by
production code under `dotnet test`, not just by the research probe that first found it.

## Problem

`data/Scene/SerializedFile.cs` parses the header, the type table and the object table, then returns. The
metadata region continues past the object table (`docs/14` §7.17.1) and holds the `scriptTypes` array,
the **externals table**, the ref-type array and a `userInformation` string. None of it is read, so:

- There is no `EndPos`. Nothing downstream can say where metadata ends, which is the oracle that proves
  the tail was read correctly.
- `m_FileID != 0` is unresolvable. Two shipped readers already bail out on it, and one cites a document
  item that no longer exists as an open question:
  - `data/Scene/BodyHeightMapCatalog.cs:76` — *"Cross-file reference — the externals table is undecoded
    (`docs/14` §8 item 8)"*, returns `null` when `mapFileId != 0`. `docs/14` §7.17 closed that item, so the
    comment is now actively misleading.
  - `data/Scene/LaunchSiteDecalCatalog.cs:78-83` — the same bail-out shape (log, then `return null` on
    `mapFileId != 0`), without the citation.
- `docs/17` §6's correction is unreachable in code: **33 of the 37** external facility mesh references are
  authored meshes in `sharedassets0.assets`, and 4 more are in `<data>/Resources/unity default resources`.
  A facility loader that cannot cross files cannot render a higher-tier prefab completely.

`classId 1` (`GameObject`) is read only for its *name*, by two copies of the same private helper pair —
`CelestialBodyReader.ResolveGameObjectName` + `ParseGameObjectName` (`data/Scene/CelestialBodyReader.cs:
186-215`) and the identical pair again in `data/Scene/OrbitReader.cs:100-125`. `classId` 4, 23, 33 and 43
have **zero** production code.

And every reader takes a whole-file `byte[]`. `sharedassets9.assets` is **552 MB** (`docs/14` §9) and is
the file the facility prefabs live in; `unity/.../BodyHeightMapLoader.cs:107` documents the existing
decision not to read it twice. A facility loader must not undo that decision by accident.

## Solution

### The metadata tail

A new `data/Scene/SerializedFileMetadata.cs` holds the tail types and its parser, laid out exactly per
`docs/14` §7.17.1: `scriptTypeCount` then that many `(int32 localSerializedFileIndex, align-4, int64
localIdentifierInFile)`; `externalsCount` then that many `(empty cstring, byte[16] guid, int32 type,
cstring pathName)`; `refTypeCount` then that many ref-types; a trailing `cstring userInformation`.

Two details that will break a naive port, both recorded in the spec:

- **These strings are NUL-terminated C strings, not the `int32`-length-prefixed aligned strings object
  payloads use.** `docs/14` §2 originally said C strings occur "only inside the fixed header"; §7.17.1
  corrects that — they occur in the metadata tail too. The existing `LittleEndianReader.ReadAlignedString`
  is the *wrong* reader here and a new C-string read is needed.
- **The metadata region ends at `20 + metadataSize`, not `16 + metadataSize` and not `dataOffset`.** The
  base was derived by a constant 4-byte overshoot across all 39 files, and `dataOffset` coincides with the
  metadata end in only **2 of 39**. This is the landing oracle; the parser must assert it.

`refTypeCount` is **0 in 39 of 39**, so the per-entry ref-type layout is `[H]` — read the count, skip the
array (which is empty), and say so in a comment rather than inventing a layout.

`SerializedFile` gains `EndPos`, `Externals` and `ScriptTypes`, and `Parse(byte[])` populates them. Every
existing caller keeps working: the tail is read after the object table, so nothing before it moves.

### File-backed open

`SerializedFile.Open(string path)` reads only what the metadata needs and never the payload region:

1. Read the first few kilobytes — enough for the header's variable-length Unity version string.
2. From `metadataSize`, read up to `20 + metadataSize` bytes total. That region contains the header, type
   table, object table and the new tail — everything except object payloads.
3. Keep an open `FileStream` for object data, read by seek under a single `object` lock.

Byte access becomes two methods:

- `ReadOnlySpan<byte> GetObjectData(ObjectEntry)` — unchanged, zero-copy, **in-memory files only**; throws
  `InvalidOperationException` naming the mode when the file is file-backed. A loud failure here is better
  than a silent empty span.
- `byte[] ReadObjectBytes(ObjectEntry)` — works in both modes; copies the slice when in-memory, seeks and
  reads when file-backed.

New consumers (036b's mesh reader, 036c's extractor) use `ReadObjectBytes`. Existing consumers keep the
span. The lock is sufficient for `LoadingSceneManager.RunParallelPhase` workers because object reads are
small next to the decode that follows them; a worker that turns out to be I/O-bound can open its own
handle instead, and the design allows that without change.

This subsumes the "prefix index" `docs/analysis-tools/assetprobe/Externals.cs:91` needed for the same reason — the probe
had no file-backed mode, so it read the metadata region separately. Production gets one mechanism.

### Cross-file resolution

`data/Scene/AssetWorkspace.cs` is the resolver, and the only type in `data/` that knows more than one file
exists.

- Opened over a `KSP_x64_Data` directory; `IDisposable`; caches open `SerializedFile`s by resolved path so
  a corpus walk opens each file once.
- `pathName` → shipped file **by basename**, looked up first in the data directory and then in its
  `Resources/` subdirectory (`docs/14` §7.17.3). The two Unity builtin pseudo-files
  (`Library/unity default resources`, `Resources/unity_builtin_extra`) resolve through the same rule;
  their GUIDs are a nonzero constant but the other 18 distinct `pathName`s have all-zero GUIDs, so
  **resolution goes through `pathName`, never through `guid`**.
- `m_FileID == 0` names the file itself; `m_FileID == N ≥ 1` names `Externals[N − 1]`. **1-based**, per
  `docs/14` §7.17.2's exhaustive fit: 1-based resolves 13,919 of 13,919 external references, 0-based
  resolves 874.
- A missing target file or a `pathId` absent from the target's object table is a **reported disposition,
  not an exception** — this is a system boundary reading player-supplied content.
- Entry order is not fixed and must not be assumed (the first entry is `globalgamemanagers.assets` in 27
  of 39 files, a builtin in 12).

### Hierarchy readers

Three small readers plus one index, each a port of the corresponding probe with the console modes left
behind:

- `data/Scene/SceneGameObject.cs` — `classId 1` (`docs/14` §7.5): component `PPtr` array, `m_Layer`,
  `m_Name`, `m_IsActive`. Replaces both duplicated name-only helper pairs; those two private copies are
  deleted, not left alongside.
- `data/Scene/SceneTransform.cs` — `classId 4` **and 224** (`docs/14` §7.9): `m_GameObject`, `m_Father`,
  `m_Children`, and the full TRS (`m_LocalRotation`, `m_LocalPosition`, `m_LocalScale`). The probe had to
  be changed to retain TRS at all — `docs/17` §12 records that its earlier version skipped 40 bytes —
  and nothing in this milestone works without them.
- `data/Scene/SceneMeshFilter.cs` — `classId 33` (`docs/17` §6): `m_GameObject`, then `m_Mesh` at
  +12/+16. Carries a `MeshReferenceDisposition` enum — `Ok / Null / External / Dangling / NotAMesh /
  BadFilter` — resolved through the workspace. The disposition set is not decorative: it is what makes
  `docs/17` §6's `578 + 37 + 1 = 616` accounting reproducible instead of merely quoted.
- `data/Scene/SceneHierarchy.cs` — the port of `KscProbe.Load`'s `Maps`: `GameObject` by `pathId`,
  transform-of-`GameObject`, `GameObject`-of-component, children. Plus the two walks 036c needs and the
  tests want now: an ancestor walk to a scene root, and a **composed world TRS** (quaternion rotation and
  scale, not just translation) — the probe's `worldpos`.

### One frame remap, in `sim/`

`sim/Frames/CorpusFrame.cs` owns the corpus↔`sim` axis remap from the umbrella's cross-cutting decision 3.
It lands in `sim/` rather than `data/` because `data/` cannot reference `sim/` types — `Periapsis.Sim`
already references `Periapsis.Data`, and `data/Periapsis.Data.csproj` compiles `sim/Curves/**` in
precisely to avoid the dependency running the other way.

Three members, each with a test:

- corpus scene position → `sim` body-fixed: `(x, y, z) → (X, Y, Z) = (x, z, y)`.
- corpus site direction vector → `(latitudeDegrees, longitudeDegrees, altitudeMetres)` under `docs/17`
  §3.2: `lat = asin(y/r)`, `lon = atan2(z, x)`, `alt = r − R`. This one needs no remap — it is written
  directly in corpus components — and keeping it separate from the remap is what stops the two conventions
  from being conflated.
- the round trip: composing the remap with the `sim`→display swap `Vector3(X, Z, Y)` must give the
  identity, because a corpus `Transform` position and a Unity display position are the same kind of
  quantity in the same orientation.

**The second member is provisional, and umbrella decision 10 is why.** The y-polar / `atan2(z, x)`
convention is a `docs/17` §3.2 coordinate finding, fixed by §4.2's cross-check — and both are now treated
as unverified. The first and third members rest only on our own two conventions (`BodyFixedFrame` and
`DisplayScale`, both our code) and are solid; the identity round trip is therefore the test that carries
weight here, and the geodetic member is tested for **self-consistency** — a vector and its recovered
`(lat, lon, alt)` must invert back to the same direction within 1e-9, and a purely polar vector must give
±90° latitude — not against any published coordinate. Its XML doc must say in terms that the axis
assignment is provisional pending 036c's measurement.

What this does **not** settle is which horizontal axis is east (`docs/17` §7.3, `[P]`) — that is risk R1 in
the umbrella plan and belongs to 036d.

### Deliberately not in this milestone

- The two cross-file bail-outs keep their behaviour. Only their **comments** change — `BodyHeightMapCatalog`
  stops citing a closed document item, and both point at `AssetWorkspace` as the mechanism that now exists.
  `docs/14` §7.14.5 reports 11 of 11 elevation bindings resolving in-file, so the branch may never fire;
  changing shipped elevation behaviour is not this milestone's business.
- No `Mesh` (43) reader — that is 036b.
- No facility roster, no tier arrays, no spawn markers — 036c.
- `BodyHeightMapLoader`'s whole-file 552 MB read stays as it is. Retiring it in favour of the file-backed
  open is umbrella Future Enhancement 9.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `data/Scene/SerializedFileMetadata.cs` | New | `MetadataTail`, `ExternalEntry`, `ScriptTypeEntry`, C-string reader (`docs/14` §7.17.1) |
| `data/Scene/SerializedFile.cs` | Modify | Parse the tail; expose `EndPos`/`Externals`/`ScriptTypes`; add `Open(path)`, `IsFileBacked`, `ReadObjectBytes` |
| `data/Scene/BinaryReaders.cs` | Modify | Add a NUL-terminated C-string read; the existing aligned-string read is wrong for the tail |
| `data/Scene/AssetWorkspace.cs` | New | Cross-file `PPtr` resolution, `pathName`→file mapping, cached opens |
| `data/Scene/SceneGameObject.cs` | New | `classId 1` reader (`docs/14` §7.5) |
| `data/Scene/SceneTransform.cs` | New | `classId 4`/`224` reader with full TRS (`docs/14` §7.9) |
| `data/Scene/SceneMeshFilter.cs` | New | `classId 33` reader + `MeshReferenceDisposition` (`docs/17` §6) |
| `data/Scene/SceneHierarchy.cs` | New | Parent/child/owner maps, ancestor walk, composed world TRS |
| `data/Scene/CelestialBodyReader.cs` | Modify | Delete the duplicated name helpers; use `SceneGameObject` |
| `data/Scene/OrbitReader.cs` | Modify | Same deletion |
| `data/Scene/BodyHeightMapCatalog.cs` | Modify | Comment only — stop citing a closed doc item |
| `data/Scene/LaunchSiteDecalCatalog.cs` | Modify | Comment only — same |
| `sim/Frames/CorpusFrame.cs` | New | The one corpus↔`sim` axis remap and the §3.2 geodetic reading |
| `tests/Periapsis.Data.Tests/SerializedFileMetadataTests.cs` | New | Synthetic tail bytes + corpus landing/externals figures |
| `tests/Periapsis.Data.Tests/AssetWorkspaceTests.cs` | New | 1-based fit, `pathName` mapping, the 37 facility refs |
| `tests/Periapsis.Data.Tests/SceneHierarchyTests.cs` | New | Reciprocity, and `docs/17` §4.2's oracle end to end |
| `tests/Periapsis.Data.Tests/SceneMeshFilterTests.cs` | New | The 578 + 37 + 1 = 616 accounting |
| `tests/Periapsis.Sim.Tests/CorpusFrameTests.cs` | New | Remap, geodetic reading, identity round trip |
| `docs/00-project-plan.md` | Modify | Record the milestone with its numbers |

## Implementation Order

1. **C-string read + tail types + `Parse(byte[])` extension.** Assert the landing oracle immediately;
   nothing else is trustworthy until `20 + metadataSize` lands on 39 of 39.
2. **File-backed `Open` + `ReadObjectBytes`.** Add the in-memory/file-backed equivalence test before
   anything consumes it — a seek bug here becomes a geometry bug two milestones later.
3. **`AssetWorkspace`.** Cross-file resolution, then the 1-based fit test and the 37-facility-reference
   test.
4. **`SceneGameObject`**, and delete the two duplicated helper pairs in the same step so there is never a
   moment with three copies.
5. **`SceneTransform` + `SceneHierarchy`**, then the reciprocity figures and `docs/17` §4.2's oracle.
6. **`SceneMeshFilter`** and the 616 accounting over the 33 tier prefabs.
7. **`sim/Frames/CorpusFrame`** and its three tests.
8. Comment fixes, full `dotnet test`, `unity/sync-plugins.ps1`.

Steps 4–6 are independent of each other once 3 exists and could be parallelised across delegates; 1–3 are
strictly serial.

## Verification

### Synthetic-byte tests (no install required)

Following `tests/Periapsis.Data.Tests/BodyHeightMapCatalogTests.cs`'s precedent of hand-building a whole
`SerializedFile`:

| Test | Asserts |
|---|---|
| Tail round trip | A hand-built tail with two externals yields both `pathName`s, the 16-byte GUIDs, `type`, and `EndPos == 20 + metadataSize` |
| C-string vs aligned-string | A tail read with the aligned-string reader lands in the wrong place — pins *why* the new reader exists |
| Empty externals | `externalsCount == 0` still lands exactly, and `userInformation` is still read |
| Hierarchy fragment | A hand-built `GameObject` + `Transform` pair resolves parent↔child both ways |
| Disposition | A `MeshFilter` with `m_FileID != 0` and no workspace reports `External`; a null `m_PathID` reports `Null` |

### Corpus tests (skip when no install, per `KspCorpus`)

Every row states its denominator, per `docs/04-specification-standard.md`.

| Check | Expected | Source |
|---|---|---|
| Tail parse lands exactly on `20 + metadataSize` | **39 of 39** files | `docs/14` §7.17.1 |
| Landing on `dataOffset` instead | **2 of 39** — asserted as the *negative* control that the base is right | `docs/14` §7.17.1 |
| Total externals entries / distinct `pathName`s | **231** / **20** | `docs/14` §7.17.3 |
| `pathName`s resolving to a file that exists | **20 of 20** | `docs/14` §7.17.3 |
| Per-file `externalsCount` range | **1 to 11** | `docs/14` §7.17.3 |
| Leading empty C string / `type == 0` | **231 of 231** / **231 of 231** | `docs/14` §7.17.1 |
| `refTypeCount == 0` | **39 of 39** | `docs/14` §7.17.1 |
| GUID all-zero for ordinary targets, the two nonzero constants for the builtins | **18 of 20** / **2 of 20** | `docs/14` §7.17.3 |
| Files where max `m_FileID` equals `externalsCount` (falsifies 0-based on its own) | **4** — `resources.assets`, `sharedassets0/2/7` | `docs/14` §7.17.2 |
| External `PPtr`s from the validated layouts that resolve | **13,919 of 13,919** | `docs/14` §7.17.2 |
| Resolved target `classId` agrees with the declaring field | **13,919 of 13,919** | `docs/14` §7.17.2 |
| Facility `m_Mesh` externals → distinct targets, all `classId 43` | **8 of 8** | `docs/17` §6 |
| Those 8 targets' names and `byteSize`s | match §6's correction table, including `obj_tower` **165,380** and `RnD_ap_cylinderRoom_01` **25,756** ×**15** | `docs/17` §6 |
| Of the 37: builtin primitives vs authored | **4** vs **33** | `docs/17` §6 |
| `Transform` parse and tile exactly | **49,328 of 49,328** | `docs/14` §7.9, re-verified in `docs/17` §12 |
| `m_GameObject`/`m_Father` resolve | **49,328 of 49,328** | `docs/17` §12 |
| Children resolve | **48,903 of 48,903** | `docs/17` §12 |
| Parent↔child reciprocity | **48,861 of 48,884**, same **23** known exceptions | `docs/14` §8 item 6 |
| Tier-prefab `MeshFilter` accounting | **578** internal + **37** external + **1** null = **616**, zero dangling | `docs/17` §6 |
| Tier-prefab roots found by name pattern | **33** | `docs/17` §5.2 |
| File-backed vs in-memory byte equivalence | identical on a sample spanning small and large objects | internal oracle |
| Metadata bytes read for `sharedassets9.assets` | a small fraction of the 552 MB file — asserted against a bound, not left to inspection | umbrella decision 2 |

### The hierarchy oracles, and the one that was removed

`docs/17` §4.2's cross-check — a `GameObject` carrying both a `Transform` position and a stored `float64`
(lat, lon, alt) triple that must agree — was this milestone's intended end-to-end oracle. **It is removed
here, per umbrella decision 10**: it asserts coordinate values published in a document whose coordinate
findings are now treated as unverified, so passing it would prove nothing and failing it would not prove
the parse wrong. The machinery to compute it is not lost; it moves to 036c, where the same comparison is
**logged as a measurement with its magnitude** rather than asserted.

What replaces it are four checks that need no document at all. Each is a two-sided comparison against
stored data, which is what makes it an oracle rather than a restatement:

| # | Check | Why it is independent of the code under test |
|---|---|---|
| **H1** | Parent↔child **reciprocity**: every child's `m_Father` names its parent, and every parent's `m_Children` contains the child | Two separately stored fields that must agree. A wrong `Transform` offset breaks one side and not the other. Expected **48,861 of 48,884** with the same **23** exceptions `docs/14` §8 item 6 lists — a *structural* figure about parse correctness, not a coordinate value |
| **H2** | **Two traversals, one answer**: compose every node's world TRS in the 33 tier prefabs once by walking `m_Children` down from the root and once by walking `m_Father` up from the node; the results must agree to 1e-6 relative | Same technique `docs/17` §5.2 used to close the prefab roster — two independent enumerations agreeing exactly. Catches order-of-multiplication and quaternion-convention errors, which a single traversal cannot |
| **H3** | **Invertibility**: a node's composed world position, transformed back through its parent's inverse world TRS, must return the *stored* `m_LocalPosition`, `m_LocalRotation` and `m_LocalScale` within epsilon | Both ends are stored bytes. Catches axis swaps and a rotation applied on the wrong side |
| **H4** | **Scale is actually applied**: for at least one node whose ancestor chain carries a non-unit `m_LocalScale`, the composed world offset must differ from the naive sum of local translations | The probe's `worldpos` composes "quaternion rotation and scale, not just translation" (`docs/17` §12); a translation-only port passes every other check and is wrong. This is the assertion that fails if scale is dropped |

Also retained, and likewise document-free: exact byte consumption on **49,328 of 49,328** `Transform`
objects, and file-backed versus in-memory byte equivalence.

H2 and H3 are the pair to look at when reviewing this milestone. Between them they pin the composed-TRS
code from two directions without a single published coordinate.

### Regression

| Check | Expected |
|---|---|
| `dotnet test Periapsis.sln` | green; existing data + sim suites unchanged |
| Body catalogue, orbits, atmosphere, height maps, launch-site decals, body textures | all still build from an install — the tail is additive, but `Parse` is on every one of those paths |
| `CelestialBodyReader` / `OrbitReader` after helper deletion | identical names resolved; their existing tests are the check |
| Build warnings | none introduced |
| `unity/sync-plugins.ps1` | both DLLs rebuild for `netstandard2.1` |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| The tail parse shifts something earlier and silently corrupts a shipped reader | Medium | The tail is read *after* the object table, so no earlier offset moves; the full existing suite is the regression net, and it covers all six `data/Scene` consumers of `Parse` |
| File-backed mode hands out a span over nothing | Medium | `GetObjectData` throws with the mode named rather than returning empty; `ReadObjectBytes` is the documented path for new code |
| Concurrent seek/read from worker threads | Medium | One lock around seek+read; documented, and the design permits a per-worker handle if profiling ever says otherwise |
| Port drifts from `docs/analysis-tools/assetprobe/` | Medium | Tests assert the published corpus figures, not self-computed ones (umbrella decision 1 / risk R3) |
| `netstandard2.1` surface — the probe is net10.0 | Low | `data/` already uses `init` accessors and `ref struct` readers under `Polyfill`; avoid `System.IO` APIs absent from netstandard2.1 and check the `netstandard2.1` leg of the build explicitly, not just `net8.0` |
| Deleting the duplicated name helpers breaks a caller the search missed | Low | Both copies are `private`; the compiler is the check |
| The 13,919-reference test is slow | Low | It walks only the layouts already validated, not a blind byte scan (`docs/14` §7.17.2 explains why a blind scan would be meaningless). If it is still slow, mark it as the corpus-tier test it is — but do not shrink the denominator |

## Future Enhancements

1. Follow cross-file references in `BodyHeightMapCatalog` / `LaunchSiteDecalCatalog` now that they can be
   resolved.
2. Retire `BodyHeightMapLoader`'s whole-file read in favour of `SerializedFile.Open`.
3. A general `PPtr<T>` value type so field readers stop hand-rolling the 12-byte shape.
4. `MeshRenderer` (`classId 23`) — needed by 036e, not before.
5. Expose the externals table in `tools/Validate` as a `scenefile` corpus mode, alongside 036b's `mesh-43`.
