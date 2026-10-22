# Plan 521: service bay top node and the open / close choice in the editor

**Source:** owner report 2026-10-22: "The service bay can only be attached at its bottom; its top node is missing. ... the service bay has no open/close button in its part menu (editor and flight)."

## Diagnosis

- **Nodes.** `ServiceBay_125_v2` / `_250_v2` declare four stack nodes: `top` (+0.30, up) and `bottom` (-0.30, down), the outer ones, and `top2` (+0.25, pointing down) and `bottom2` (-0.25, pointing up), the inner ones for the contents. Nothing drops or hides one: across the 358 stock parts the count of `node_stack_*` pairs in the config equals the count `GetAttachmentNodes` returns (0 mismatches; variant parts excluded), and `FindStackCandidate` offers the top node for a held tank and probe core at 0 to 0.2 m from it. What the owner saw is [H] the inner node winning: it lies 5 cm from the outer one, and a held part that has one stack node mates with any node whatever its direction, so a cap held 2 cm nearer `top2` snapped inside the bay, turned over, instead of onto `top`.
- **Menu.** The flight window already has the toggle (`PartActions`, plan 193/477: label from the module's start / end event name) and the action group editor lists `ToggleAction` for every part with the module (`ActionCatalogue`). The editor window had no row: `PartWindowModel.IsEditorDeployable` knew only wheels, panels, antennas and radiators, so a part with `ModuleAnimateGeneric` had no launch choice.

## Change

1. `EditorPlacement.FindStackCandidate`: a pair whose nodes point the same way (it would turn the held part round) is handicapped by `SameFacingBiasMetres` (0.06 m) / `SameFacingBiasPixels` (8 px) in the choice of the nearest pair, never in the snap-range test. Outer node first when the two are nearly as close. [H] our value.
2. `AnimateGenericDeploy.IsEditorOpenable`: the animation module, no engine or grapple module, not a one-shot (the inflatable shield). `PartWindowModel.IsEditorAnimation` / `IsEditorDeployable` use it; the editor's deploy row reads "Closed at launch" / "Open at launch" (the Mk2 and Mk3 bays are closed at animation position 1, so the default and the label follow `closedPosition`). The choice is stored as the existing `DeployChoice` and written as `animTime` 1 / 0 (already in the craft writer and loader), so it reaches the flight.

## Tests

`tests/Periapsis.Sim.Tests/ServiceBay521Tests.cs` (install-backed): node count per part against its config over the catalogue; both bays offer four stack nodes and a tank and probe core snap to top and bottom alike; a one-node part held between the outer and inner node snaps to the outer; the editor window has the row and keeps the choice; every part with the module has the editor row except engines, grapples and the one-shot, and the action group editor lists the toggle on all 19.

## Outcome

- 358 parts, 0 node mismatches; 19 parts carry `ModuleAnimateGeneric`, 14 get the editor row, 5 do not (`JetEngine`, `turboFanSize2`, `GrapplingDevice`, `smallClaw`, `InflatableHeatShield`), all with a reason above.
- Not checked in a Godot editor harness run (no scenario drives a bay); the numbers are from the shared sim rules both heads call. `dotnet test` of the editor, part-window and deploy classes: the two failures (`EditorAttachParts490Tests` engine ground boxes) are the same on `origin/main` without this change.
