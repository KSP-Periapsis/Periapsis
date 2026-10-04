# 036a-scenefile-externals-hierarchy-task.md — Implementation task

Read `docs/plans/036a-scenefile-externals-hierarchy.md` for full architectural context and
`docs/plans/036-facility-geometry.md` for the umbrella plan and its binding cross-cutting decisions.

**Eight blocks, in order.** Blocks 1–3 are strictly serial. Blocks 4–6 are independent of each other once
3 exists. Do all of them, stop, let the user review. **Do not commit. Do not merge.**

The format specifications are the authority, not this task doc. Where this doc and a spec disagree, the
spec wins and the disagreement gets reported.

## Source files to read first

**Specifications** — read these before writing a line:

- `docs/14-planetary-scene-data.md` §2 (string encodings), §3–§5 (header, type table, object table),
  §7.5 (`GameObject`), §7.8 (`MonoBehaviour` base), §7.9 (`Transform`), §7.17 (the externals table — the
  whole subsection, including §7.17.2's 1-based fit and §7.17.3's `pathName` mapping), §8 item 6 (the 23
  known reciprocity exceptions).
- `docs/17-ksc-facility-data.md` §5.2 (the 33-prefab name pattern), §6 (the mesh-reference accounting and
  its correction table), §12 (what the probe's `Transform` change was and why). **Read §3–§5 and §7 for
  shape only** — umbrella decision 10 removes their published coordinate values as acceptance targets, and
  §5.3's own table contradicts its prose on `FlagPole`'s height.
- `docs/20-unity-mesh-format.md` §1 only — for context on what 036b will need. Do not implement any of it.
- `docs/04-specification-standard.md` and `docs/05-reverse-engineering-method.md` §6–§7 — the confidence
  labels and the "state the denominator" rule that the tests must follow.

**Production code:**

- `data/Scene/SerializedFile.cs` — the container reader you are extending. Note `RawBytes` is `internal`
  and `GetObjectData` returns a `ReadOnlySpan<byte>` over it.
- `data/Scene/BinaryReaders.cs` — `LittleEndianReader` (`ReadAlignedString`, `Align4`, `CanRead`) and
  `BigEndianReader`. Add the C-string read here.
- `data/Scene/CelestialBodyReader.cs:186-215` and `data/Scene/OrbitReader.cs:100-125` — the two
  duplicated `GameObject`-name helper pairs you are replacing. Also note
  `CelestialBodyReader.ParseMonoBehaviourBase` and `MatchesScript`, which are already `internal static`
  and stay where they are.
- `data/Scene/BodyHeightMapCatalog.cs:76` and `data/Scene/LaunchSiteDecalCatalog.cs:80` — the two stale
  cross-file bail-outs. **Comment-only changes.**
- `data/Scene/BodyCatalogue.cs:67-74` — how a `KSP_x64_Data` directory becomes a file path today.
- `sim/Frames/BodyFixedFrame.cs` — read the class doc carefully. It has **two** longitude conventions
  (`ToSpherical` uses `atan2(Y, X)`; `ToElevationSpherical` uses `atan2(X, Y)`) and the doc explains what
  goes wrong if you pick the wrong one.
- `sim/Presentation/DemoFreePlaySession.cs` — the `StockPadLatitudeDegrees` / `StockPadLongitudeDegrees` /
  `StockPadHeightAbovePlateauMetres` constants, and `ResolvePadBodyFixedPosition`. Read them to understand
  what the pad position currently rests on. **Do not modify them, and do not write a test asserting
  agreement with them** — they were transcribed from `docs/17` §7.2/§7.3, which umbrella decision 10 treats
  as unverified. 036c measures the divergence instead.

**Research probes to port from** — `docs/analysis-tools/assetprobe/` is a net10.0 console project outside the solution.
Port the *parse logic*; leave the console modes behind. Do not add the project to `Periapsis.sln`.

- `Objects.cs` — `SerializedFileParser.Parse` yielding `EndPos`.
- `Externals.cs` — `ExternalEntry`, `MetadataTail`, `ExternalsParser.Parse`, `ReadMetadata`, `IndexFile`,
  `ResolveExternalPath`, `ReadLeadingName`.
- `GameObject.cs` — `GameObjectParser.Parse`.
- `Transform.cs` — `TransformParser.Parse` (handles `classId` 4 **and** 224).
- `KscProbe.cs` — `Load`'s `Maps` structure, `MeshOfFilter` and its disposition classification, `WorldPos`
  (the composed TRS chain), `FacilityMap`.

**Test conventions:**

- `tests/Periapsis.Data.Tests/KspCorpus.cs` — `KspDataDirectory` / `InstallRoot`, nullable when no install.
- `tests/Periapsis.Data.Tests/BodyHeightMapCatalogTests.cs` — the precedent for hand-building a whole
  `SerializedFile` in a byte array, and for the synthetic/corpus split. Read its class doc.
- `tests/Periapsis.Data.Tests/AtmosphereReaderTests.cs:16-40` — the canonical skip pattern: nullable
  helper plus early `return`, **not** xUnit `Skip=`.

## Block 1 — C-string read, metadata tail, `Parse` extension

**Files:** `data/Scene/BinaryReaders.cs` (modify), `data/Scene/SerializedFileMetadata.cs` (new),
`data/Scene/SerializedFile.cs` (modify)

Responsibility: read everything from the end of the object table to the end of the metadata region, per
`docs/14` §7.17.1.

- Add a NUL-terminated C-string read to `LittleEndianReader`. It is **not** `ReadAlignedString` — the tail
  uses a different string encoding from object payloads and using the wrong one silently derails every
  subsequent field.
- `MetadataTail` holding `ScriptTypes`, `Externals`, `RefTypeCount`, `UserInformation`, `EndPos`.
  `ExternalEntry` holding `TempEmpty`, `Guid` (16 bytes), `Type`, `PathName`. `ScriptTypeEntry` holding
  `LocalSerializedFileIndex` and `LocalIdentifierInFile`.
- Keep the `align to 4` inside the `scriptTypes` entry even though it is a no-op at that stride — §7.17.1
  retains it deliberately.
- Read `refTypeCount` and skip that many entries. It is **0 in 39 of 39**, so the per-entry layout is
  unexercised: comment it as `[H]` per the spec and do not invent one.
- `SerializedFile` gains `EndPos`, `Externals`, `ScriptTypes`. `Parse(byte[])` populates them after the
  object table. **Nothing before the tail moves** — every existing caller must be unaffected.
- Assert the landing: `EndPos == 20 + metadataSize`. Not `16 +`, not `dataOffset`. Throw
  `InvalidDataException` with both numbers in the message when it does not land.

**Test:** `tests/Periapsis.Data.Tests/SerializedFileMetadataTests.cs` — synthetic first (hand-built tail
with two externals; empty-externals case; and a negative control asserting the aligned-string reader lands
in the wrong place), then the corpus landing figures.

## Block 2 — File-backed open

**File:** `data/Scene/SerializedFile.cs` (modify)

Responsibility: open a `SerializedFile` without materialising its payload region. `sharedassets9.assets`
is **552 MB** and must never be fully read by this path.

- `SerializedFile.Open(string path)`: read enough leading bytes for the header (its Unity version string is
  variable-length), then read through `20 + metadataSize`, then keep a `FileStream` for object data.
- `bool IsFileBacked`.
- `byte[] ReadObjectBytes(ObjectEntry)` — works in both modes; copies the slice when in-memory, seeks and
  reads under a single private lock when file-backed. Validate `byteOffset + byteSize` against the file
  length and throw a clear `InvalidDataException` rather than reading past the end.
- `ReadOnlySpan<byte> GetObjectData(ObjectEntry)` — unchanged for in-memory files; when file-backed, throw
  `InvalidOperationException` whose message names the mode and points at `ReadObjectBytes`. A loud failure
  beats an empty span.
- Track how many bytes were read for metadata and expose it, so a test can assert the 552 MB file was not
  materialised.
- `IDisposable`, closing the stream. Existing `Parse(byte[])` callers are unaffected and need no dispose.

**Test:** in the same file — file-backed vs in-memory byte equivalence over a sample of objects spanning
small and large `byteSize`, and the metadata-bytes-read bound against `sharedassets9.assets`.

## Block 3 — Cross-file resolution

**File:** `data/Scene/AssetWorkspace.cs` (new)

Responsibility: given a source file and a `(m_FileID, m_PathID)` pair, produce the target object.

- Opened over a `KSP_x64_Data` directory; `IDisposable`; caches open `SerializedFile`s by resolved path so
  a corpus walk opens each file once.
- `m_FileID == 0` → the source file. `m_FileID == N ≥ 1` → `Externals[N − 1]`. **1-based.**
- Map `pathName` to a shipped file **by basename**: data directory first, then its `Resources/`
  subdirectory (`docs/14` §7.17.3). This is how `Library/unity default resources` and
  `Resources/unity_builtin_extra` resolve.
- **Never** resolve by `guid` — it is all-zero for 18 of the 20 distinct `pathName`s.
- Do not assume entry order; the first entry differs between files.
- A target file that does not exist, or a `pathId` absent from the target's object table, is a **reported
  result, not an exception**. This reads player-supplied content.
- Expose a small result type carrying the resolved `SerializedFile`, the `ObjectEntry`, and the `classId`
  from the target's own type table — callers need the class to check a reference landed on the right kind
  of object.

**Tests:** `tests/Periapsis.Data.Tests/AssetWorkspaceTests.cs` — the corpus rows from the plan's
verification table: 39-file tail figures, 231/20 externals, 20-of-20 `pathName`s exist, the four files
where max `m_FileID` equals `externalsCount`, 13,919-of-13,919 resolution with class agreement, and the
37 facility mesh references landing on 8 targets whose names and `byteSize`s match `docs/17` §6's table.

The 13,919-reference denominator walks only the layouts already corpus-validated — `GameObject.m_Component`,
`Transform.m_GameObject`/`m_Children`/`m_Father`, `MonoBehaviour.m_GameObject`/`m_Script`,
`Material.m_Shader`, `MeshFilter.m_Mesh`. **Do not use a blind byte scan**: `docs/14` §7.15.3 documents
that it manufactures plausible `PPtr`s out of float data and makes the ratio meaningless.

## Block 4 — `GameObject` reader, and deleting the duplicates

**Files:** `data/Scene/SceneGameObject.cs` (new), `data/Scene/CelestialBodyReader.cs` (modify),
`data/Scene/OrbitReader.cs` (modify)

Responsibility: one `classId 1` reader (`docs/14` §7.5) — component `PPtr` array, `m_Layer`, `m_Name`,
`m_IsActive` — and the removal of both private name-only copies.

- Delete `ResolveGameObjectName` and `ParseGameObjectName` from **both** files in the same change, and
  point their callers at the new reader. There must never be a moment with three copies.
- Do not change `CelestialBodyReader.ParseMonoBehaviourBase` or `MatchesScript`; 036c needs them as they
  are.

## Block 5 — `Transform`, hierarchy, and the oracle

**Files:** `data/Scene/SceneTransform.cs` (new), `data/Scene/SceneHierarchy.cs` (new)

Responsibility: `classId 4` **and 224** with the full TRS retained (`docs/14` §7.9), plus the index that
makes a scene walkable.

- `SceneTransform`: `m_GameObject`, `m_Father`, `m_Children`, `m_LocalRotation` (quaternion),
  `m_LocalPosition`, `m_LocalScale`. The probe originally skipped 40 bytes here; `docs/17` §12 records that
  nothing in this feature works without them.
- `SceneHierarchy`: built from a file's `GameObject` and `Transform` sets — `GameObject` by `pathId`,
  transform-of-`GameObject`, `GameObject`-of-component, children. Port of `KscProbe.Load`'s `Maps`.
- An ancestor walk to a scene root, and a **composed world TRS** that applies quaternion rotation and
  scale, not just translation — port of `KscProbe.WorldPos`. 036c composes spawn markers with it and the
  oracle below depends on it being right.

**Tests:** `tests/Periapsis.Data.Tests/SceneHierarchyTests.cs` — 49,328-of-49,328 parse and tile,
`m_GameObject`/`m_Father` 49,328-of-49,328, children 48,903-of-48,903, reciprocity 48,861-of-48,884 with
the same **23** exceptions `docs/14` §8 item 6 lists, and the 33 tier-prefab roots by name pattern.

**The four hierarchy oracles** (plan §"The hierarchy oracles, and the one that was removed") — H1
reciprocity, H2 downward-vs-upward traversal agreement to 1e-6 relative, H3 invertibility back to the
stored local TRS, H4 scale actually applied. All four are comparisons between two stored quantities or two
independent traversals.

**Do not implement `docs/17` §4.2's coordinate cross-check as a test.** Umbrella decision 10 removes
published coordinate values as acceptance targets. If it is convenient to compute that comparison while
debugging, log it — do not assert it.

## Block 6 — `MeshFilter` reader and disposition

**File:** `data/Scene/SceneMeshFilter.cs` (new)

Responsibility: `classId 33` (`docs/17` §6) — `m_GameObject`, then `m_Mesh` — with a
`MeshReferenceDisposition` of `Ok / Null / External / Dangling / NotAMesh / BadFilter`, resolved through
`AssetWorkspace`.

**Test:** `tests/Periapsis.Data.Tests/SceneMeshFilterTests.cs` — over the 33 tier prefabs, **578** internal
+ **37** external + **1** null = **616**, zero dangling, zero not-a-mesh. The disposition set exists so this
accounting is reproducible rather than quoted; a test that only counts `Ok` would pass with 578 and hide
every other case.

## Block 7 — The frame remap

**File:** `sim/Frames/CorpusFrame.cs` (new)

Responsibility: one place that knows how the corpus's axes relate to `sim`'s. It lives in `sim/` because
`data/` cannot reference `sim/` types — see the comment in `data/Periapsis.Data.csproj`.

- Corpus scene position → `sim` body-fixed: `(x, y, z) → (X, Y, Z) = (x, z, y)`.
- Corpus site direction vector → `(latitudeDegrees, longitudeDegrees, altitudeMetres)` under `docs/17`
  §3.2: `lat = asin(y/r)`, `lon = atan2(z, x)`, `alt = r − R`. Written directly in corpus components; it
  does **not** go through the remap. Keeping the two apart is the point.
- Document in the class XML why the corpus is y-polar while `BodyFixedFrame` is Z-polar, citing `docs/17`
  §3.2 as the source of that convention **and stating that it is provisional** — umbrella decision 10
  treats `docs/17`'s coordinate findings as unverified, and 036c re-measures them.

**Test:** `tests/Periapsis.Sim.Tests/CorpusFrameTests.cs` — all self-consistency, **no published coordinate
values** (umbrella decision 10):

- the remap `(x, y, z) → (x, z, y)` and its inverse round-trip exactly;
- composing the remap with the display swap `Vector3(X, Z, Y)` gives the **identity** — this is the check
  that carries weight, because both conventions are our own code;
- the geodetic reading inverts: a direction vector → `(lat, lon, alt)` → back to a direction must agree
  with the original to 1e-9 relative, for a spread of vectors including equatorial, polar and negative
  components;
- a purely polar vector gives latitude ±90° and a vector in the equatorial plane gives 0°, with longitude
  defined by `atan2` of the two horizontal components;
- altitude is `r − R`, so a vector whose magnitude equals `R` gives 0.

**Epsilon comparisons only — never `==` on a float or double.** Do **not** assert that any of this
reproduces `docs/17` §3.2's tabulated latitudes and longitudes, and do **not** assert agreement with
`DemoFreePlaySession.StockPadLongitudeDegrees`. The axis convention is provisional; 036c measures the
divergence and reports it.

## Block 8 — Cleanup and gate

- Fix the stale cross-file bail-out comments at `data/Scene/BodyHeightMapCatalog.cs:76` (which cites
  `docs/14` §8 item 8 — closed by §7.17) and `data/Scene/LaunchSiteDecalCatalog.cs:78-83`. Name
  `AssetWorkspace` as the mechanism that now exists. **Do not change their behaviour.**
- `dotnet test Periapsis.sln` — green, no new warnings.
- `powershell -File unity/sync-plugins.ps1` — required, because `data/` changed.
- Tick the numbers into `docs/00-project-plan.md` where the milestone belongs.

## Implementation notes

- `data/` and `sim/` have **zero** `UnityEngine` references. Enforced in CI.
- `data/` targets `net8.0;netstandard2.1`. Check the `netstandard2.1` leg builds, not just `net8.0` — the
  probe you are porting from is net10.0 and will use APIs that are not there.
- Never compare floats or doubles with `==`. Use `Math.Abs(a - b) < epsilon` or an integer comparison of
  `BitConverter.SingleToInt32Bits` patterns when the spec says "bit-identical". Pick the epsilon for the
  quantity: 1e-5 relative for bounding boxes, 1e-6 degrees for coordinates, 1e-9 for angles.
- Every corpus assertion carries its denominator in the test's XML doc comment, e.g. *"39 of 39 files land
  exactly on 20 + metadataSize (docs/14 §7.17.1)"*.
- Asset and object names (`"sharedassets0.assets"`, `"obj_tower"`, `"Library/unity default resources"`) are
  **quoted data literals** a loader must byte-match. They are permitted by `CLAUDE.md`'s naming rule. New
  project-authored identifiers must not contain marks.
- **No game content in the repository or in a test file.** No vertex data, no mesh dumps, no extracted
  bytes. Tests assert counts, sizes, names and oracle agreement computed at runtime from the player's own
  install.
- Do not add `docs/analysis-tools/assetprobe/` to `Periapsis.sln`.

## Acceptance criteria

- [x] `SerializedFile.Parse` exposes `EndPos`, `Externals`, `ScriptTypes`; `EndPos == 20 + metadataSize`
      on **39 of 39** corpus files
- [x] The landing is asserted, not assumed — a hand-built synthetic tail round-trips, and the
      aligned-string reader is shown to land in the wrong place
- [x] `SerializedFile.Open(path)` reads metadata only; `sharedassets9.assets` is never materialised, and a
      test asserts the bound
- [x] `ReadObjectBytes` returns byte-identical data in both modes
- [x] `GetObjectData` on a file-backed file throws `InvalidOperationException` naming the mode
- [x] `AssetWorkspace` resolves `m_FileID != 0` 1-based; **13,919 of 13,919** external references resolve
      with class agreement
- [x] The four files where max `m_FileID == externalsCount` are asserted — the standalone falsification of
      0-based indexing
- [x] The 37 facility mesh externals resolve to **8** distinct targets, **8 of 8** `classId 43`, names and
      `byteSize`s matching `docs/17` §6's table; **4** builtin primitives vs **33** authored
- [x] `pathName` resolution covers the data directory and its `Resources/` subdirectory; **20 of 20**
      distinct names exist; resolution never uses `guid`
- [x] `SceneGameObject` exists and **both** duplicated name-helper pairs are deleted
- [x] `SceneTransform` retains the full TRS for `classId` 4 and 224
- [x] Reciprocity (**H1**) is **48,861 of 48,884** with the same **23** known exceptions
- [x] **H2**: downward (`m_Children`) and upward (`m_Father`) traversal compose to the same world TRS across
      the 33 tier prefabs, within 1e-6 relative
- [x] **H3**: a composed world position inverted through its parent's world TRS returns the stored local
      position, rotation and scale within epsilon
- [x] **H4**: for at least one node with a non-unit-scale ancestor, the composed offset differs from the
      naive sum of local translations — scale is genuinely applied
- [x] **No test asserts a coordinate value published in `docs/17`** (§3.2's latitudes/longitudes, §4.2's
      cross-check, §5.3's positions, §7's marker offsets). Grep the new test files for those numbers before
      declaring done
- [x] `MeshFilter` disposition over the 33 tier prefabs is **578 + 37 + 1 = 616**, zero dangling
- [x] **33** tier-prefab roots found by the name pattern
- [x] `sim/Frames/CorpusFrame` exists with the remap, the provisional §3.2 geodetic reading, and the
      identity round trip; its tests are self-consistency only and assert nothing against
      `DemoFreePlaySession.StockPad*`
- [x] The two stale cross-file bail-out comments are corrected, with **no behaviour change**
- [x] No float `==` anywhere in the new code
- [x] `dotnet test Periapsis.sln` green, no new warnings, existing suites unregressed
- [x] `netstandard2.1` leg of `data/` builds
- [x] `unity/sync-plugins.ps1` run successfully
- [x] No game content committed; no `docs/analysis-tools/assetprobe/` project added to the solution
