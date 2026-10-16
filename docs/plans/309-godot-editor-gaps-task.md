# 309 task — Godot editor gaps

Read `docs/plans/309-godot-editor-gaps.md`, `AGENTS.md` (harness rule: temp roots), `docs/plans/godot/parity-audit.md` gaps 3 and 6, rules 5 and 8. Branch `309-godot-editor-gaps`.

## Blocks

1. **Shared rules** in `sim/`: `EditorCraftFiles` autosave members, `EditorCentres`, `CraftAssembly.ThrustCentre`, `DemoEngineModule.BuildMaxThrustByPartName`. Tests `EditorGaps309Tests`.
2. **Unity calls them**, behaviour unchanged (autosave path, `GetMaxThrust`). Offline compile at C# 9 with plugins from this worktree; Unity not run.
3. **Godot**: autosave on Launch and Return, restore on entry, Clear with confirm, CoM/CoT markers.
4. **Harness** in `editor` (`EditorCheck.Gaps.cs`) and the markers in `editor-plane`.
5. **Finish**: `dotnet test Periapsis.sln`, regression scenarios `editor`, `editor-staging`, `editor-gizmo` (1600x900), `editor-plane`, `hub`.

## Report

Filled in the final report of the session.
