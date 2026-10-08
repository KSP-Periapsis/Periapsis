# 079-clamp-model-head-placement.md — The launch clamp's head and arm load in the wrong place

**Status:** DONE (2026-10-08). Shipped: the loader reads the docs/02 tag-8/tag-2 sizes and the version-0 renderer
layout, so 702/702 object trees match rule P and v0 objects bind their own materials. The clamp renders
assembled with a see-through truss hung from its own column. Deferred to known-bugs: released clamp fixtures
are misplaced (+5.41 m and mirrored in X, from 078's release path), the HDM decoupler's plate and material, the
skinned hose's materials, and the placeholder craft after repeated relaunches.

## Goal

The launch clamp model renders assembled. The red head sits on top of the truss, and the arm reaches
horizontally from the head to the craft with its pad against the hull. This matches the owner's visual reference
(078 review). The fix lives in the model loader. It changes the object tree of 9 other stock models as well, and
each of those changes is checked against an independent oracle below.

## Problem

### Symptom (078 review, 2026-10-08)

- The tower (`obj_ground`, `obj_girdercap`, `obj_girder`) is unfolded at runtime by `LaunchClampPresenter` and
  stands correctly.
- The head/arm group (`base`, `clamp`, `hose`, …) sits on the far side of the hull from the truss, about
  0.7 m above the part origin, with the arm pointing up.
- `base`'s stored local pose is (0, 0, −1.116), 270° about X.

### Root cause [C] — the loader still uses two chunk sizes that docs/02 retracted

The hypothesis in the proposal (a quaternion or handedness conversion) is **refuted**. `PartLoader` copies the
`.mu` transform floats into Unity unchanged, and `base`'s floats are read correctly (unit quaternion, unit
scale). What is wrong is the **parent** of every object after `base`.

`data/Model/MuMeshExtractor.cs` reads two chunks with sizes that `docs/02` corrected in place:

| Chunk | Loader reads | docs/02 says | Section |
|---|---|---|---|
| Tag 8 renderer, `N == 0` materials | 16 bytes (`Skip(6)` tail) | 12 bytes (2-byte tail) | §8.8.1 |
| Tag 2 animation trailer after the default clip name | 5 bytes (`Skip(5)`) | 1 byte | §8.10 |

Each over-read swallows the next 4-byte chunk tag. Byte totals are unchanged, which is why nothing failed.
When the swallowed word is **tag 0**, the loader's "naked header" fallback (`LooksLikeObjectHeader`) recovers the
child, and the tree is still right. When it is **tag 1**, the object close marker (§8.9.1), the current object
is never closed. Every later sibling is then attached as its child and inherits its pose.

In `launchClamp1/model.mu` the version-0 renderers are all `N == 0`. `base`'s close marker is swallowed, so
`clamp`, `hose`, `hosebonebase`, `hosebonemid`, `obj_ground` and `obj_girdercap` all become children of `base`.
They inherit its 90° turn and its −1.116 m offset. The same happens once more inside the tower.

| | Loader today | Rule P (`muprobe ptree`, docs/02 §8.9.1) |
|---|---|---|
| `base` | parent of 6 objects | **leaf** |
| `clamp`, `hose`, `hosebonebase`, `hosebonemid`, `obj_ground`, `obj_girdercap` | under `base` | **siblings of `base`, under `launchclamp`** |
| `obj_girdercap` | under `obj_ground` | sibling of `obj_ground` |
| `obj_girdercap_mesh` | under `obj_girder` | sibling of `obj_girder` |

### Corpus measurements (2026-10-08, all 702 `.mu` files)

Measured with a scratch comparison of the loader's tree against `muprobe ptree` (rule P) for every file. Both
corrections were applied as a temporary local edit and then reverted.

| Measure | Loader today | Both corrections |
|---|---|---|
| Object tree identical to rule P | 691 / 702 | **702 / 702** |
| Naked-header fallback used | 157 times in 146 files | **0 in 0 files** |
| Files where any object's composed pose changes | — | 9 / 702 |

The 157 matches docs/02's own count exactly: 149 come from the tag-2 trailer and 8 from tag-8 `N == 0`.

Which correction fixes which file:

- **Tag 8 `N == 0` (5 files):** `launchClamp1`, `ladderRadial`, `ladderTelescopic`, `advancedSasModuleLarge`,
  `decouplerRadialHDM`.
