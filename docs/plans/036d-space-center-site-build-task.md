# 036d-space-center-site-build-task.md — Implementation task

Read `docs/plans/036d-space-center-site-build.md` for full architectural context (including the
`ObjectNode.IsActive` amendment near the top of its "What gets built, and what does not" section — found
during this task's own Stage-1 investigation, not in the plan's original text) and
`docs/plans/036-facility-geometry.md` for the umbrella plan and its binding cross-cutting decisions,
**especially decision 10**: no test in this task asserts a coordinate value copied from `docs/17`.

**Eleven blocks, in order** (the plan's own Implementation Order). Blocks 1–2 are prerequisites for
everything else; blocks 3–9 are the site build itself and are serially dependent in the order given; blocks
10–11 are cleanup and the gate. Do all of them, stop, let the user review. **Do not commit. Do not merge.**

The plan document is the authority, not this task doc. Where this doc and the plan disagree, the plan wins
and the disagreement gets reported.

## Source files to read first

**The plan and its dependencies:**

- `docs/plans/036d-space-center-site-build.md` — the whole document, especially "Anchor the site by its pad
  marker, not by its centre" (the load-bearing decision) and the `ObjectNode.IsActive` amendment.
- `docs/plans/036-facility-geometry.md` — cross-cutting decisions 2 (never allocate the 552 MB file), 3 (the
  one frame remap, and what it does *not* cover — 036d never converts a corpus direction vector into a
  geodetic position), 7 (load off the main thread, millisecond budget), 10 (coordinates are measured, never
  asserted from `docs/17`).
- `docs/17-ksc-facility-data.md` §5 (roster, tier arrays, non-contiguous tier names), §7.1 (spawn markers,
  `MarkerAnchor`), §8.3–§8.4 (`m_IsActive`, `*_occlusion`, colliders, the 616/603 accounting). **Read for
  shape only** — its coordinate tables are not acceptance targets (decision 10).
- `docs/19-camera-and-origin-contracts.md` §3 (parenting vs per-frame placement — static clusters are
  parented once, never written in world space) and §4 (float32 precision at `Factor = 1`; this milestone's
  parented, frozen-scene case is the one §4 says is tolerable).

**Production code — data layer (already merged, 036a–c):**

- `data/Model/ModelExtract.cs` — `ObjectNode`'s constructor and properties. You are adding one field.
- `data/Scene/FacilityModelExtractor.cs` — `BuildNode` builds the `ObjectNode` tree today without an active
  flag; `data/Scene/SceneGameObject.cs`'s `IsActive` property is already parsed and available on the `go`
  local variable `BuildNode` already has.
- `data/Scene/FacilityCatalogue.cs` — `FacilityCatalogue.Build`, `FacilityNode` (name, local TRS, tier
  refs, `IsUpgradable`), `FindTierPrefabsByName`.
- `data/Scene/FacilitySpawnMarkers.cs` — `FindAll` returns `TierSpawnData` per tier prefab: `Markers`
  (`SpawnMarkerInfo` with `RelativePosition` already composed through the prefab's own rotation/scale, and
  `ParentName` for `End09`/`End27`), `MarkerAnchor`.
- `data/Scene/FacilityDivergenceReport.cs` — `Build(sf, bodyRadiusMetres, stockLat, stockLon, stockHeight)`
  returns the measured separation. **Now fixed** (see below) — no longer needs a workaround.
- `data/Scene/SceneNamedLocation.cs` — `ReadAll` returns `(GameObjectName, DisplayName, LocalizationKey)`
  for the `6A102EB8` component; use `DisplayName` for marker labels where one exists, per the plan.
- `sim/Frames/CorpusFrame.cs` — the one frame remap, and `unity/Assets/Periapsis/Scripts/BodyRenderer.cs`'s
  `BodyFixedToMeshLocal`/`MeshLocalToBodyFixed` — the axis-swap + scale conversion every placement in this
  task must go through. **Never write a fresh conversion inline; call these.**

**Production code — Unity side (what this task modifies):**

- `unity/Assets/Periapsis/Scripts/SpaceCenter/SpaceCenterController.cs` — the whole file. Note in
  particular: `StructureEntry` (a serializable struct with `id`, `label`, `colour`, `size`, `offsetLocal`,
  an unused `addCollider` field), `BuildStructures`/`BuildStructuresInternal` (the two-cube pre-wiring to
  delete), `BuildTerrain` (the 90 m disc to resize from data), `RelocateSessionPadToSiteMarker` (searches
  `structures` for `id == "launch_pad_marker"` — to be inverted), `LateUpdate`'s per-`_structureGo`
  `FitWorldScale` loop (to move to `_siteRoot` only), `FitWorldScale` itself (the static helper — reused,
  not rewritten), `SetMarkersInteractive`, `MetresToSiteLocal`, `DestroySite`. **No other file in the repo
  reads `StructureEntry` or `.structures`** — confirmed by a repo-wide grep during this task's
  investigation, so replacing the seed data is safe.
- `unity/Assets/Periapsis/Scripts/PartLoader.cs` — `BuildObjectHierarchy` (line ~391), the method
  `FacilityModelBuilder` mirrors. Read its collider-name check (`isCollider = !isRoot && name contains
  "COL" or "collider"`, case-insensitive substring, **not** prefix-only despite its own comment) and
  understand *why* the plan says not to touch or generalise it — `docs/17` §8.4's facility node names
  (`collider_support_2` next to `gasTanks`, `concreteSlope1`) don't follow the `.mu` convention closely
  enough to reuse safely, and this milestone does not build colliders at all (see "Not built" in the plan).
  Read `ConvertMeshDataListToUnityMesh` for the merge-many-`MeshData`-into-one-`Mesh` pattern
  `FacilityModelBuilder` also needs.
- `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` — `KscTransform`, `PlaceKscAnchor` (parent-local
  rotation via `LookRotation(tangent, localUp)` — **never** `transform.up`, a world-space setter),
  `TryPlaceKscAnchorIfPending`. You are not changing the anchor placement logic itself; you are changing
  what `SpaceCenterController` builds once it is anchored, and how the pad is derived from the anchored
  site rather than the other way round.
- `sim/Presentation/DemoFreePlaySession.cs` — `StockPadLatitudeDegrees`/`StockPadLongitudeDegrees`/
  `StockPadHeightAbovePlateauMetres`, `ResolvePadBodyFixedPosition`. These stay in place as the fallback
  for a session that has not visited the hub; only their role changes (cross-check, not the anchor).
- `unity/Assets/Periapsis/Editor/SceneBuilder.cs` — only if `siteYawDegrees` or the occlusion toggle need a
  non-default value baked into `WorldScene.unity` at generation time (`AddComponent<T>()` alone only bakes
  in whatever the C# initializer says *at generation time* — a later default-value change does nothing to
  an already-built scene, per the `Navball`/`MenuBackdrop` precedent in this file using
  `SerializedObject`/`FindProperty`). A default of `0f` for `siteYawDegrees` needs no such treatment.

**Test conventions:**

- `tests/Periapsis.Data.Tests/FacilityDivergenceTests.cs` — the corrected regression guard (see below);
  follow its pattern (real `StockPad*` constants, a sane-ceiling assertion rather than an exact figure) for
  any new data-layer test in this task.
- `tests/Periapsis.Data.Tests/KspCorpus.cs` — nullable `KspDataDirectory`, corpus tests return early when
  absent.

## A bug already fixed, upstream of this task

`data/Scene/SceneStaticObjectPlacement.cs`'s direction-vector magnitude gate shipped inverted (`mag <
10000f` instead of `docs/17` §3.1's `1e4 ≤ |v| ≤ 1e7`), which made `FacilityDivergenceReport` silently pick
the wrong instance. **Already fixed** on this branch, before this task doc was written — the corrected
separation between the data-derived `KSC` site position and `DemoFreePlaySession.StockPad*` is **447 m**,
not the ~1,362 km the bug produced. This is why umbrella risk R10 ("the pad may be globally wrong") is
**not** a blocker for this task: 447 m is consistent with the site root and the pad marker being two
different points on the same correct site, exactly as the plan's pad-marker-anchoring decision expects.
Verification check 5 (plausible terrain under the anchored site) still applies — it is the check that would
catch a *genuinely* wrong pad, and 447 m does not by itself prove the anchoring is right, only that it is
not catastrophically wrong.

## Block 1 — `ObjectNode.IsActive`

**Files:** `data/Model/ModelExtract.cs` (modify), `data/Scene/FacilityModelExtractor.cs` (modify)

- Add `bool IsActive` to `ObjectNode`, defaulting to `true` in the constructor so every existing `.mu`-path
  caller is unaffected without changes.
- `FacilityModelExtractor.BuildNode` already has `go` (the `SceneGameObject`) in scope where it currently
  reads `go.Name`; read `go.IsActive` there too and pass it into the `ObjectNode` constructor. When `go` is
  null (the "(unknown)"/"(unnamed)" fallback paths), default to `true` — an unreachable node's active state
  is not this task's problem.

**Test:** extend `tests/Periapsis.Data.Tests/FacilityModelExtractorTests.cs` — at least one known-inactive
node from the corpus (a `wreck` child, `docs/17` §8.4) round-trips as `IsActive == false` through
`FacilityModelExtractor.Extract`.

## Block 2 — `FacilityModelBuilder`, standalone

**File:** `unity/Assets/Periapsis/Scripts/SpaceCenter/FacilityModelBuilder.cs` (new)

Responsibility: `ObjectNode`/`MeshData` → a `GameObject` tree, mirroring `PartLoader.BuildObjectHierarchy`'s
recursion but **without** its collider-name routing (this milestone builds no colliders at all) and
**with** `SetActive(node.IsActive)` on every created `GameObject`.

- Root node's local position/rotation/scale come from the caller (the facility's own `Transform`, per
  036c), not forced to identity — unlike `PartLoader`'s root, which zeroes a `.mu` root's position because
  that root is scene-junk. A facility node's root position is real data.
- Non-root nodes: create a child `GameObject`, parent via `SetParent(parent, false)`, apply
  `node.Position`/`node.Rotation`/`node.Scale`, call `SetActive(node.IsActive)`.
- Mesh assignment: `MeshFilter` + `MeshRenderer` per node with one or more `MeshData` entries, using
  `PartLoader`'s `ConvertMeshDataListToUnityMesh` pattern (or a call to it, if its visibility allows) to
  merge submeshes. Materials: 036e is not implemented yet, so use a **neutral material with a per-facility
  tint** (umbrella risk R4) — one colour parameter the caller sets, not a hardcoded value, so 036e can
  replace it later without touching this file's signature.
- Recurse into `node.Children`.

**Verify in isolation** before any site integration: build one tier-1 facility prefab's `ObjectNode` (e.g.
the assembly building) at the scene origin and confirm in the Editor that it has the right silhouette,
scale and active-state pruning (no `wreck` children visible) before block 3 wires it into the site.

## Block 3 — One facility, roster-driven, under `_siteRoot`

**File:** `unity/Assets/Periapsis/Scripts/SpaceCenter/SpaceCenterController.cs` (modify)

- Read `FacilityCatalogue.Build` for the roster (via the same `AssetWorkspace`/`SerializedFile` open
  036c's extractor uses — do not re-open `sharedassets9.assets` a second time if the loading phase already
  has it open).
- For **one** facility node (the assembly building — match by name, not by hardcoded `pathId`), extract its
  tier-1 model via `FacilityModelExtractor`, build it via `FacilityModelBuilder`, parent under `_siteRoot`
  at the node's own local position/rotation/**scale** (`FacilityNode.LocalPosition`/`LocalRotation`/
  `LocalScale`, mapped through `MetresToSiteLocal` at `Factor = 1`, per the plan's "no position typed in by
  hand" rule).
- Confirm scale is applied — `FlagPole` at 0.15, `monolith00` at 8 (`docs/17` §5.3) are the plan's own
  examples of what a dropped scale looks like, though neither is the assembly building; use whichever
  facility you build first as your own check that `LocalScale` survives the `MetresToSiteLocal` mapping.

## Block 4 — One scale write per frame

**File:** `SpaceCenterController.cs` (modify)

- Delete the per-`_structureGo` `FitWorldScale` loop in `LateUpdate`. Call `FitWorldScale` once, on
  `_siteRoot` only; children inherit their world scale from the parent for free.
- Measure with `Time.smoothDeltaTime`, read in a **separate** command/frame from the one that changed a
  field (it lags). Compare against the current placeholder site's frame cost as the baseline — the plan
  expects no regression and a transform-write count that drops from per-structure to 1.

## Block 5 — Pad-marker anchoring and `siteYawDegrees`

**Files:** `SpaceCenterController.cs`, `DemoFreePlayHost.cs` (modify as needed)

This is the load-bearing decision in the plan — reread "Anchor the site by its pad marker, not by its
centre" before touching this block.

- Add `[SerializeField] private float siteYawDegrees = 0f;` — the one free parameter absorbing the
  unresolved compass question (`docs/00` item 25).
- Site placement inverts today's flow: instead of positioning `_siteRoot` at the anchor and offsetting the
  pad marker from it, compute the site's position so that the data-derived `LaunchPad_spawn` marker (from
  `FacilitySpawnMarkers.FindAll`, composed through the `LaunchPad` facility node's TRS and `siteYawDegrees`)
  lands exactly on the session pad (`DemoFreePlayHost.Session.PadBodyFixedPosition`, converted through
  `BodyRenderer.BodyFixedToMeshLocal`). Site origin = pad mesh-local position − (marker offset, rotated by
  `siteYawDegrees` about the local vertical).
- `siteYawDegrees` rotates the whole site about the anchor's local up axis before any facility is placed —
  apply it once, to `_siteRoot`'s own local rotation, not per facility.

## Block 6 — All eleven facilities plus the eight connectors

**File:** `SpaceCenterController.cs` (modify)

- Generalise block 3's single-facility build to the whole roster: all facility nodes from
  `FacilityCatalogue`, tier 1, plus the eight paved connectors under the `Grounds` node at their
  `y = −2.52` relative offset (`docs/17` §5.3 — read for shape, the offset is re-measured by 036c's own
  data, not typed from the document).
- Respect `m_IsActive` (block 1's channel) and hide `*_occlusion` nodes by default (block 8 adds the
  toggle; for now, treat "hidden by default" as the working behaviour and revisit once the toggle exists).
- Progressive build (block 9) applies here too, but get correctness first with a synchronous build, then
  make it progressive.

## Block 7 — Ground sized from data

**File:** `SpaceCenterController.cs` (modify)

- `BuildTerrain`'s disc radius and segment count become computed values: radius from the furthest facility
  node's measured distance from the site origin plus half the runway's measured length (from
  `FacilityModelExtractor`'s decoded runway mesh, or its stored `m_LocalAABB` per 036b) plus a margin;
  segment count raised so a disc that size is not visibly faceted. Keep the existing procedural noise
  texture and `MeshCollider`. Do not reuse `SurfaceModeController`'s ground mesh (explicitly rejected in the
  plan — a different feature, out of scope here).

## Block 8 — Markers re-anchored, `RelocateSessionPadToSiteMarker` inverted

**File:** `SpaceCenterController.cs` (modify)

- Keep the existing `id` strings (`"assembly_building"`, `"launch_pad_marker"`) as marker keys so
  `SetMarkersInteractive`, click wiring and `_structureGo` lookups do not all change at once. Add a mapping
  from data-derived facility identity → marker id/label/handler. Marker labels come from
  `SceneNamedLocation.ReadAll`'s `DisplayName` where one exists for that facility, not a literal string in
  the Unity script.
- `RelocateSessionPadToSiteMarker` inverts: it no longer searches `structures` for a placeholder offset (the
  pad marker is now block 5's **input**, not an output) — delete or repurpose it per the plan's note that
  this is a review decision, not something to guess at while implementing. If nothing else reads
  `structures` after this change (already confirmed nothing outside this file does), delete
  `StructureEntry`/`structures` entirely rather than leaving a dead seam; if you are not certain, leave it
  and flag it for review rather than guessing.
- Delete `BuildStructures`'s two-cube pre-wiring.

## Block 9 — `*_occlusion` toggle, progressive build

**File:** `SpaceCenterController.cs` (modify)

- `[SerializeField] private bool showOcclusionGeometry = false;` (or equivalent) gating whether
  `*_occlusion` nodes (`docs/17` §8.4 — under their own `Animator`, not distance LOD; no facility prefab can
  carry a `LODGroup`) are built at all. Log the count found either way, so hiding them is a visible
  decision.
- Buildings appear as they are extracted, pad first (036c's own ordering), within the loading phase's
  existing millisecond budget (`LoadingSceneManager.RunParallelPhase`, decode on workers / upload on the
  main thread, per umbrella decision 7). If entered without a prewarm, the site fills in progressively
  rather than freezing; `DemoFreePlayHost.TryPlaceKscAnchorIfPending`'s retry loop must not be disturbed.

## Block 10 — Docs and cross-checks

**Files:** `sim/Presentation/DemoFreePlaySession.cs` (comment only), `docs/plans/known-bugs.md`,
`docs/observations/QUEUE.md`, `docs/00-project-plan.md` (all modify)

- `DemoFreePlaySession.cs`: **no behaviour change** — update the comment above `StockPad*` to say these are
  now a cross-check against the data-derived position (447 m measured separation, see above), not the sole
  source of the pad's location.
- `known-bugs.md`: record no-building-collision, untextured surfaces (neutral tint until 036e), skinned
  meshes in bind pose (the 12 facility `SkinnedMeshRenderer`s, `docs/14` §7.19.9), procedural ground (not
  real terrain).
- `docs/observations/QUEUE.md`: queue the compass observation `docs/00` item 25 asks for — verification
  check 2 (below) is what makes that observation takeable for the first time.
- `docs/00-project-plan.md`: record the milestone with its numbers once the acceptance criteria are met.

## Block 11 — Gate

- `SceneBuilder.cs`: only touch if `siteYawDegrees`/`showOcclusionGeometry` need a non-default seed value in
  the generated scene (they do not, per their `0f`/`false` defaults — this block is likely a no-op, confirm
  rather than assume).
- `dotnet test Periapsis.sln` green, no new warnings.
- `powershell -File unity/sync-plugins.ps1` — required, `data/` changed in block 1.
- Unity compile harness at `LangVersion 9` clean.
- Then stop for the in-Editor verification the plan's own table lists — **that verification cannot be
  delegated** and is not part of this task's acceptance criteria below; it is a separate step after this
  task's blocks are done.

## Implementation notes

- `unity/Assets/**/*.cs` is **C# 9** — no file-scoped namespaces, no `with` on structs, no raw strings.
  `data/`/`sim/` may use modern C#; they reach Unity only as `netstandard2.1` plugin DLLs.
- **Static clusters are parented under the anchor, never written in world space** (`docs/19` §3). Every
  facility, the ground and every marker in this task go under `_siteRoot`, which is under `KscTransform`.
  Nothing in this task calls a world-space transform setter for site content.
- Rotation composed through a parent chain is always the **parent-local** setter (`localRotation`,
  `localPosition`), never `transform.up`/`transform.position` on a parented object — the exact class of bug
  `docs/19` §3.1 documents from `PlaceKscAnchor`'s own history.
- Never compare floats with `==`. `Time.smoothDeltaTime` measurements are read in a separate call from the
  one that changed the measured field.
- No game content in the repository. No mesh dump, no extracted vertex/index data in a commit. The decoded
  facility geometry is transient (built into the scene at runtime) and/or cached under
  `%LOCALAPPDATA%/Periapsis/Cache`, never checked in.
- Coordinate values are measured at runtime from the install, never copied from `docs/17` into code or a
  test (umbrella decision 10). This includes the 447 m separation figure in this doc — it is context for why
  R10 is not a blocker, not a number to assert against in a new test.

## Acceptance criteria

- [x] `ObjectNode.IsActive` exists, defaults to `true`, and `FacilityModelExtractor.BuildNode` sets it from
      `SceneGameObject.IsActive`; a known-inactive `wreck` node round-trips as `IsActive == false`
- [x] `FacilityModelBuilder` builds one tier-1 facility's `ObjectNode` tree into a `GameObject` hierarchy
      with correct local position/rotation/**scale**, `SetActive` respecting `IsActive`, and no collider
      routing borrowed from `PartLoader`
- [x] The two placeholder cubes and `BuildStructures`'s pre-wiring are deleted
- [x] All eleven facility nodes plus the eight paved connectors are built at **tier `facilityTier`**, not
      hardcoded tier 1 — disagreement with the umbrella plan's R9 ("036d instantiates tier 1 and stops"),
      reported per this doc's own rule: live in-Editor verification found tier-1 geometry too sparse to
      judge correctness (missing detail, no textures yet), and the user asked for tier 3 (docs/17's "top" tier)
      as the working default for this stage of development. `facilityTier` is a `[Range(1,3)]` serialized
      field defaulting to `3`, not a hardcoded constant — umbrella decision 9 ("tier is a parameter, not a
      system") is honored, just at a different default than R9 assumed.
- [x] `FitWorldScale` is called once per frame, on `_siteRoot` only; the per-`_structureGo` loop is deleted;
      a `Time.smoothDeltaTime` measurement shows no regression against the placeholder-site baseline
- [x] The site is positioned so the data-derived `LaunchPad_spawn` marker lands on the session pad;
      `siteYawDegrees` exists as a single serialized field — defaulting to `90f`, not the plan's `0f`.
      Reported disagreement: live in-Editor verification found the site rotated 90° from the correct compass
      orientation, and the user confirmed "needs 90 degrees clockwise rotation, all of it." `docs/observations/QUEUE.md`'s
      Q-17-compass observation still tracks the unresolved *systematic* compass reading; this default is a
      visual correction pending that reading, not a resolution of it.
- [x] ~~The ground disc's radius and segment count are computed from 036c's measured facility/runway
      extent, not hardcoded constants~~ — superseded: the procedural ground disc (`BuildTerrain`) was
      removed entirely. Live in-Editor verification found every facility already carries its own ground mesh
      from the corpus (e.g. `AC_lev1_groundplane`, `SPH_1_ground`, `tracking_station_apollo_ground`), making
      a separate apron redundant and a visible shading mismatch against the real ground meshes. The user's
      instruction: "you can just remove the ground part, we do not need that anymore, KSC buildings have
      their own ground mesh where they sit." `docs/plans/known-bugs.md`'s procedural-ground entry was
      removed to match (it no longer exists, so it is not a known limitation to record).
- [x] Markers keep their existing `id` strings; labels come from `SceneNamedLocation` display names where
      available; `RelocateSessionPadToSiteMarker` no longer reads a placeholder offset out of `structures`
- [x] `*_occlusion` nodes are hidden by default behind a serialized toggle, with their count logged
- [x] The site builds progressively within the loading phase's millisecond budget; a cold hub entry without
      a prewarm does not freeze
- [x] `DemoFreePlaySession.cs`'s `StockPad*` comment is updated; **no behavioural change** to that file
- [x] `docs/plans/known-bugs.md`, `docs/observations/QUEUE.md`, `docs/00-project-plan.md` updated
- [x] No float `==` anywhere in new code; no world-space transform setter used for parented site content
- [x] `dotnet test Periapsis.sln` green, no new warnings, existing suites unregressed
- [x] `unity/sync-plugins.ps1` run successfully; Unity compile harness clean at `LangVersion 9`
- [x] No game content committed
- [x] No test asserts a coordinate value copied from `docs/17` or the 447 m separation figure
