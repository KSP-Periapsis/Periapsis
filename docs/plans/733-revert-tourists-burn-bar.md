# 733 - A revert keeps the tourists and starts the new flight with no burn

**Fixes:** known-bugs entries "Career: reverting a flight with tourists aboard loses the tourists" and "Flight: after reverting during a node burn, the burn bar right of the navball starts partly filled on the next launch" (both deleted from the list).

## Problem

1. Reverting a flight that carried the tourists of an accepted tour left the contract in the book but took the tourists out of the roster, so the tour could no longer be flown.
2. Reverting during a manoeuvre-node burn left the next flight's navball burn arc partly filled.

## Causes

1. Tourists enter the live roster when the tour is accepted (plan 426); the game's `persistent.sfs` is only written later. A launch seats from the persistent roster (`UseGameRosterForLaunch`, `LaunchCrew.ChooseRoster`), so a tour accepted after the last save gave a launch roster with no tourists. `RecordLaunch` keeps that roster as `RosterBefore`, and a revert puts it back, while the contract book comes from the launch mark and still holds the tour. (Plan 640 fixed the editor's crew list with a live roster; the launch had no equivalent.) A sim test with the tourists already in the persistent roster passes, which is how the cause was narrowed.
2. The live `ManoeuvrePlan` and the burn tracker (`_burnExecution`, `_burnPaused`, accumulated and original delta-v, pinned post-burn orbit) belong to the session, not to the vessel record. `TrySpawnCraftOnSurface` replaced the vessel but kept them, so the old nodes and a running or paused burn showed on the new craft.

## Change

- `sim/Presentation/DemoFreePlaySession.Crew.cs`: `UseGameRosterForLaunch` adds the live roster's tourists that the chosen roster lacks, before the roster is applied.
- `sim/Presentation/DemoFreePlaySession.CraftSwitches.cs`: `ResetControlSwitchesForNewLaunch` (called by every surface spawn) also calls `ResetManoeuvreForNewLaunch`: empties the plan and ends the burn tracker.

## Tests

`Revert733Tests` (sim): revert to launch and to the building keep the tourists; a launch from a persistent roster without them still has them and the revert record keeps them; a new launch has no node, no burn and no burn arc. The two new-behaviour tests fail without the sim change.
