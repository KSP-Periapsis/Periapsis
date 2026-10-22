# Plan 512: install-backed corpus test failures

## Problem

A full `dotnet test` run with `PERIAPSIS_KSP_INSTALL` set failed four install-backed tests that pin exact census
numbers of the reference install. None is a code regression: the install changed under them.

| Test | Pinned | Now | Cause |
|---|---|---|---|
| `FlagCatalogue350Tests.Install_ListsTheSquadFlags_AndResolvesEveryUrlItsCraftsName` | 198 crafts name a flag | 207 | `*.craft` is enumerated across the whole install, including the owner's `saves/` folders, which grew |
| `ActionGroups375Tests.Corpus_flag_strings_round_trip_and_assigned_nodes_are_counted` | 220 crafts | 230 | same |
| `StoredParts446Tests.Install_crafts_and_saves_round_trip_node_for_node` | 92 files with an inventory container | 115 | the `.sfs` files are all in `saves/` and the owner plays |
| `DragCubeSetTests.ParseFile_real_PartDatabase_parses_every_cube_line` | 787 cube lines, 497 urls | 793 lines, 510 urls | the game rewrites `PartDatabase.cfg` when its installed parts change (file dated 2026-10-18) |

The round-trip, parse and zero-rejection assertions in all four still pass; only the exact denominators moved.

## Change

Exact counts that depend on files the owner or the game rewrites become floors (`>=` the first measured value), with
the reason in a comment. Zero-failure assertions stay exact. No product code changed.

## Outcome

Full run before the change: Data 1401 passed, 3 failed of 1404; Sim 4726 passed, 1 failed of 4727. No other failures.
After: see the branch's final run (targeted re-run of the four tests; full suite not repeated, per the once-per-task rule).
