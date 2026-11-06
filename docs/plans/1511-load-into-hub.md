# Plan 1511: a load enters the space centre, only a quicksave resumes the flight

**Branch:** `1511-load-into-hub`. Task doc: `1511-load-into-hub-task.md`.

## Problem

Loading a game that had an active rescue contract put the player in flight controlling the stranded rescue craft, a vessel they must not control. Owner rule, as the original game does: loading the running game from the load menu (the persistent save, and the autosaves) goes to the space centre; only a quicksave resumes the flight it was written in, with the vessel that was active then. An uncontrollable vessel is never chosen as the active one by any load.

## Diagnosis

- Every load goes through `Boot` (`resumeContent` / `FlightResume.Apply`): the start menu's Load and Continue, the pause menu's Load and F9 all send a `BootRequest` with a save point name. `Boot` entered the hub only when the save was written in the space centre or held no vessel the player can fly.
- `FlightResume.Apply` puts the first controllable vessel at the primary index. A rescued person (kind Eva) or a stranded crewed part passed `CanBePrimary` and `IsUncontrollableEntry` (debris and no-command-no-crew only), so a save listing it first (or holding nothing else) made it the active vessel.

## Fix

1. `LoadDestination.Decide(savePointName, savedInSpaceCentre, holdsNoFlyableVessel)` (pure, `sim/Presentation`): the persistent save and the autosaves (`GameFolder.AutosaveNames`), a save written in the space centre, or a resume with no flyable vessel enter the space centre; a quicksave and a save the player named resume the flight. `Boot` uses it in place of the old condition.
2. `DemoFreePlaySession.IsContractStranded(WorldVessel)`: the person or craft an accepted rescue or part-recovery contract strands, by the contract's person name, part-vessel name or part instance id. `FlightResume` excludes such a vessel from the primary candidates (with debris and no-command craft). A quicksave whose active vessel is gone, or that holds only such vessels, reports `HoldsNoVessel` and enters the space centre.
3. Harness `pause` follows the new rule (autosaves to the space centre, quicksave and named save to flight); `inbox` presses Resume after loading the persistent save.

## Decisions

- A save the player named with Save As resumes its flight like a quicksave (an explicit save of a moment, not the running game). Owner may say otherwise.
- A stranded vessel the player has since reached stays excluded as the primary after a load (rescue ownership is by proximity and is not stored); the player picks it from the space centre or the tracking station. Conservative on purpose.

## Acceptance

- Unit tests: persistent and autosaves to the space centre; quicksave and named save to flight; space-centre or no-vessel saves to the space centre; a rescue's stranded person listed first is never the active vessel; a save with only the person holds no flyable vessel.
- Harness `pause`: loading each save point kind from the load menu lands in the scene above.
- Quick tier green, 0 new warnings.
