# 771 - Station contract lines tick for the craft that flies, and in the editor

**Status:** DONE (2026-10-30, branch `771-contract-lines-live`, uncommitted to main). Owner report 2026-10-30, approved; follows plan 756.

## Problem
After plan 756 the flight Contracts window showed a station contract's requirement lines, but none turned green although the craft in orbit met them. The window itself was wired live (`ContractsWindow.Live`, `MissionControlModel.Tracker(live)`).

## Cause
`MissionControlModel.ParameterOf` read the live vessel only when its name was not in the parameter's `Excluded` list (the vessels flying at the accept, which plan 421 keeps so an old vessel cannot complete a "new vessel" contract). A contract accepted while the craft already flew (the normal case in a running career) therefore ticked nothing, for the build lines and the part, resource and crew-trait lines alike. Plan 756's tests covered only a vessel that was not excluded, and its harness injected an Active contract without the accept path.

## Solution
- The lines read the vessel as it is, excluded or not. Completion is unchanged (a new vessel at the target); an old vessel's build parameter carries a note saying so.
- Editor: the contracts window there reads its lines against the craft being built (`DemoFreePlaySession.ContractObservationOfDraft`: seats, what the parts can do, parts, resources aboard with the launch fills, type Ship, on the launch site), through `ContractsWindow.ObservationSource` and `MissionControlModel.Tracker(VesselObservation?)`: same rules as flight; the type and place lines wait.

## Files
`sim/Presentation/MissionControlModel.cs`, `DemoFreePlaySession.Contracts.cs`; `godot/Scripts/Ui/ContractsWindow.cs`, `Editor/VesselEditor.cs`; harness `Boot/MissionControlCheck.Lines771.cs`; test `Contracts756Tests`.

## Outcome
`Contracts756Tests.A_vessel_that_was_flying_at_the_accept_...` (generated station contract, accepted with the vessel present, JSON round trip, lines tick with the note). `-harness mission-control`: `accepted-station-flight-*.png` (green lines in flight after a real accept) and `editor-station-lines-*.png`. The scenario's earlier check "a completed contract must leave the tracker" fails on origin/main too (not from this plan).