- **Tag-2 trailer (6 files):** `TerrierV2`, `LqdEnginePoodle_v2`, `Puff_v2`, `Spider`, `solidBoosterBACC`,
  `rcsBlock105`.
- **No change in composed pose:** BACC and RV-105. They are re-parented under identity parents.

### Independent oracles agree with the corrected tree

1. **The clamp's own release clip.** Its owner is `launchClamp1/launchclamp`. Its transform curves target
   `clamp` and `hosebonemid` as **direct children** of that owner. Under today's tree they sit at
   `base/clamp`; under the corrected tree at `clamp`. (078's "drives `base/clamp`" was the wrong tree
   speaking.)
2. **Thrust axes (docs/18 §10.6 oracle: composed +Z = bottom-node direction (0, −1, 0)).** On the Poodle, the
   centre `thrustTransform` goes from +Z = (0, 0, 1) to (0, −1, 0). On the Puff, it goes from (0, −0.17, 0.98)
   to (0, −0.98, −0.17): down with a 10° cant. Every other thrust transform in the affected files is already
   (0, −1, 0) and stays so. That makes 3 of 3 changed thrust transforms land on the bottom-node axis.
3. **Stock craft (`Ships/`).** These give the direction `node_attach` points relative to the parent, measured
   from the node's position. For the clamp it points **outward** in **23 of 23** unambiguous placements (33 in
   all). For radial decouplers and struts it points inward (27/29, 13/13, 8/8, 70/103). Only the corrected
   tree puts the clamp's body on the outward side of its node: the arm pad is at the node (0, 1.354, 0.807),
   and the head and tower are at z ≈ −1.0. So the editor's centroid rule (plan 057) will now place new clamps
   the way stock craft do.

### The corrected clamp, in the part frame

- **Head:** `base` at (0, 1.348, −1.116).
- **Arm:** `clamp` runs horizontally along +Z from z ≈ −0.69 to the pad at z ≈ 0.88, at y ≈ 1.47. The pad meets
  the hull at the node.
- **Tower column** at (x 0, z −0.95):
  - cap `obj_girdercap_mesh` spans y 0.66–1.25, under the head;
  - the truss `obj_girder` hangs 2.54 m from its origin at y 0.66;
  - the anchor box `obj_ground_mesh` spans y −3.75 to −1.59.

All of this is vertical. This is the owner's reference.

### Two things 078 concluded from the wrong tree

- **"Editor attach rule correct, mesh on +Z".** The "+Z" was the tower lying sideways in the wrong tree. After
  the fix the mesh centroid is on −Z, and the centroid rule flips the clamp. The stock-craft oracle above says
  the flipped placement is the right one.
- **Presenter head point H = `node_attach`.** The node is the arm pad at the hull, 1.76 m from the tower
  column. Today the truss is hung from the hull. After the fix it must hang from its own column.

**Why this matters:** clamps are on every stock launcher. Two more defects are fixed by the same lines:
the Poodle's and the Puff's exhaust are parented to a sideways thrust transform, and the telescopic ladder has
22 of 27 objects displaced by up to 7.8 m.

## Solution

### A. Loader (data)

- **`MuMeshExtractor`:** tag-8 `N == 0` tail is 2 bytes; tag-2 trailer is 1 byte. These are the docs/02
  §8.8.1 and §8.10 values. Keep the naked-header fallback, as docs/02 recommends: "keep it as a diagnostic".
- **Count fallback uses:** expose the count per extract in whatever form fits the API (e.g. a diagnostic
  property on `ModelExtract`). It is the acceptance oracle: zero on the whole corpus.
- **`MuReader` and `MuTextureTable`:** apply the same two corrections. They are validators, and the change is
  byte-neutral there. All three readers then agree with docs/02. The existing corpus byte-exact figures must
  not move.
