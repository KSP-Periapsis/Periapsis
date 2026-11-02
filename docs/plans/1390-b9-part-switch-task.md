# Task 1390: B9 part switch completion

Plan: `1390-b9-part-switch.md`. Branch `1390-b9-part-switch`.

## Do

1. `data/Parts/B9PartSwitch.cs`: read `IDENTIFIER`/`DATA` patches, subtype part fields, `node` lines, `attachNode`, `upgradeRequired`, module `switchInFlight`, `ModuleB9DisableTransform`; apply patches and part fields in `ApplyToNode`; hidden nodes in `Resolve`.
2. `data/Parts/PartDefinition.cs`: bind disabled transforms, per-definition cache of bound definitions, `B9ManagedResources`.
3. `data/Parts/AttachmentNode.cs`: drop the hidden nodes. `data/Craft/CraftMassEstimate.cs`, `sim/Craft/CraftResourceBuilder.cs`: bind the saved choices.
4. `sim/Craft`: `CraftAssemblyPart.BoundDefinition`/`BoundName`; `ActiveEngines`, `LiveMassRefresh` read through them. `sim/Resources/EcPoolSnapshot.cs` and `SolarPanelData.TryRead`: solar panels by bound name.
5. `sim/Presentation/DemoFreePlaySession.PartSwitch.cs` (new topic file): bound dry-mass and solar tables, `SwitchB9Subtype`, the part window actions (`PartActions.cs`).
6. Tests: `B9ModulePatchTests`. Harness: `editor-part-mods -mods-parts 0 -mods-b9 1` (`EditorCheck.B9Switch.cs`). Instrument: `installprobes b9-census`.
7. Docs: 1387's follow-up table, this plan's Outcome.

## Check

- `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` (two `Passed!` lines), plus `B9*`, `ModParts629`, `PatchApply660`, `ActiveEngines`, `LiveMassRefresh` with `PERIAPSIS_KSP_INSTALL` set.
- Harness on the modded copy: every check passes.
- `b9-census` before and after.
