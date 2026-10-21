# 468-stage-press-perf-2.md - the stage press of a large craft costs what changes: the built parts stay, the part list's per-part reads are made once (shared `sim/` and the Godot head)

**Status:** DONE (2026-10-21). Shared `sim/`, `data/` and the Godot head (the Unity head is frozen, ADR-017). Branch `465-stage-press-2` (numbered 465 when started; another plan took that number first).
**Fixes:** the "still O(parts)" sentences of the stage press in the "Large craft: what is left after plan 401" entry of `known-bugs.md` (the entry is rewritten to what is still open).

## Problem

Plan 456 left a stage press of the 600-part benchmark craft at 60 to 110 ms of wall time, with every press repeating work in proportion to the parts the craft *has*, not the parts that *left*: the vessel layout (stash everything, take back 560 parts one by one), the drag occlusion (every part's config read again), the world split, the live-mass refresh. The first press cost 10 to 35 ms more than the later ones.

## Diagnosis

Measured with a new per-press table (`PERIAPSIS_FRAME_PROF=1` adds `profilePresses` to the harness JSON: one line for every frame that fired a stage, the press scopes in a fixed order), `origin/main` against the branch, alternately, same machine and minute (shared with other agents' runs). Baseline, presses 2 to 5 of the 30 s launch (560, 520, 470, 400 parts):

- **Vessel layout 9.6, 9.1, 7.7, 7.1 ms.** `StashOutgoing` moved the whole craft into a stash and `Rebuild` took 560 parts back one by one (`rb.take` 3.8 to 4.6 ms, `vl.stash` 2 ms), although the parts that stay are the parts that were there.
- **Drag occlusion 11.9, 12.4, 9.5, 4.2 ms** (`do.labels`, `do.reductions` and `do.offsets` the most): per part it read the part's attachment nodes (parsed from the config for every contact, twice, `ToList` each), its centre-of-pressure and centre-of-lift keys (split and parsed), its modules (compound link, servo start), a cargo bay's module, and it joined the two instance ids of every contact into a string for the dictionary key.
- **The brake wheels' rebuild, 3.7 ms of the ground-contact step** (`gc.probes` in the first two presses): the vessel's action-assignment map is a new object after a split, so `WheelBrakeParts` asked `ActionCatalogue.For` of every part, which parsed the part's modules every time.
- **The HUD's stage rows** (`ss.fuel-fractions`, 1 to 8 ms): the feed set of every stage is found again when the tank list changes, and each of the 16 stages built the tank-owner map again.
- **The world split (1 to 1.4 ms, 2.3 to 4.3 ms the first time)** and **the live-mass refresh (0.04 to 0.13 ms)**: measured with new `ds.*` scopes (`ds.inventory` 0.2, `ds.partitions` 0.17, `ds.primary-vessel` 0.16, `ds.states` 0.16, `ds.graph` 0.13 ms of the split, all O(parts) with string-hash constants of 20 to 40 ns); not the cost, left.

## Change

Godot head:
- `VesselNodes.TryShrinkInPlace`: when the new layout is the old one with parts taken away (the primary vessel after a staging: the root's part of the tree stays), the kept parts stay under the root with their state; the 14 per-part lists, the last-written transforms and their valid set are reordered to the new part order (one map from instance id to old index); only the parts that left go to a handover stash (`Items["#shrunk<n>"]`: a key no layout equals, so no vessel adopts a part of a craft as the whole craft), which the vessels that now draw them take from by id as before. A kept part gets its shroud or linked-mesh call only when its snapshot differs from the one the nodes were settled for (`_layoutParts`). More parts, a new name or variant, a person or a flag, or nodes settled for another vessel's snapshot take the old path. A debris piece's take of its own parts is still one reparent per part (28 us each).
- `jit-warm-types.txt`: the contact dictionary's enumerator (its key is now a `long`), `List<Transform3D>`.

Shared `sim/` and `data/` (results unchanged to every digit):
- `PartDefinition.GetAttachmentNodes` is read once per definition and variant binding (the shared list is never edited; `WithVariant` starts the copy's own).
- `DragOcclusion` reads a definition's facts once (`DefinitionFacts`: stack nodes, first direction of each node key, centre-of-pressure and centre-of-lift offsets, compound link, servo start); the contacts are keyed by the two list indices; `CargoBayAero` reads a definition's bay data once.
- `ActionCatalogue.For`, `PartStagingEligibility`'s module flags (`IsEngine`, `IsDecouplerOrClamp`, `IsParachute`, `IsCompoundPart`, `HasStageAction`: one scan of the modules instead of one per question) and `StageIconClassifier.Classify` are read once per definition.
- `ActiveEngines.TanksByOwner` is built once per tank list (the array of an inventory is never edited; the HUD's 16 stage rows, the step and the analysis asked for it again).
- Profiler: `ds.*` (the world split), `sh.*` and `gc.*` (the surface hold and the ground-contact step), `do.*` (the occlusion), `vl.shrink`, and `FrameProfiler.Presses`.

## Outcome

Laptop (Ryzen AI 7 PRO 360, Radeon 880M), Low, 1280x720, `CPU Test 600 v23_5` (not committed), `-harness launch -site pad`, stage every 2 s, `PERIAPSIS_ASYNC_ANALYSIS=1`, `PERIAPSIS_FRAME_PROF=1`. Baseline: a worktree of `origin/main` (f7ffdb5d) with only the profiler files copied in (runs b1, b2, b3); branch: runs a4, a5, a6. The machine was shared with two other agents' Godot runs and their load changed from run to run by 30 to 40 % (the unchanged `aero.sample` of the 30 s run: 4.3, 5.9 and 7.2 s), so read the medians of the three runs and the ratios, not the digits. b3 and a6 ran at the same time (wall 121.6 and 75.9 ms for the first press). Medians of three, per press, in ms (presses at 560, 520, 470, 400 and 330 parts):

| press (frame) | 1 (302) | 2 (422) | 3 (541) | 4 (661) | 5 (781) |
|---|---|---|---|---|---|
| vessel layout, baseline / branch | 10.1 / 3.7 | 9.1 / 3.9 | 8.1 / 4.9 | 7.1 / 3.5 | 4.1 / 2.5 |
| of it the primary's `vl.shrink` (branch) | 2.4 to 2.6 | 1.5 to 1.8 | 1.2 to 1.5 | 0.9 to 1.2 | 1.1 to 1.8 |
| drag occlusion, baseline / branch | 15.8 / 3.2 | 9.7 / 1.8 | 3.8 / 1.5 | 4.2 / 1.2 | 2.9 / 1.1 |
| surface hold with the ground-contact step, baseline / branch | 14.2 / 5.4 | 6.4 / 1.0 | 0.2 / 0.1 | 0.1 / 0.1 | 0.1 / 0.1 |
| node poses (`pose-nodes`), baseline / branch | 24.6 / 13.7 | 23.9 / 17.6 | 21.9 / 19.6 | 19.5 / 19.8 | 13.0 / 15.8 |
| session step, baseline / branch | 57.4 / 36.1 | 40.4 / 22.8 | 26.5 / 24.1 | 23.4 / 16.8 | 15.6 / 16.2 |
| wall time of the frame, baseline / branch | 121.6 / 77.1 | 102.4 / 69.8 | 71.0 / 69.0 | 68.1 / 70.2 | 56.4 / 67.5 |

What the table says: the three things the plan went after fell by 3 to 10 times (the primary's layout 7 to 10 ms to 1 to 2.6; the drag occlusion 4 to 16 ms to 1 to 3; the brake wheels' rebuild, 3.7 ms of the ground-contact step, to 0.2 to 0.9), and what is left of the layout in the later presses is the debris pieces' own take of their parts (`rb.take`, one reparent per part, 28 us each: proportional to the parts that left). The node-pose and wall columns of the later presses do not show it: the other vessels' update (`others-update`, 6 to 12 ms with the pieces the earlier presses left: the same 0.8 of the primary's own `vn.pose-part` in every run) and the debris physics (`pw.nearby`, 3 to 9 ms) grew with the load of the run and are what a press of this craft costs from the third press on. Not in the table: the first press over the second (a quiet run, a5: 77 and 44 ms; a loaded one, a4: 90 and 70) is still 7 to 20 ms, see below.

Over the whole 30 s run (b3 against a6, same minute, the branch run on the slower machine: its unchanged `aero.sample` was 23 % higher): `pw.drag-occlusion` 102 to 27.5 ms, the HUD's stage stack (`hud.stage-stack`, rebuilt every frame of a burn: the per-definition module flags and icon kinds) 1,563 to 895 ms, `tg.tanks-by-owner` 149 to 95 ms. The brake wheels' rebuild (`gc.probes`) of the first two presses went from 3.7 and 3.8 ms to 0.9 and 0.2. The main-thread JIT of the first press is still 11 methods and 3.1 to 4.9 ms in every run (the list of plan 456; the contact dictionary's enumerator was one more until it was added to the list). A memo of each section's tanks for the 16 stage rows of the HUD (`ActiveEngines.BuildThrusterGroups`) was built and showed nothing beyond the noise (`tg.feed-tanks` +20 % with the load of the run): removed.

Physics did not change: `CPU Test 600` launch altitude 2587.3252 m, vertical speed 114.7269 m/s, stage 1, 35 parts (all 11 runs of both builds); Kerbal X `launch` (`-craft Ships/VAB/Kerbal X.craft`) altitude 3896.5029 m, vertical speed 265.0219 m/s, stage 6, 70 parts, UT 11730.7031 s, the figures of plans 391, 401 and 456.

## Not done

- **The drag occlusion, the world split and the live-mass refresh stay O(parts)** (1 to 3 ms, 0.4 to 1.4 ms and 0.04 to 0.13 ms at 560 parts): an incremental drag occlusion (the old result minus the parts that left, only the contacts of the parts next to the cut measured again) and a split that finds the detached branch by walking down from the cut part were designed and not built. An exactly equal result needs the old order of the parts kept: a face's reductions are summed in the order of the contacts (insertion order of the contact dictionary, by part index), and the split writes the kept parts in breadth-first order from the root, which is the craft file's order only after the first press; a result made from the last one by removing entries also enumerates in another order than a fresh one. With the per-part config reads gone each of them is a few microseconds a part of dictionary work, and the first press falls back to the full computation in any case.
- **First-use costs.** The first press is still 10 to 20 ms over the later ones: the first ground-contact solve after the clamps let go (3.5 ms, `gc.solve`), the first positional engine sounds (6 ms; a silent positional player played at load was tried and changed nothing: removed), 11 methods the JIT list does not reach (3 to 4 ms, `System.SZArrayHelper` generics and the ground probes' `TryCast`), the first split and shrink (1 to 2 ms each).
- **What a press leaves behind costs every later frame**: `pw.nearby` (debris physics, 3 to 9 ms) and `others-update` (the debris vessels' nodes posed every frame, 6 to 13 ms with 8 pieces of 400 parts): not looked at.

## Tests

`DragOcclusionFacts468Tests` (Sim, 4, corpus-guarded): the offsets and compound parts of Kerbal X and Aeris 4A are what the definition says, a second run and a run on freshly read definitions give the same labels, reductions, bays and fairings. `PartVariantNodes380Tests` (Data): the nodes of a definition are read once and a variant-bound copy has its own. The drag, occlusion, staging, stage stack, action group, thruster group, feed, fuel, tank, cargo bay and fairing classes pass (388 tests in the last filter run); harness `staging` (361 frames compared, 0 mismatches, the shrink path taken twice), `variants` (13 objects), `linked` (6 of 6), `chute` (0 mismatches). Full `dotnet test Periapsis.sln` with `PERIAPSIS_KSP_INSTALL` set: Data 1,396 of 1,396, Sim 4,534 of 4,534 (3 and 15 minutes).