- **Tests:**
  - **Synthetic:**
    - an `N == 0` renderer followed by tag 1 and a tag-0 sibling: the sibling attaches to the parent;
    - the same after a tag-2 chunk.
    - Bytes are built from docs/02, not from the reader.
  - **Corpus-backed** (early return without an install):
    - fallback count 0 in all files;
    - `launchClamp1` structure: `base` a leaf; `launchclamp`'s children are `base, clamp, hose, hosebonebase,
      hosebonemid, obj_ground, obj_girdercap`;
    - every transform curve of its clip resolves as a direct child path of the clip owner;
    - the Poodle and Puff thrust-transform +Z against the bottom node (the docs/18 oracle).

### B. Clamp presenter (unity)

- **Truss top:** the head point becomes the truss's **own origin** (`trf_towerStretch_name`, `obj_girder`),
  where it stands in the model, under the head. It is no longer `node_attach`.
- **Truss pose:** the presenter keeps the truss origin where the model puts it, turns the truss about that
  origin so its local Y is radial up, and scales it so the mesh reaches the ground (length / 2.54 m, minimum
  as today).
- **Ground probe:** starts above the truss origin, so ground G lies on the tower column.
- **Anchor:** rule unchanged (upright, box top at G + protrusion). Since G is now on the column, the anchor
  lands under the truss.
- **Code removal:** `AttachNodeLocal` and the `nodeLocal` argument go, unless the renderer uses them for
  anything else.
- **Harness:** `HeadWorld` / `DescribeClamps` report the truss top. Keep the property names so the harness
  output stays comparable.
- **Release clip:** no code change expected. The clip already targets transforms by leaf name. With the right
  parents the arm now swings in the right frame. Verify live.

### C. Docs

- **`docs/21` §3.6:** roles go from `[H]` to `[P]`, with the part-frame geometry above. Correct the "depth 3,
  under `base`" rows in place: they were the loader's tree. Say why the earlier reading failed.
- **`docs/02` §8.8.1 / §8.10:** one line each, noting that the project's loader carried the retracted sizes
  until plan 079, and the measured consequence (11 files, 157 fallbacks). The format text itself is already
  right.
- **`docs/plans/known-bugs.md`:** close the clamp entry with the cause.
- **`docs/00-project-plan.md`:** record the result with denominators.

### Decisions (owner, 2026-10-08)

1. **Old saves are not supported. No migration.** The game is in development. Craft placed under the old tree
   show the clamp inside the hull after the fix, and that is accepted. Their stored rotation came from the
   centroid rule on the wrong tree. Known ones: `unity/clamp-test.craft`, and the `test` game's
   `Editor/autosave-VAB.craft`, `Editor/launch.craft` and `persistent.sfs`. Stock craft are unaffected and
   become correct.
2. **`MuReader` and `MuTextureTable` get the same corrections in this change.** It is byte-neutral, keeps the
   three readers in step, and the existing corpus tests cover it.
3. **Before/after images for every changed model, the owner picks where data cannot.**
   - **`decouplerRadialHDM` is answered:** `anchor` and `base` are siblings, the corrected reading
     (`docs/observations/OBS-2026-10-08-radial-decoupler-hierarchy.md`, `[P]`).
   - **Provenance:** that answer came from the owner's decompiled reconstruction, under a one-off waiver
     modelled on plan 066. Only measured values entered the record.
   - **Result:** keep the corrected behaviour for this file; no per-file exception. Its before/after images are
     still captured, as a check against the observation.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Model/MuMeshExtractor.cs` | Modify | Tag-8 `N==0` tail 2 bytes; tag-2 trailer 1 byte; fallback-use count |
| `data/Model/ModelExtract.cs` | Modify | Carry the fallback-use count (diagnostic) |
| `data/Model/MuReader.cs` | Modify | Same two sizes (byte-neutral) |
| `data/Model/MuTextureTable.cs` | Modify | Same tag-8 size (byte-neutral) |
| `tests/Periapsis.Data.Tests/MuMeshExtractorTests.cs` | Modify | Synthetic close-marker tests; corpus fallback = 0; clamp tree; thrust-axis oracle |
| `unity/Assets/Periapsis/Scripts/LaunchClampPresenter.cs` | Modify | Hang the truss from its own origin; probe from there |
| `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` | Modify | Drop the `node_attach` head argument at the presenter call site |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | Readouts follow the new head point; before/after part captures if missing |
| `docs/21-part-animation.md` | Modify | §3.6 roles and geometry, correction in place |
| `docs/02-mu-model-container.md` | Modify | One-line implementation notes at §8.8.1 and §8.10 |
| `docs/plans/known-bugs.md`, `docs/00-project-plan.md` | Modify | Close the entry; record the result |

## Implementation Order

1. Loader corrections plus the fallback count. Then run the data tests, including the corpus tests.
2. New tests (synthetic, then corpus). The corpus figures must reproduce 702/702 rule-P trees by proxy: zero
   fallbacks and the clamp structure.
