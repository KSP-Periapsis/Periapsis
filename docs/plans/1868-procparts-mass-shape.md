# 1868: Procedural Parts in the editor: mass, resources, drawn shape, field change

**Status:** on branch `1868-procparts-mass-shape` (from `1865-kas-kis-procparts`). Committed locally, not pushed, not merged. The four open items of plan 1865's Procedural Parts step are closed; their measurements are below.

## What was asked

Plan 1865 left four Procedural Parts items open: the editor's vessel panel (1,513 kg) against the launched mass (688 kg) for the same craft; the part window's resource lines and the draft's wet mass; the drawn shape of the mod-built tank; and the stall when length and diameter are set in one frame.

## Measured before (plan 1865 run, and the baseline of this plan)

`-harness editor-part-mods -mods-procparts` on `KSP-modtest`, the 62-entry mod list, `PERIAPSIS_MODHOST_NATIVE=1`.

- Vessel panel (Kerbal Engineer Redux's readout, bottom of the editor): mass 1,513 kg for the lone tank. The panel reads the stand-in part's `part.mass`, which held the config's `mass = 1` (1.000 t) because nothing rewrote it when the modules sized the tank. Plus the resources, 0.513 t: 1.513 t.
- Draft and launch: the dry mass is the mod's own. `ModuleFuelTanks` gives the tank's dry mass from its volume (dry density 0.1089 t per m3, the `TankContentSwitcher` type that `1TankLiquid.cfg` names; the mod's tank config keeps that value): 0.1089 x 0.6 m3 = 0.0653 t, which the draft and the launch both had. So **688 kg was the right launched mass** (65 + 100 probe + 523 propellant); the panel's 1,513 kg was wrong.
- Part window: no resource lines. The window and the draft's wet mass read only the config's RESOURCE nodes; the tank's config has none (its liquid and oxidiser come from `ModuleFuelTanks` at runtime).
- Drawn shape: nothing measurable (`BoundsOf` found no mesh, size -inf). The head draws the config model; the mod generates `sides` and `ends` at runtime.
- Stall: setting length (0.75 to 0.72) and then diameter (1.01 to 1.11) in one frame ran 825 `OnShapeDimensionChanged` calls and no frame for 103 s (`harness-stalled.txt`).

## Causes and fixes

1. **Mass (`modhost/Runtime/NativeModuleProvider.cs`, `UpdateModules`).** After a stand-in's modules start and update, `part.mass` is set to the engine's sum, `prefabMass + GetModuleMass(prefabMass)`. The four callers are all editor paths (the part scale, the field change, the ship rebuild, the throwaway part), so flight parts are untouched. Result: the vessel panel reads 683 kg (75.9 kg dry + 273 kg + 334 kg propellant) with diameter 1.11 m, and the launched mass is 782.9 kg (683 kg + the 100 kg probe).
2. **Resources (`sim/Craft/EditorPartResources.cs`, new).** `EditorPartResources.Of(definition, kept)` is the part's resource list: the config's RESOURCE nodes, each capacity and amount replaced by the one its DLL modules leave (`ExternalModules.PartScale`), then any name only the modules give. Used by the part window (`PartWindowModel.Editor.cs`, rows and the fill action), and by the draft's wet mass and the stage readout (`EditorStageAnalysis.cs`: `ComputePartMasses`, `StartingResourceMass`, `BuildSyntheticInventory` with the entries' kept modules). Result: the window shows LiquidFuel 46.2/46.2 and Oxidizer 56.5/56.5 before the change and 54.6/66.8 after it, where it had none.
3. **Drawn shape.** The provider reports the meshes a module generates when it names them (`sidesName`/`endsName`, Procedural Parts' fields): `ExternalPartMesh` in `sim/World/ExternalModules.cs`, read from the stand-in's mesh objects in the part's frame (`GeneratedMeshesOf`), cached with the part scale. The head (`EditorScene.Rebuild` calls `EditorPartModels.ReplaceWithGeneratedMeshes`) draws them as one surface each, converted by the model reader's own functions (`GodotFrames.ModelPoint`/`ModelNormal`, `ModelBuilder.ConvertIndices`), under the copy's root as nodes named `generated <name>` (a module's hidden-object list names `sides` and `ends`, so the name `sides` would have been hidden). Verified in the harness through `Editor.Scene.MeshesOf` and `BoundsOf`, the path the head uses: drawn bounds 1.000 x 0.750 x 1.000 m before, 1.111 x 0.719 x 1.111 m after (the mod's generated mesh: 66 vertices and 64 triangles for the sides, 64 and 60 for the ends). Limitation: the drawn tank is white. The generated mesh takes the default material, not the config model's (the copy's surface material was not found), so the mod's texture does not show.
4. **Stall (`godot/Scripts/Ui/PartWindow.cs`).** The caller trace (`Range.set_MinValue` from `PartWindow.Update`, through `Range.ValueChangedTrampoline`, the window's `Run` and `EditorSetField`) showed the loop was the head's own: copying the model into a slider sets its min and max, and Godot emits `value_changed` when the bounds clamp the value. Each emit was a player's change to the mod, the mod moved its bounds, and the window copied them again. The window now marks its own copy (`_copyingModel`) and its slider handler ignores the copy's signals. Each user change reaches the mod's `onFieldChanged` once. Result: the run finishes in about 24 s with two `OnShapeDimensionChanged` lines (the two user changes), down from 825.

## Checks

- `-harness editor-part-mods -mods-procparts` (run 9, the final build): `passed: true`; length 0.75 to 0.72, diameter 1.01 to 1.11; drawn bounds as above; vessel panel 683 kg; launched 782.9 kg; saved and reloaded (2 entries).
- Quick tier, `PERIAPSIS_KSP_INSTALL="<install>/Kerbal Space Program"`: `Passed!` 1335 (Data), 246 (ModHost.Native), 6192 (Sim, 1 skipped). Zero failed.
- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.

## Open

- The drawn tank is white: the config model's material is not applied to the generated mesh (`ReplaceWithGeneratedMeshes`). The mod's texture would need its own material path.
- The drawn diameter at placement reads 1.000 m against the slider's 1.01 (about 1 %): not investigated (inside the 10 % rule).
- The KAS and KIS items of plan 1865 are unchanged.
