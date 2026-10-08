# 079 — Task: correct the loader's tag-8 / tag-2 sizes and hang the clamp truss from its own column

Read `docs/plans/079-clamp-model-head-placement.md` for the full diagnosis and measurements. This document
says what to produce. It contains no code. Follow `AGENTS.md`: feature branch `079-clamp-model-head-placement`
(already checked out), no commit, C# 9 under `unity/Assets/`.

## Read first

- `docs/02-mu-model-container.md`:
  - §8.8.1, tag 8 renderer. The `N == 0` variant is 12 bytes, a 2-byte tail.
  - §8.10, tag 2. The trailer is 1 byte.
  - §8.9 point 2 and §8.9.1, tag 1 closes an object. The naked-header fallback is a diagnostic only.
- `data/Model/MuMeshExtractor.cs`:
  - `TryReadRenderer`. The `N == 0` branch skips 6; it must skip 2.
  - `TryReadAnimationData`. The trailer `Skip(5)` must be 1.
  - `TryReadObjectNode` and the file-level loop in `Extract`. These hold the two `LooksLikeObjectHeader`
    fallback branches.
- `data/Model/MuReader.cs`:
  - the tag-8 `N == 0` branch, around the "6 constant bytes" comment;
  - the tag-2 trailer, which reads a `uint32` and a byte.
- `data/Model/MuTextureTable.cs`: the tag-8 `N == 0` branch.
- `data/Model/ModelExtract.cs`, the `ModelExtract` DTO.
- `tests/Periapsis.Data.Tests/MuMeshExtractorTests.cs`, `KspCorpus.cs`, `MuAnimationCorpusTests.cs` (the
  corpus-test pattern: early return when `KspCorpus.InstallRoot == null`).
- `unity/Assets/Periapsis/Scripts/LaunchClampPresenter.cs` (whole file), and
  `PartVesselRenderer.cs` around line 606, where the presenter is attached.
- `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs`: `DescribeClamps`, `CaptureClampSide`, `CapturePart`,
  `LaunchClampTest`.
- `docs/21-part-animation.md` §3.6; `docs/23-axes-and-handedness.md` §1.2a (up is radial, never world Y).

## Block 1 — Loader sizes (data)

**`MuMeshExtractor.cs`**
- Tag-8 renderer with `N == 0`: consume a 2-byte tail, not 6. Update the comment to cite §8.8.1.
- Tag-2 animation trailer after the default clip name: consume 1 byte, not 5. Update the comment to cite
  §8.10.
- Count how many times either `LooksLikeObjectHeader` fallback branch fires during one extract. Surface it on
  the returned `ModelExtract` as a read-only diagnostic. A name like `RecoveredObjectHeaders` is fine; say in
  its XML doc that a non-zero value means a chunk upstream was mis-sized (docs/02 §8.9 point 2). Keep the
  fallback itself.

**`MuReader.cs` and `MuTextureTable.cs`**
- Same two corrections where they occur: tag-8 `N == 0` tail 2 bytes; tag-2 trailer 1 byte, with no `uint32`.
  Comments cite the sections.
- These are byte-neutral. If any existing `MuReader` corpus figure changes, stop and report it; do not adjust
  the expected value.

## Block 2 — Tests (data)

In `tests/Periapsis.Data.Tests/MuMeshExtractorTests.cs`, or a new `MuObjectTreeTests.cs` beside it.

**Synthetic tests (no install).** Build the bytes from docs/02's layout, not by calling the reader's own
helpers to write them. Two cases:
- Root with child A and sibling B. A carries a mesh and an `N == 0` renderer, then tag 1 (closes A), then tag 0
  and object B. Assert B is a child of the root, not of A, and the fallback count is 0.
- The same with a tag-2 animation chunk (one clip, one curve, one key, default clip name, 1-byte trailer) as
  A's last chunk before tag 1.

