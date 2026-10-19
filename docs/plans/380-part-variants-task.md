# Task 380: Part variants in the editor

Read `docs/plans/380-part-variants.md` for the architecture. Stop before committing.

## Blocks

1. **Data** (`data/Parts/PartVariantsData.cs`, `PartDefinition.cs`, `AttachmentNode.cs`): variants carry display name, `TEXTURE`, `NODES`, `EXTRA_INFO`; the implicit base; `Active`, `IsObjectActive`, `ApplyNodes`, `CostDelta`; `PartDefinition.WithVariant` and variant-aware `GetAttachmentNodes`.
2. **Editor rules** (`sim/Craft/EditorVariantRules.cs`, `EditorAssemblyDraft.cs`): `Select` stores the choice for the symmetry set (default kept as none), sets the mass, moves what hangs on a moved node. Placement, gizmo, loader and `CraftAssembly` bind the entry's variant.
3. **Window** (`sim/Presentation/PartWindowModel*.cs`, `godot/Scripts/Ui/PartWindow.cs`, `EditorPartWindows.cs`, `VesselEditor.cs`): variant row of buttons, action `editor.variant:<name>`, redraw of the draft.
4. **Drawing** (`godot/Scripts/PartVariantSkin.cs`, `EditorPartModels.cs`, `EditorScene.cs`, `VesselNodes.cs`): objects and texture of the active variant, in the editor, the previews and in flight.
5. **RCS** (`data/Parts/RcsData.cs`, `DemoFreePlaySession.cs`): nozzles of the active variant, duplicates dropped, thrust divided over those.
6. **Harness** (`EditorCheck.Variants.cs`): scenario `editor-variants`.

## Acceptance

- [ ] 1,037 of 1,037 stock `attN` agree with variants bound (`PartVariantNodes380Tests`).
- [ ] Window lists variants; selecting draws them, moves the nodes' children, saves `selectedVariant`.
- [ ] Symmetry set switches together; save, load, launch keep the choice.
- [ ] Stock craft with non-default variants load with them.
- [ ] RV-105 default nozzle count 4 (was 9).
- [ ] `dotnet test Periapsis.sln` prints two `Passed!` lines; sim builds for every target; `godot` builds.

## Notes

No decompiled source; install content is read at runtime only. Floats compare with epsilon. New files carry the licence header.