3. `dotnet test Periapsis.sln`, then `unity/sync-plugins.ps1`.
4. Presenter change and call-site cleanup. Compile-check Unity scripts.
5. Live verification (below), including before/after captures of the 9 changed models.
6. Docs. Stop before commit.

## Verification

**Unit / corpus**

| Check | Expected |
|---|---|
| Naked-header fallbacks, all `.mu` files | 0 of 702 files (today 157 in 146) |
| `launchClamp1` tree | `base` leaf; 7 children under `launchclamp` |
| Clamp clip paths resolve as direct children of the owner | 2 of 2 |
| Poodle centre + Puff thrust-transform composed +Z | (0,−1,0) and (0,−0.985,−0.174) |
| Existing `MuReader` byte-exact / `MuAnimationCorpusTests` | unchanged |

**Live (harness + MCP captures)**

- **Clamp, stock craft.** Load a stock craft with clamps (e.g. `Kerbal X`) on the pad. Every clamp has its head
  on top of a vertical truss and its arm pad against the hull. This is the oracle independent of our editor.
- **Clamp, new placement.** Place a clamp in the editor on a tank. It lands like the stock craft (node pointing
  outward). Launch it.
- **Two mounting heights** (078 carry-over): truss reaches the ground and the anchor sits under it at both.
- **Release** (078 carry-over): staging plays the arm swing away from the hull. Fixtures stay standing and are
  absent from the target list and the vessel switcher.
- **Other changed models:** before/after captures of Poodle, Terrier, Spider, Puff, `ladderTelescopic`
  (stowed and deployed), `ladderRadial`, `advancedSasModuleLarge` and `decouplerRadialHDM`. Check that the
  Poodle and Puff exhaust leaves through the nozzle. Send the HDM pair to the owner (decision 3).
- **Regression:** a clampless pad launch and a decoupler stage behave as before. Deployables (panels, gear,
  antennas) still deploy; their files' trees are unchanged.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Editor centroid rule is marginal for the corrected clamp (centre ≈ (0, −0.8, −0.2), dot ≈ +0.27) | Medium | Verify placement live. If it flips wrong, make the rule node-relative (centre − node position), measured on all surface parts first. Not in scope unless needed |
| Old saved craft show clamps inside the hull | Low | Accepted (decision 1): old saves are not supported |
| HDM decoupler's `base` turns 90° | Low | Observation OBS-2026-10-08 says the turned pose is right (`[P]`, reconstruction source) |
| Something relied on the wrong tree (leaf-name lookups hide parent errors) | Low | Only 9 files change pose; each is in the live list |
| `hose` is a skinned mesh (tag 9) whose bones were re-parented too | Low | Look at it in the capture; skinning is not in scope |

## Future Enhancements

1. Make the editor's surface-attach side rule node-relative, or derive it from data, rather than from the mesh
   centroid sign.
2. Retire the naked-header fallback once a release has run with the count at zero.
3. Re-run docs/21 §3.4's path census on the corrected tree, if it was taken with the data loader.

## Outcome (2026-10-08)

Implementation was delegated in two parallel blocks (data and Unity). Each reported figure below was re-run
by the reviewer.

**Data**

| Check | Result |
|---|---|
| Naked-header fallback recoveries, whole corpus | **0 in 0 of 702 files** (157 in 146 before) |
| `launchClamp1` tree | `base` a leaf; 7 children under `launchclamp`; `obj_girdercap` → `obj_girder`, `obj_girdercap_mesh` |
| Clamp clip targets as direct children of the owner | 2 of 2 (`clamp`, `hosebonemid`) |
| Poodle `thrustTransform` composed +Z | (0, −1, 0) × 3; the centre one was (0, 0, 1) |
| Puff `thrustTransform` composed +Z | (0, −0.985, −0.174); was (0, −0.17, 0.98) |
| Tests | Data 688/688 (+7 in `MuObjectTreeTests`), Sim 1593/1593; existing `MuReader` / `MuTextureTable` figures unchanged |

The tag-2 trailer was also wrong in `MuTextureTable.TrySkipAnimation`. It is corrected there too, which is
byte-neutral.

**Before/after captures.** `unity/Temp/captures/079/sheets/<part>.png`: front, side and iso in the model's
own frame, with the before set taken on the old plugin DLLs.

- **Visibly fixed:**
  - `launchClamp1`: assembled tower, head and arm;
  - Terrier and Poodle: shrouds upright around the bell, where before they lay sideways;
  - Spider: mount block faces sideways for radial mounting;
  - `telescopicLadder` and `ladder1`: coherent ladders.