**Corpus tests (early return without an install).**
- **Fallback count:** every `.mu` under `GameData` extracts; the sum of fallback counts is **0**. Report the
  file count in the output (expect 702). If a file is non-zero, list it in the failure message.
- **`Squad/Parts/Utility/launchClamp1/model.mu` tree:**
  - root `launchClamp1` has the single child `launchclamp`;
  - `launchclamp`'s children are, in order, `base, clamp, hose, hosebonebase, hosebonemid, obj_ground,
    obj_girdercap`;
  - `base` has no children;
  - `obj_girdercap`'s children are `obj_girder, obj_girdercap_mesh`;
  - every transform-curve target path of the clip `launchclamp` names a direct child of the animation's owner
    `launchClamp1/launchclamp`.
- **Thrust-axis oracle (docs/18 §10.6):**
  - in `Squad/Parts/Engine/liquidEnginePoodle_v2/LqdEnginePoodle_v2.mu`, every `thrustTransform`'s composed +Z
    is (0, −1, 0) within 1e-3;
  - in `Squad/Parts/Engine/OMSEngine/Puff_v2.mu`, it is (0, −0.985, −0.174) within 1e-3.
  - Compose rotations down the tree yourself in the test (parent × local), from the model root.
  - The Puff value is the corrected tree's composition, measured 2026-10-08. Its oracle is "down with a small
    cant, not sideways". If the test's composition differs only in the cant sign, report it rather than
    editing the expected value.

## Block 3 — Clamp presenter (unity)

`LaunchClampPresenter.cs`. Read `docs/23` §1.2a first: up is radial from the body centre.

**Head point**
- The head point H becomes the truss's own origin: the `trf_towerStretch_name` transform (`obj_girder`) at its
  model position. It is no longer the part's `node_attach`.
- The presenter must never move the truss origin. Each frame it reads H from the truss's current world
  position. Rotation about the origin and scaling do not move it.

**Unfold, per frame, while attached** (as today)
- Probe for ground G from above H, along radial down, ignoring the vessel's own colliders.
- Turn the truss about its origin so its local Y is radial up.
- Scale its local Y to `max(ClampMinTowerScale, |H − G| / TowerMeshLengthMetres)`. Do **not** set its
  position.
- The anchor rule is unchanged: upright, box top at G + protrusion.

**API**
- Remove the `nodeLocal` parameter of `Attach` and the `AttachNodeLocal` helper if nothing else uses them.
  Update the call site in `PartVesselRenderer.cs`.
- Keep `HeadWorld`, `GroundWorld` and `TrussScale` for the harness.
- Update the class XML doc: the unfold rule, and the role notes as `[P]` with the plan's part-frame geometry.

**Unchanged**
- The release clip path. Do not "fix" the arm pose by hand. The corrected tree is the fix.

## Block 4 — Harness and live verification (unity)

Use Unity MCP and `PeriapsisHarness` (`docs/TESTING.md`). Do not hand measurement back to the owner. Run
`unity/sync-plugins.ps1` after Blocks 1–2 and before entering play mode.

**Captures**
- Add a harness method if one is missing, or reuse `CapturePart`, to write before/after images of each changed
  model to `unity/Temp/captures/079-*.png`. Find the part names that use each model through the part
  catalogue; do not guess them. The models are:
  - `Utility/launchClamp1/model.mu`;
  - `Engine/liquidEngineLV-909_v2/TerrierV2.mu`, `Engine/liquidEnginePoodle_v2/LqdEnginePoodle_v2.mu`,
    `Engine/liquidEngineLV-1_v2/Assets/Spider.mu`, `Engine/OMSEngine/Puff_v2.mu`;
  - `Utility/ladderTelescopic/model.mu`, stowed and deployed;
  - `Utility/ladderRadial/model.mu`;
  - `Command/advancedSasModuleLarge/model.mu`;
  - `Utility/decouplerRadialHDM/model.mu`.
- Take the "before" set from `main`'s plugin DLLs before applying Block 1, or by stashing. Never write
  captures into `unity/Assets/`.

**Clamps**
- Launch a stock craft with clamps (`Kerbal X` via `LaunchStock`). Report `DescribeClamps`.
- Capture each clamp side-on. Expected: head on top of the truss, arm horizontal to the hull, pad at the hull,
  anchor under the truss.
- In the VAB, place one clamp on a tank. Check its node points outward like the stock craft. Report the
  centroid dot `DescribeAttachNodes` prints for the clamp.
- Repeat `LaunchClampTest` at two mounting heights. Then release: the arm swings away from the hull, and the
  fixture count matches.
- Check the target list and vessel switcher do not show fixtures (`DescribeUi`, or the tool's describe
  method).

**Regression**
- A clampless pad launch (`Launch` with a plain craft).
- One decoupler stage.
- One deploy of a solar panel and of landing gear.

## Block 5 — Docs

**`docs/21-part-animation.md` §3.6**
- Replace the depth/parent column with the corrected tree.
- Raise the roles to `[P]` with the part-frame geometry from the plan.
- Add a correction note: the earlier rows came from a loader that mis-sized tag 8 `N == 0`, and why that was
  invisible.

**`docs/02-mu-model-container.md`**
- One sentence at the end of §8.8.1 and of §8.10: the project's loader carried the retracted size until plan
  079, the effect (11 files' trees, 157 fallback recoveries), and the result after (0 of 702).

**`docs/plans/known-bugs.md`**
- Move the clamp entry to resolved, with the cause.

**`docs/00-project-plan.md`**
- Record the result: 702/702 rule-P trees by proxy, 0 fallbacks, the 9 changed models and the live results.

**Plan**
- Add an `## Outcome` section to the plan with measured numbers.

