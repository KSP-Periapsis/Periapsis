# Plan 1728 task: drop the hand-written mod support

1. Inventory `mods/<ModName>/` (Sim and Head), `Mods.props`, `Heads.props`, the tests and harness scenarios that only those projects provide. Done: twelve folders, 15 projects, 2 props files.
2. Delete the folders, their solution and project references, the `Mods.props`/`Heads.props` imports, and the port-only tests (plan 1728 Decision lists them).
3. Keep the core infrastructure (`IPeriapsisMod`, `ModPlugins`, `ModuleFamilies`, `ModHeads`, `modhost/`); list the core hooks that became unused (plan 1728, "Unused core hooks").
4. Move the twelve folders' compatibility rows into `sim/Docs/ModCompatibilityNotes.cs` as "Not loaded" rows; regenerate `docs/42-modding-surface.md` with `tools/modding-doc.sh --write`.
5. Build `Periapsis.sln` and `godot/Periapsis.Godot.csproj` with no new warnings; run the quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, two `Passed!` lines expected, plus the ModHost.Native line) and `modhost/Tests` in full.
6. Rewrite `AGENTS.md`'s "Mod support lives per mod" paragraph; note in `modhost/README.md` that its `mods/` paths are history.
7. Commit on `1728-drop-handwritten-mod-support`; squash-merge into `experimental-native-modssupport` from a fresh worktree of `origin/experimental-native-modssupport`; push that branch only.
