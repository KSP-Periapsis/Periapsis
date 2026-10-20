# 456-stage-press-perf.md - the first stage press of a large craft: the JIT it still waited for, and the per-part work every press repeats (shared `sim/` and the Godot head)

**Status:** DONE (2026-10-21). Shared `sim/` and the Godot head (the Unity head is frozen, ADR-017). Branch `456-stage-press-perf`.
**Fixes:** the first-stage-press sentence of the "Large craft: what is left after plan 401" entry of `known-bugs.md` (the entry is rewritten to what is still open).

## Problem

Plan 401 left the first stage press of the 600-part benchmark craft at 60 to 75 ms of our own work ("ten to fifteen things of 2 to 10 ms, none of them the one to take"). Measured again on origin/main (laptop, Low, 1280x720, `CPU Test 600`, `PERIAPSIS_LAUNCH_STAGE_EVERY=2`, shared with other agents' runs): the first press 153 and 203 ms wall, the later ones 60 to 114. The first press compiled **100 methods on the main thread (24 ms)** although `JitWarmup` had run, and every press, first or later, spent the same per-part work again.

## Diagnosis

- **What the JIT warm-up missed.** `PERIAPSIS_JIT_LOG=1` (new, `Scripts/JitTrace.cs`) lists every method the main thread compiled after the warm-up, with its frame, in the harness JSON (`jitMethods`) and the distinct declaring types in `jit-types.txt`. The 100 methods of the first press were all generic instantiations and engine bindings the call-token scan cannot see: the enumerator a `foreach` over a `List<struct>` makes, the explicit interface implementations behind an `IReadOnlyDictionary`/`IEnumerable` call, a LINQ iterator's overrides, `ArraySortHelper<(int, double)>`, `AudioStreamPlayer3D` and its setters.
- **Two things that did not work.** (1) Preparing every closed generic type the scan meets: 9,300 types, 205,000 methods, a minute of compiling in the background and a slower first minute of play (148 to 215 frames over 50 ms, against 7). Dropped. (2) `RuntimeHelpers.PrepareMethod` on the methods of such a type: it leaves some of a collection's small methods uncompiled (`Count`, the indexer, `Contains`, the explicit interface implementations; the compile counter did not move for them, and the main thread compiled them at the press); calling them compiles them.
- **What every press repeated** (profile of the press frame, `PERIAPSIS_FRAME_PROF=1`): `tg.group-engines` and `tg.build-thruster` 7 and 8 ms (an engine part's modules were parsed from the part's config on every call, and a staging asks for the engines of every stage, 142 engines in all, plus the propellant-mix key formatted as text for each); `rb.take` 10 to 12 ms (the shrouds and variant objects of every part the staging kept were searched for again, each search asking the engine for a node's children once to count them and once per child, and every struts' link laid again); `vessel-layout` 14 to 19 ms (of which the rest of the stash, 4 ms, walked 600 children across the engine boundary to learn there was nothing to move).

## Change

Shared `sim/` (results unchanged to every digit):
- `EngineModes.ListModes` is read once per part definition (`ConditionalWeakTable`), `DemoEngineModule.TryFindOnPart` likewise, and the feed-group key of an engine's propellant mix once per parsed spec (`ActiveEngines`). The parse of an engine part's config happened for every activated engine on every call of `BuildThrusterGroups`, `BuildThruster` and `ThrustAxisBody`.

Godot head:
- `JitWarmup` pass 3: the types listed in `Data/jit-warm-types.txt` (an embedded resource, 180 types, remade from `jit-types.txt` runs; its header says how) are prepared whole and, for the runtime's own generic types, every method is called once on an empty instance (`InvokeAll`, exceptions ignored) because `PrepareMethod` leaves some uncompiled. A name that no longer resolves is skipped. The warm-up takes 22 to 24 s in the background (was 18 to 19).
- `GodotClipTree.Find`: the same depth-first walk with one ask for the children per node.
- `PartVisibility.ApplyIfChanged` (a part the staging keeps shows what it showed: same variant, same occupancy under its bottom node, remembered per model node) and `LinkedMeshNodes.Apply` (the same link as last laid is not laid again) on the take path.
- `VesselNodes.TryTakePart`: a part of the vessel's own outgoing layout is still under its root until the frame settles the stash, so the parent is not asked for; `StashOutgoing`: when the root holds exactly the part holders (and the plume container exactly the nozzle tubes) nothing is walked.
- `JitTrace` (above) and new profiler scopes `rb.take.*`, `vl.*` (the layout change's carry, stash, adopt and rebuild).

## Outcome

Laptop (Ryzen AI 7 PRO 360, Radeon 880M), Low, 1280x720, `CPU Test 600 v23_5` (not committed), `-harness launch -site pad`, stage every 2 s, `PERIAPSIS_ASYNC_ANALYSIS=1`, `PERIAPSIS_FRAME_PROF=1`; baseline `origin/main` (d06e448e), branch alternately; the machine was shared with other agents (a quiet minute and a busy one differ by 20 to 40 %), so read the ratios, not the digits. Baseline runs b1, b2; branch runs a1 (the JIT list and the engine-spec caches only), a4 and a5 (everything below, run a4 in a quieter minute, a5 in a busier one, b2 was the busy one for the baseline):

| | baseline | branch |
|---|---|---|
| first stage press, wall | 153 (b1), 203 (b2) ms | 101 (a1), 74 (a4), 111 (a5) ms |
| main-thread JIT in the first press | 100 methods, 24 ms | 9 to 10 methods, about 3 ms |
| the next presses, wall | 114, 98, 60, 68, 74 (b1) | 84, 91, 78, 52, 68 (a1); 69, 54, 56 (a4); 75, 60, 72, 71, 69 (a5) |
| `rb.take` in a press | 10 to 12 ms | 2 to 4 ms |
| `vessel-layout` in a press | 14 to 19 ms | 5 to 8 ms |
| `pose-nodes` in a press | 25 to 36 ms | 13 to 17 ms |
| `tg.group-engines` / `tg.build-thruster`, 30 s run total | 907 and 1,284 / 683 and 1,031 ms | 134 to 189 / 104 to 143 ms |
| allocated, 30 s run | 3.22 and 3.31 GB | 2.44 to 2.49 GB |
| wall frame mean | 34.3, 48.8 ms | 32.0, 27.6, 35.5 ms |
| frames over 50 ms of our own work after the warm-up | 5, 12 | 5, 2, 3 |

Physics did not change: `CPU Test 600` launch altitude 2587.3252 m, vertical speed 114.7269 m/s, stage 1, 35 parts (all runs, baseline included); Kerbal X `launch` altitude 3896.5029 m, vertical speed 265.0219 m/s, stage 6, 70 parts, UT 11730.7031 s (the figures of plans 391 and 401). Harness: `staging` (361 frames compared, 0 mismatches; with `PERIAPSIS_ASYNC_ANALYSIS=1` the Δv text of a card lags the session by a frame and 3 of 361 differ, which is the worker thread, not this plan), `variants` (13 objects checked), `linked` (6 of 6 within tolerance), `chute` (0 visibility mismatches).

## Not done

- **First-use costs the JIT list does not reach.** The first press is still 10 to 35 ms over the later ones: the first `DragOcclusion.Compute`, the first world split and the first sound start touch code and data that were never executed (5 ms each) beyond the 9 to 10 methods the list leaves (the `System.SZArrayHelper` generic methods, which a name cannot resolve, and `TryCast` of the ground probes). A throwaway run of the pure functions on a worker thread at load would touch them; not tried.
- The press itself is still O(parts) in the layout, the drag occlusion, the live-mass refresh and the world split (4 to 9 ms each at 560 parts).

## Tests

`EngineSpecCache456Tests` (Sim, 4): the modes of a part are read once and equal a fresh read, two parts keep their own engines, a part without an engine module says so every time, the demo engine is found once and the same each time. The engine-mode, thruster-group and staging classes pass (27 tests). Full `dotnet test` with `PERIAPSIS_KSP_INSTALL` set: Data 1,394 of 1,394, Sim 4,412 of 4,412 (28 minutes under the load of the Godot runs).
