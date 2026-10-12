# 183-facility-template-reuse.md — Space-centre buildings appear slowly after the first launch

**Status:** DONE (2026-10-12). Templates are cloned, not consumed: every build is warm and ~0.65 s.
**Branch:** `183-facility-template-reuse`
**Fixes:** known-bugs "Space-centre buildings appear slowly" and the single-use half of "Facility prewarm covers only
the default tier; templates are single-use" (entry reworded to the tier half).

## Goal

Every entry into the space centre or flight builds the site from the prewarmed templates, not only the first.

## Problem

`FacilityDataLoader.TakeStructureTemplate` removes the template it returns, and `SpaceCenterController` reparents it
under the site root. That assumed the site builds once per session. It does not: every scene load (each launch, each
return to the hub) destroys the site (`SpaceCenterController`, "Space Center site destroyed") and runs
`BuildStructures` again. The Editor log shows a full "BuildStructures done — 27 objects" per launch. From the second
build on, every template has been consumed, so each node takes the cold `PrepareFacility` path that parses
`sharedassets9` on demand, throttled to `StructureBuildMillisecondsPerFrame` per frame. That is the "buildings
stream in slowly again" symptom. Nothing logs how many nodes were warm or how long the build took, so the symptom
has only ever been seen by eye.

## Measured on `main` (M1, live, LoadingScene played)

| Launch | Warm / cold nodes | Build | Templates stored after |
|---|---|---|---|
| after loading | — | — | 15 |
| 1 (runway) | 13 / 6 | 1,577 ms, 21 frames | 0 |
| 2 (runway) | 0 / 19 | **6,225 ms**, 36 frames | 0 |

Six nodes are cold even on the first build: their tier or pieces are not prewarmed (the second known-bugs entry).

## Solution

1. **Measure (M1).** `BuildStructures` counts warm (template) and cold nodes and times the build from start to
   done (wall-clock ms and frames). It adds them to its done log line and keeps the last result for a new harness
   call `PeriapsisHarness.DescribeSiteBuild()`. Record `main`'s numbers over three consecutive launches.
2. **Reuse (M2).** Templates stay in the store. Taking one returns a fresh `Instantiate` copy of the stored inert root,
   activated and placed by the existing attach code, and the stored original is never parented into a scene. The
   store's originals must survive scene loads (they already do today until taken) and stay inactive and hidden.
   `HasStructureTemplate` is unchanged. Rename `TakeStructureTemplate` to say it clones (e.g.
   `InstantiateStructureTemplate`) so no caller assumes consumption.
3. Copies are full GameObject trees, but meshes and materials are shared assets, so a copy is cheap next to a cold
   parse. Tint and marker wiring happen at attach and apply to the copy as before.

The non-default-tier half of the second entry (only tier 3 is prewarmed) is unchanged. It stays in known-bugs,
reworded.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `unity/Assets/Periapsis/Scripts/SpaceCenter/FacilityDataLoader.cs` | Modify | Clone instead of consume |
| `unity/Assets/Periapsis/Scripts/SpaceCenter/SpaceCenterController.cs` | Modify | Warm/cold counts, build timing, call the clone API |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | `DescribeSiteBuild()` |
| `docs/TESTING.md` | Modify | Harness row |
| `docs/plans/known-bugs.md` | Modify | Remove / reword |

## Verification (live, MCP)

| Check | Expected |
|---|---|
| `DescribeSiteBuild` after launches 1, 2, 3 on `main` | launch 1 warm ≈ all; launches 2–3 cold ≈ all (confirms the diagnosis) |
| Same after the fix | warm = all nodes every launch; build time of launches 2–3 ≈ launch 1 |
| Screenshot after launch 3 | the site looks the same as after launch 1 (no missing or doubled buildings) |
| Template store after 3 launches | same count as after loading (nothing consumed or leaked into scenes) |

Caveat: an Editor play session that skips the LoadingScene has no templates at all. Run the checks from the menu
(LoadingScene played), or note that the session was cold.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| A stored original gets parented into a scene and destroyed with it | Medium | Only clones leave the store. The check re-counts the store |
| The original was active when stored, so a clone starts active before placement | Low | Instantiate under an inactive state or set active after placement, as the attach does today |

## Outcome (live, LoadingScene played, three launches)

| Launch | Warm / cold | Build | Templates stored |
|---|---|---|---|
| 1 runway | 19 / 0 (was 13 / 6) | 631 ms (was 1,577) | 15 |
| 2 runway | 19 / 0 (was 0 / 19) | 665 ms (was 6,225) | 15 |
| 3 pad | 19 / 0 | 678 ms | 15 |

The first build was also partly cold before. Several nodes share one prefab (the filler ground pieces), and the
first node to use a template consumed it. After launch 3 there is one `KSC_Site` root, the pad screenshot shows the
full site, and the craft rests on the pad (contacts 3/3). Not checked: a hub entry with a non-default facility tier
(still cold, by design of the prewarm).