## Acceptance criteria

- [x] `MuMeshExtractor` uses the docs/02 sizes. `MuReader` and `MuTextureTable` match, and their existing
      corpus figures are unchanged.
- [x] The fallback-recovery count is exposed and is **0 across all 702 files**. The test states the
      denominator.
- [x] The clamp tree test passes, including clip paths as direct children of the owner.
- [x] The Poodle and Puff thrust-axis tests pass.
- [x] Both synthetic close-marker tests pass.
- [x] `dotnet test Periapsis.sln` is green; `unity/sync-plugins.ps1` has been run.
- [x] Unity scripts compile (C# 9).
- [x] Live, on a stock clamp craft: head on top of a vertical truss, arm pad at the hull. Captures exist.
- [x] Live, at two heights: the truss reaches the ground and the anchor sits under it.
- [ ] Live: the release swings the arm away. Fixtures are hidden from the target list and vessel switcher.
      *Partly:* the swing and the switcher (3/3 refused) were checked live. The target list is covered by
      `LaunchClamp078Tests` only, not clicked in the UI. Fixtures are misplaced (known-bugs).
- [ ] A clamp placed in our editor matches the stock orientation (node outward).
      *Checked numerically only:* the editor's centroid test gives +0.30 ("node out"); no clamp was placed by
      hand.
- [ ] Before/after captures exist for all 9 changed models. The Poodle and Puff exhaust leaves through the
      nozzle. The HDM "after" image shows the plate parallel to the rods
      (`OBS-2026-10-08-radial-decoupler-hierarchy.md`).
      *Partly:* captures exist for all 11 models with a changed tree. The exhaust was not checked live; only the
      thrust-transform axes (unit tests). The HDM plate is missing in both images (known-bugs).
- [x] Docs updated as in Block 5.
- [x] Nothing committed.

## Notes

- **Do not change** `PartLoader`'s transform copying, quaternion handling or `RotationOverrides`. The proposal's
  handedness hypothesis is refuted (see the plan).
- **Saved test craft.** Old saves are not supported (owner, plan decision 1). If old craft show clamps inside
  the hull, that is expected. Do not add migration code. Test with stock craft and freshly placed clamps.
- **Report numbers with denominators.** Verify every claimed check by running it. The reviewer will re-run
  them.
