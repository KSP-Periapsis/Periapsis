# 1529 — Failures plan 1525 called pre-existing: the patch-oracle tests and the catalogue harness on the modded copy

**Status:** done (one cause left open, see known-bugs). **Owner:** pre-approved by the orchestrator (2026-11-07).

## Problem

Plan 1525 reported two failures it judged old:

1. `PatchOracle669Tests`: 2 of 4 fail with `PERIAPSIS_KSP_INSTALL` and `PERIAPSIS_MOD_CORPUS=<KSP-modtest>`.
2. `-harness editor-catalogue -install <KSP-modtest>`: 8 failures, 7 modded parts' pictures "empty or one colour" and the search check.

## Causes

1. **The oracle is a snapshot, the corpus moved.** `GameData/ModuleManager.ConfigCache` was written 2026-10-26 from a copy holding
   `B9PartSwitch`, `CommunityResourcePack`, `FuelTanksPlus`, `Mk2Expansion` and the stock folders. On 2026-11-04 twenty-one more mod
   folders were installed (B9_Aerospace, DMagic, Near Future, ReStock, ...). The test built our database from the whole of `GameData`, so
   every file of a later mod read as "ours 1, cache 0" (503 count mismatches) and the part counts (630 / 706) were off. Not caused by plan 1522 or
   1525: the cache never held those folders. Fix (test only, the corpus is untouched): `Load()` builds the database with a `ModSet` of the
   top folders the cache's `parentUrl` entries name (the stock folders are always in). All four tests pass.
2. **Search check (ours, the check):** the harness expected `PartCatalogueQuery.Filter(..., p => p.Name, "tank")` but the panel searches the *display
   name*, and a mod's part need not say "tank" in its internal name (252 tiles against 250 expected; both agree with the editor's `DisplayName`).
   Fixed in the check.
3. **Seven "flat" pictures:** four are false positives of the check, not of the renderer: a near-black solar panel and a grey fuel rod show a few shades
   in 16 steps a channel (the check's old counting), and the thin `wbiSampleArm` covers 0.8 % of its tile (the old floor was 3 %). The check counts 64
   steps a channel and a 0.5 % floor now, and its failure text carries the numbers (opaque samples, colours, brightest channel, mean alpha). Pictures of
   `nfs-panel-deploying-*` (3) and `wbiSampleArm` pass; viewed first, they are drawn.
   The other three (the Near Future nuclear fuel containers) are truly black (brightest channel 0.000 over 1711 to 2608 opaque samples): not explained, entered
   in known-bugs with what was ruled out.

## Outcome

- `PatchOracle669Tests`: 4 of 4 pass on the modded corpus (before: 2 failed, 503 count mismatches).
- `editor-catalogue` on the modded copy: 8 failures to 3 (the black containers), the search check agrees (252 of 252).