- **Unchanged on screen:** `asasmodule1-2` (only a collider moved), Puff (only the thrust and FX transforms
  moved), `solidBooster1-1` and `RCSBlock_v2` (re-parented under identity parents).
- **`radialDecoupler1-2`:** identical before and after. It draws magenta without its plate either way, a
  separate issue now in known-bugs. The observation's Reading B is what the loader now builds; the plate itself
  is not extracted.

**Live, harness + MCP**

- **Stock `Kerbal X` on the pad.** All 3 clamps unfolded. Truss tops are 4.44 m above the pad (stretch ×1.747).
  Head sits on the truss. The arm pad is at part-frame (0, 1.348, 0.876), 7 cm from `node_attach`. The arm
  points horizontally at the hull (·inward 0.997, ·up −0.08). Captures `079-kerbalx-side.png`,
  `079-head-side.png`.
- **Two heights.** Kerbal X with its clamps raised 3 m (scratch copy): truss tops 5.47 m above the pad, stretch
  ×2.154, anchors on the pad (`079-clampsup3-side.png`). `ComSat Lx` and `clamp-test.craft` both stand at
  4.4 m.
  - **Why the same height:** the pad spawn puts the lowest point on the deck, and with the corrected tree the
    clamp's anchor box is that point. So a craft whose clamps reach lower than its engines stands on its clamps
    with the engines clear of the pad.
- **Editor placement.** The flip test now gives dot +0.931 (harness average) and +0.30 (the editor's bounds
  centre). Both mean "+normal, node out", which matches stock craft. It was −0.902 before. Checked numerically
  from the template, not by placing a clamp by hand.
- **Release.** Three `GroundFixture` vessels. The clip runs 1.53 s. The arm pad goes from (0, 1.348, 0.876) to
  (0, 0.006, 0.169): about 56° down and 0.7 m back from the hull.
- **Fixtures hidden.** `SwitchTo` on each fixture is refused, 3/3 ("a released clamp cannot be controlled").
  Target cycling skips fixtures in `DemoFreePlaySession.CycleTarget`, covered by `LaunchClamp078Tests`; it was
  not clicked through in the UI.

**Found in review and deferred to `known-bugs.md`**

1. **Released fixtures are drawn 5.41 m higher than the clamps stood, and mirrored across the craft's X axis.**
   Measured at zero throttle, so there was no craft motion: shifts of −2x exactly. This is in the 078
   split/fixture placement path. A fixture unfold was tried in the presenter and backed out: it needs the
   placement fixed first, and its ground probe must ignore every vessel.
2. **`radialDecoupler1-2` draws magenta and without its plate** (§8.9 residual).
3. **After several in-flight relaunches in one play session,** later craft come up as placeholder cubes.
   A fresh play mode is fine.

**Owner review (2026-10-08): "truss not having transparent parts".** The lattice drew opaque. Cause: every
renderer in the 6 version-0 files is `uint32 count, count x uint32 index`, which the newer layout misreads as
`N == 0` with the index skipped as padding. Every object then fell back to material 0, so the truss drew with
the opaque `launchclamp` material instead of its own cutout `truss` (shader index 8, cutoff 0.44).

- **Fix:** `MuMeshExtractor.TryReadRenderer` reads the version-0 layout (`02` §8.8.1, new correction, `[P]`).
- **Corpus:** 35 of 35 version-0 renderers have count 1, and 34 of 35 have an index inside their table. The
  exception is the HDM decoupler, whose table is empty (§8.9).
- **Tests:** `Version0_renderer_is_a_count_then_indices_and_binds_its_material`,
  `LaunchClamp_truss_binds_the_cutout_truss_material` and
  `Every_version0_render_mesh_binds_one_material_inside_its_table` added.
  `OldFormatMaterialCorpusTests.Renderer_material_indices_are_in_range...` now names the HDM as its one
  allowed out-of-range index.
- **Suite:** Data 691/691, Sim 1593/1593.
- **Live:** the truss meshes bind `truss`/TransparentCutout and the lattice is see-through
  (`079-truss-cutout-side.png`). `telescopicLadder`'s bay now draws with its own `Bay` material.
- **Left over:** the clamp's `hose` is a skinned mesh (tag 9, no tag-8 renderer), so it still receives the whole
  material array (known-bugs).

**Harness runs.** Launches went into the `test` game.
