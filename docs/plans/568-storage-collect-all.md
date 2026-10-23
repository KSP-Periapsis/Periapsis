# 568 - Storage unit "Collect All"

**Status:** done. **Owner request:** 2026-10-23.

## Problem

A storage unit's part window had no way to gather the results spread over a craft's experiments and other containers into it.

## Decision

- A container part of the controlled, crewed craft lists "Collect All" (`ActionScienceCollectAll`). It moves every result an experiment states
  collectable (`dataIsCollectable`) and every result of another container whose transfer keys allow it (`TransferAllowed`) into this unit.
- Duplicate rule as plan 511: a result whose subject the unit already holds (or that an earlier result of the same gathering repeats) is discarded, and the
  "N duplicate results were discarded" message is posted. What cannot move (not collectable, no transfer keys, lab storage full) stays.
- Disabled with a reason ("no data elsewhere on the craft") when there is nothing to gather.

## Change

- `DemoFreePlaySession.ScienceRun.cs`: `CollectAllCandidates`, `CollectAllRefusal`, `CollectAllIntoContainer`, the action in `AddScienceActions` and `ExecuteScienceAction`.
- Test: `Science568Tests` (thermometer, barometer, goo with data, the unit holding a copy of one subject).

## Outcome

`Science568Tests` and `Science418Tests`: 3 of 3 pass (install present). After Collect All the three experiments are empty and the unit holds 3 distinct
results; before and after, the action is disabled with a reason. The Godot part window lists sim actions generically, so no head change.
