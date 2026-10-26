# 664: the large drill drew a second, offset housing, and every placed drill shared one skinned mesh

**Fixes:** the known-bugs entry "Editor: the large drill draws a partial duplicate when placed" (owner picture, 2026-10-26).

## Diagnosis

Counted on the drawn nodes (`-harness editor-fixes -sym638 drill`), a placed large drill (single and Radial 2x pair, retracted and extended) has exactly the nodes of one copy of its model (53; the hover outline copies are not part of it). So neither the deploy preview (plan 643) nor the flipped twin (638/653) draws a sub-tree twice. Two other things were wrong:

1. **A renderer-less plain mesh was drawn.** The model's `DrillBody` object carries a skinned mesh (its own renderer) and a plain mesh with no material list, no renderer (docs/02 section 8.8.2 says a plain mesh is drawn only with the object's renderer; the census names `DrillBody` as the one mixed object). Plan 330's `PartMaterialRules.IsRendered` left it drawn ("keeps the old behaviour"), so the drill showed a second housing next to the skinned one. It is also what made the catalogue picture show two housings.
2. **Every placed part of a skinned model shared one mesh.** `EditorPartModels.Instance` duplicates the template; a duplicate shares the template's mesh resources, and the template's `SkinNodes` copy is an empty script instance. A skin rewrites its mesh in place from its bones, so no placed drill could follow its own deploy preview (the bones moved, the skinned meshes stayed in the template's rest pose), and a rewrite of one would have changed all.

## Change

- `PartMaterialRules.IsRendered`: a plain mesh with no material list on an object that also carries a skinned mesh is not drawn.
- `SkinNodes.CopyFor(template, copy)`: gives a duplicated part its own `SkinNodes` (fresh mesh per skinned mesh, its own carrier and bones found by path); `EditorPartModels.Instance` calls it. `Skin` keeps a surface's current material (a variant's texture) when it re-skins.

## Tests

- `PartColliderDraw330Tests.A_plain_mesh_beside_a_skinned_one_with_no_material_list_is_not_drawn`.
- `-harness editor-fixes -sym638 drill` (`EditorCheck.Drill664.cs`): for the large and small drill, the ladder, a solar panel and a dish, single and Radial 2x pair, retracted and extended: drawn nodes equal one model's, no two placed parts share a skinned mesh, the large drill draws only skinned meshes, an extended large drill is taller than a retracted one. `drillshot` takes the pictures; `drillprobe` prints each mesh's box at deploy fractions 0 to 1 (fraction 0 equals the template's rest pose).

## Not done

The flight head duplicates the same templates (`VesselNodes.InstancePart`); whether a launched drill shares its skinned mesh the same way is not checked here.
