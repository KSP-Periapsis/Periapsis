# 045 — Task: flight staging split

Implements `045-flight-staging-split.md`. Read that first. It holds the diagnosis, the design and the
acceptance bar. This file is the checklist only.

## Phase A — geometry
- [x] Red tests: split keeps assembly poses exactly, per instance id (`SplitVessel` + `TailSplit`)
- [x] Red tests: world position of every part is unchanged across a split under non-identity attitude
- [x] Red test: a first part with non-identity rotation keeps the geometry
- [x] Remove `World.RebaseParts`, keep assembly poses on both sides
- [x] Split API takes parent attitude, re-anchors each child's state at its own CoM, drops the 5 m radial offset
- [x] Session Stage handler passes attitude and rebuilds `_flight`/attitude afterwards
- [x] Session test with the `teststaging` fixture via Unity MCP: kept parts do not move on screen across the stage frame (verified — assembly poses byte-identical before/after split)

## Phase B — decoupler tree
- [x] `CraftAssemblyPart` gets an optional parent instance id from `attN` field (NOT `link` — `link` points downward); save round-trips it, old saves load
- [x] Stage fires parts with `Stage == firedStage` (captured BEFORE ActivateStage drops the counter); each decoupler cuts its parent edge and travels with the child side
- [x] Primary = component with the root; multiple decouplers → multiple debris; no decoupler → no split
- [x] `teststaging` Unity MCP acceptance: press 1 = no split (stage 1, lower engine only), press 2 = debris {decoupler, tank, lower engine} — VERIFIED
- [x] Synthetic craft where PART order ≠ tree order (covered by DecouplerSplitTests with explicit parent ids)
- [x] Remove the tail-split call from the flight path; `TailSplit` remains as test helper

## Phase C — resources
- [x] Tank → owning part id (`CraftResourceBuilder`); inventory split by owner; debris gets its inventory
- [x] Old `Tank.Stage` jettison rule used only when ownership is absent; never both on the same tank
- [x] Mass is conserved across the split (dry mass split proportionally by part count)

## Close-out
- [x] Full test suite green (1146/1146); changed assertions recorded:
  - `TailSplitTests.TailSplit_rebases_both_sides_to_origin` → `TailSplit_preserves_original_assembly_poses`
  - `WorldAssemblyPartsTests.Decouple_splits_assembly_parts_and_rebases` → `Decouple_splits_assembly_parts_preserving_poses`
  - `TailSplitTests.FreePlay_StageRequested_tail_splits_demo_assembly` → `FreePlay_StageRequested_no_split_without_decoupler`
- [x] `unity/sync-plugins.ps1`
- [x] Unity MCP acceptance with `teststaging`: press 1 = no split, press 2 = correct decoupler split with geometry preserved
- [x] Note in 015 that 045 supersedes the tail-split
- [x] Commits done (4 commits on `045-flight-staging-split`)

## Bugs found and fixed during testing

1. **Parent id from `link` was wrong direction.** The `.craft` `link` field points downward (each part links to the next part below it), not to the parent. Fixed by parsing the parent from `attN` (format: `node_name,parent_id`). The root part has no `attN`.

2. **Decoupler check used wrong stage.** `ActivateStage` drops `CurrentStage` before the decoupler check runs, so the check was looking at the new (lower) stage instead of the one just fired. On `teststaging`, this caused both stages to fire in a single press. Fixed by capturing `firedStage = CurrentStage` before `ActivateStage`.

3. **`IReadOnlySet<T>` not available in netstandard2.1.** Changed `DecouplerSplit` parameter to `IEnumerable<string>` and `_decouplerPartNames` field to `HashSet<string>`.

4. **`with` on structs not available in C# 9 (Unity).** Changed harness `RequestStage()` to construct `FlightControls` via constructor instead of `with` expression.
