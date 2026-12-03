# Task 1727: the part sweep fails at once when its craft is lost

Read `docs/plans/1727-part-sweep-launch-loss.md` for the context.

## Source files to read

- `godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs`: `AddModPartSweepScript` (the launch, the presses), `PartSweepLostCraft`.
- `godot/Scripts/Harness/Editor/EditorCheck.cs`: `Tick` (the watch is called there), `Fail`, `Check`.
- `sim/Presentation/DemoFreePlaySession.FlightRecord.cs`: `LastFlightEnd`, `FlightEndCause`.

## Implementation blocks

1. `PartSweepLostCraft` and `_partSweepWatch` in `EditorCheck.ModParts.cs`; called from `Tick` after `PerfFrame`.
2. The launch press sets `_partSweepWatch`; the launch read checks the vessel has parts and fails for each named part not on it.
3. The Near Future blanket arm is removed from `PartSweepDefaults` (its comment says why).
4. `docs/plans/known-bugs.md`: one new open entry for the arm.

## Acceptance criteria

- [x] A destroyed craft or a lost command part during the sweep fails it at once with the flight's message.
- [x] A part of the sweep not on the launched vessel is a failure.
- [x] `launchedParts 0` never passes.
- [x] The arm is not in the default list, and the known-bugs entry records its failure.
- [ ] Sweep with the arm (`-mods-part-list`): fails fast with the reason (measured below).
- [ ] Sweep without the arm: passes with parts launched and pressed (measured below).
- [ ] Quick tier green, Godot build with no new warnings.
