# 336 task — fuel lines and struts, placed in two clicks

Read `AGENTS.md`, `docs/plans/336-fuel-lines-struts.md`, plans 084 (fuel line cross-feed), 237 and 265 (linked mesh drawing), 274, 276, 319 (editor placement). Branch `336-fuel-lines-struts`. Unity is frozen: no `unity/` edits. Agents 334 (tracking station) and 335 (editor ghost parts) run in parallel: keep the editor changes to the two-click placement mode and rebase on `origin/main` before merging.

## Blocks

1. Data: `CraftAssemblyPart.StrutTargetInstanceId`, the draft entry's `StrutTargetEntryId`, loader, writer, flight save, docking pass-through.
2. Shared rules: `EditorCompoundLink` (link from two ends, length, third-part test, symmetry carry), `CompoundLinkRules` (pruning), `World.DecouplerSplit` and `RemoveParts` use it; `CommitSubtreeOnto` keeps or drops a line that rode along.
3. Godot: `EditorLinkedMesh` and `EditorScene.Rebuild` draw placed lines; `EditorPlacementController.Compound.cs` is the two-click mode.
4. Tests `FuelLinesStruts336Tests`; harness `editor-links` (and its README row).
5. Docs: `docs/01` section 12.6.5, plan Outcome. Finish: `dotnet test Periapsis.sln` (two `Passed!` lines, `PERIAPSIS_KSP_INSTALL` set), harness `editor-links`, `editor`, `editor-nodes`, `editor-symmetry`.

## Report

Per owner item: placement, save/load, fuel flow, flight; tests; merge hash.
