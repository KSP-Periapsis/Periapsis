# 1549: a person steps out holding the ladder again; a record-less revert leaves no wreck behind

**Fixes:** plan 1547's owner-visible consequence (ladder start); the known-bugs entry "`-harness report`, step `revert`" (plan 1541's sweep).

## 1. Ladder start (owner, 2026-11-07: "should start on the ladder")

Plan 1547 made a person who steps out with a known camera aligned with the camera and not on the hatch ladder. The owner reversed that choice: stepping out starts holding the ladder, as in the original; the alignment with the camera comes on letting go (plan 1547 measured 0.2 deg).

Change: `EvaCameraBeforeLadder` defaults to false (the flag stays, for a script that wants the aligned plain exit). The `eva` harness no longer sets it per script. The `rescue` script treats the exit and the 1.5 s sample as informational while the person is held, and checks the alignment after letting go.

Measured (`-harness eva -site pad -eva-script rescue`, stranded cabin): exit held=True (150.2 / 56.4 deg off the camera, the rungs' pose), 1.5 s later still held, after letting go 0.215 / 0.237 deg.

## 2. Revert to pad leaves a second vessel (known-bugs, plan 1541)

Diagnosis: not a wrong check. `-harness report` crashes the craft 3 km from the pad, then Revert to pad. That run has no launch record (started from the command line), so `RevertToLaunchNow` goes straight to `LaunchFromHub` -> `TrySpawnCraftOnSurface`. Since plan 792 a launch never removes other vessels; it replaces only a controlled craft resting on the launch point. The flown craft, away from the point, was kept: the new craft stood beside a wreck of the old one (the session held 2 vessels). With a record, `RestoreLaunchClock` -> `PutBackLaunchOthers` removes the flown craft and its debris first, so a player's revert with a record was fine; the record-less path (an old save, a command-line run) was not. It passed in plan 497's sweep because the launch rule then replaced everything.

Fix: `DemoFreePlaySession.DiscardFlownCraftForRevert()` (the same `PutBackLaunchOthers`, which without a snapshot keeps the vessels that are neither the flown craft nor debris) is called by the record-less branch of `RevertToLaunchNow` before the spawn.

## Outcome

- `-harness report`: `revert` ok (`vessels=1`), after the fix; 2 before.
- Test `LaunchKeepsOtherVesselsTests.A_revert_without_a_record_leaves_no_wreck_of_the_flown_craft_behind`; `EvaLadderSituation520Tests` asserts the new default.
- Removed from known-bugs: the `-harness report` `revert` bullet.
