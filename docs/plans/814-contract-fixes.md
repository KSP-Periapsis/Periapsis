# 814 - Contract fixes: quickload, stranded vessels, waypoint terrain

**Fixes:** the known-bugs entries "Quickload loses a contract completed after the quicksave", "Tracking station lets the player fly a rescue contract's craft" and "Contract flight waypoints can lie inside the terrain" (all deleted from `known-bugs.md`).

## Problem and cause

1. `career.json` (funds, science, reputation, contracts) and `messages.cfg` are per game, not per save point. A quickload rebuilt the flight but read the live files, which already held the completion, its pay and its message.
2. A rescue or part-recovery contract's person or craft was an ordinary vessel: Fly, switching and Recover all worked on it.
3. A survey waypoint's low/high threshold was drawn from the body alone, so over an airless body's mountains "below 1,400 m" could lie inside the ground.

## Change

1. `GameFolder.WriteSavePoint` copies both files beside the save point (`<name>.career.snap`, `<name>.messages.snap`); `RestoreSavePointCareer` puts them back, and `Boot` calls it before the stores read them when a quicksave or named save is loaded (not the persistent save point). Older save points have no copy and leave the files alone. `DeleteSavePoint` removes the copies.
2. `DemoFreePlaySession.IsUnownedStranded`: the stranded vessel of an active rescue is refused (`SwitchRefusal`, so Fly, `[`/`]` and the Vessels tool; `TrackingStationRules.Recover` through `VesselListEntry.Stranded`) unless it is the controlled vessel or a vessel of the player's (craft or person, not stranded, not debris) is within `StrandedOwnedWithinMetres` (300 m, owner 2026-11-01; was 2,500 m [H]) on the same body. Terminate is unchanged.
3. `ContractWorldInfo.TerrainHeightAt` (the session samples the elevation model); `ContractGenerator.ClearOfTerrain` raises a Low or High waypoint's threshold to the ground height plus `SurveyTerrainMarginMetres` (1,000 m [H]), rounded up to 100 m.

## Outcome

Sim tests: `SavePointCareerSnapshotTests` (contract active and funds 100,000 restored after completion and 150,000; messages back to one), `RescueTracking750Tests` (refused with the reason, Recover refused, Terminate kept, accepted once a vessel is near), `ContractsSession609Tests` (a stranded part is recovered only once near), `Contracts426Tests` (ClearOfTerrain by numbers; every airborne waypoint over a 12,000 m rugged moon clears the ground by the margin, denominator printed on failure). Quick tier 4,997 passed; contract/rescue/tracking/vessel install-backed filter 587 passed. The harness check `MissionControlCheck.Rescue` now expects Fly refused (not run).
