# 369-jet-flameout-task.md - Task: jet flame-out below 5 % with relight, Jet air readout

Read `docs/plans/369-jet-flameout.md`, then `docs/plans/368-jet-altitude.md`, 357 and 361 (effects).

## Files

`sim/Resources/JetFlameout.cs` (new), `JetThrust.cs`, `sim/Craft/ActiveEngines.cs`, `sim/Presentation/DemoFreePlaySession.cs` (`StepJetFlameout`, `BuildJetAir`), `.PartInfo.cs`, `PartWindowModel.cs`, `ResourceSummary.cs`, `ResourceRows.cs`, `sim/Messages/MessageTexts.cs`, `godot/Scripts/Ui/ResourcesPanel.cs`, `sim/Resources/IntakeAir.cs` (doc only).

## Blocks

1. Rule and per-engine state; thrust, consumption and burning set follow it.
2. Part window, engine rows, messages.
3. Hide `IntakeAir` from the resources panel and stage bar; JET AIR row.
4. `JetFlameout369Tests`; docs.

## Acceptance

- [x] Aeris climb: both engines flame out (27 km), thrust 0, effects off, no air or propellant drawn; descent relights (26 km).
- [x] Hysteresis, one message per event, window text.
- [x] No intake-air row in the panel; JET AIR row shows the lowest air thrust and flamed-out state.
- [x] Full `dotnet test Periapsis.sln` green.
