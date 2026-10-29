# 753: Engine plates draw and offer only the chosen mount layout

**Status:** done (owner-reported and approved 2026-10-29).

## Problem
The Making History engine plates (`EnginePlate1p5`, `2`, `3`, `4`, `5`) draw the mounts of all seven layouts at once (a bottom covered in bumps) and offer no attach point for an engine mount at all, only the stack's own bottom node. The rotors share the mechanism.

## Cause
The layouts are not `ModulePartVariants` objects. Each part has a `ModuleDynamicNodes` (`NODE_SET` per layout: `MeshTransform`, `NodePrefix`, `SetCount`) and one config `NODE { name = N2_1  transform = N2_1 }` per mount (`docs/26` section 9). The model carries every layout's mount mesh (`N1`..`N9`) and the node objects (`N<k>_<i>`). Nothing read the module outside the robotics spec: no mesh was hidden, the `NODE` blocks were not attach nodes (only `node_stack_*` pairs are), and the layout was never saved (a craft keeps `NodeSetIdx` and `setIndex`; the stock craft hang engines on `attN = N1_1,...`, which the loader could only attach as a surface mount).

## Parts affected (13, all with `ModuleDynamicNodes`)
`EnginePlate1p5/2/3/4/5` (seven layouts: 1, 2, 3, 4, 5, 7, 9 mounts) and the rotors `rotor_01/01s/02/02s/03/03s`, `RotorEngine_02/03` (ring layouts, Double to Octo). `ModulePartVariants` parts are not affected (their `GAMEOBJECTS` were already applied, plan 265/380); the plate's own `Short`..`Long` variant keeps working (it moves the bottom node).

## Change
- `data/Parts/DynamicNodesData.cs`: reads the sets and `NODE` blocks; `PointsFromModel` takes each node's position (the object's chain of local positions below the model root, times the `MODEL` scale and `rescaleFactor`) and forward axis; `ResolvePoints` hands them to the definitions (`PartModelData.Build` runs it with the other model reads); `HiddenObjects`/`ShownObject` say which mount mesh is drawn; `NodesFor` offers the chosen layout's mounts as `node_stack_<name>` nodes (the key a craft's `attN` uses); `SavedIndex`/`WithSavedIndex` read and write `NodeSetIdx` and `setIndex`.
- `PartDefinition.NodeSetIndex`, `WithNodeSet`, `SetDynamicNodePoints`; `GetAttachmentNodes` appends the chosen layout's mounts to the part's own nodes (which stay); `PartVariantsData.IsObjectActive` treats the other layouts' meshes as not part of the part (hull, extent box, colliders).
- The choice rides with the B9 saved choices (`B9PartSwitch.SavedChoices` adds `DynamicNodesData.ChoiceKey`; `WithB9Choices`/`WithSavedB9` bind it), so the existing paths carry it: the draft's kept module node (`ModuleSupport` keeps `ModuleDynamicNodes`), the craft writer and loader, `CraftAssembly`, the flight snapshot's `B9Choices`, the flight save (which keeps every `MODULE` node).
- Editor: `EditorNodeSetRules` (`Select`: the whole symmetry set; refused with the mount's name when a part hangs on a mount the new layout lacks, `[H]`: the original's behaviour is not in the data); the part window shows a "Mount layout" switch (the B9 switch row with `ChoiceKey`, a detail line with the mount count); `EditorPlacement.BoundTo` gives every reader of a placed part's nodes (snap candidates, the diagnosis, the legality check, the gizmo, the node markers) its variant's and layout's nodes; the craft loader reads each part's saved layout before matching `attN`.
- Head: `PartVisibility.Apply` hides the other layouts' mount meshes and shows the chosen one (editor and flight share it).
- Not done: the plate's shroud models (`Shroud2x0`..`2x4`, later `MODEL` blocks) are not drawn by either head (only the first model is built); the placement symmetry a layout implies is read, not applied.

## Check
- `DynamicNodes753Tests` (install): 13 parts, per part and layout the offered mounts equal `SetCount`, own nodes stay, all 155 plate mounts point down at y = 0, node positions equal the Acapello craft's `attN` values for `EnginePlate3` (within 2 mm), only the chosen layout's mesh is active.
- `EditorNodeSets753Tests`: nodes per layout, mesh visibility, the window switch, refusal, symmetry, save/load round trip, the flight-side binding, and the stock Acapello craft loading its engine on `node_stack_N1_1`.
- Harness `-harness editor-variants` (new steps in `EditorCheck.NodeSets.cs`): per layout the drawn mesh and offered nodes, an engine hung on `N2_1`, save, load. Pictures `editor-nodeset-*.png` (`before` forces every layout's mesh visible, which is what the part drew).
