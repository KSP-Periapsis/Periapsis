# 753 task: engine plate mount layouts

1. `data/Parts/DynamicNodesData.cs` (new), `PartDefinition.cs`, `AttachmentNode.cs`, `PartVariantsData.cs`, `B9PartSwitch.cs`, `ModuleSupport.cs`: read sets and nodes, bind the layout, offer its nodes, hide the other meshes, keep and save the choice.
2. `sim/Craft/EditorNodeSetRules.cs` (new), `EditorPlacement.cs` (`BoundTo`), `EditorGizmoRules.cs`, `EditorAssemblyDraftCraftLoader.cs`, `sim/Presentation/PartWindowModel.Editor.cs` (switch row and action), `PartModelData.cs` (resolve the node points).
3. `godot/Scripts/PartVisibility.cs`, `Editor/EditorPlacementController.cs`; harness steps `Editor/EditorCheck.NodeSets.cs` (called from `EditorCheck.Variants.cs`).
4. Tests `DynamicNodes753Tests`, `EditorNodeSets753Tests`; `docs/26` section 9; `docs/00-project-plan.md` item 135.
5. Acceptance: `dotnet build godot/Periapsis.Godot.csproj` 0 warnings, `-harness editor-variants` no failures, `dotnet test Periapsis.sln` two `Passed!` lines.
