# 569 - "Collect All" on the experiment storage unit only, no crew needed

**Status:** done. **Owner decision:** 2026-10-23, correcting plan 568.

## Problem

Plan 568 offered "Collect All" on every container part. The original gives it to the experiment storage unit; a pod keeps it disabled for now (an idea
noted elsewhere). It must also work on an uncrewed craft.

## Decision

- The container module's own `showStatus = True` decides: of the install's 16 containers only the experiment storage unit states it (no part name is
  hard-coded). `ScienceContainerModule.ShowStatus` reads it; `AddScienceActions` and `CollectAllRefusal` check it.
- No crew requirement: the action is offered when the craft is the controlled one (`ScienceActor.Inside`), which never looked at crew. Probe cores and pods
  state no `showStatus`, so neither lists the action.

## Change

- `data/Science/ScienceStorageModules.cs`: `ShowStatus` (defaulted last parameter).
- `DemoFreePlaySession.ScienceRun.cs`: the two checks.
- `Science568Tests`: an uncrewed probe fixture written to a temp file (probe core, `ScienceBox`, thermometer, barometer: no stock craft carries the unit);
  collects 2 unique results and discards a duplicate; a second test shows `Science Jr`'s pod lists no Collect All.

## Outcome

`Science568Tests` and `Science418Tests`: 4 of 4 pass with the install present.
