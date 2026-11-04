# Task 1472: modded part visuals

Implement `1472-modded-part-visuals.md`: the model reader's per-vertex array inside a mesh, the renderer-less mesh rule (`PartMaterialRules.IsRendered`), the material-list cursor (`ModelBuilder.AddMeshes`), the implicit
model of a part with no model key (`PartModelPathResolver.ImplicitModel`), the depth-mask objects (`DepthMaskData`, `PartVisibility.HideDepthMasks`), object lookups that skip the model root
(`GodotClipTree.FindBelow`), the editor's rest glow (`EditorPartModels.Instance`) and the skinned parachute canopy (`ChuteNodes`). Tests: `ModPartModelRulesTests`, `MuObjectTreeTests`,
`PartColliderDraw330Tests`. Harness: `editor-part-mods -mods-parts 0 -mods-shots <a,b+c>`, `chute`. Update `docs/00-project-plan.md` and `docs/plans/known-bugs.md`. Quick tier plus the targeted tests, 0 new warnings.
