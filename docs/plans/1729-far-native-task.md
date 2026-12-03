# Plan 1729 task: FerramAerospaceResearch on the native host

- [x] Read `modhost/README.md` (FAR's native sections: plans 1659, 1665, 1673, 1681, 1682) and the removed port (`git show 48752cdd^:mods/FerramAerospaceResearch/...`, its `PatchGuard` lists).
- [x] Found the cause: `ModPlugins.PatchGuards` is empty after plan 1728, so `PatchApplier` applies FAR's patches whole; the native ModuleManager runs with zero patches.
- [x] `data/Mods/ModelPatchGuard.cs`: the generic guard (kept modules and part keys, no mod named).
- [x] `data/Patch/Dialect/PatchApplier.cs`: `GuardOf` falls back to the rule for a non-stock folder with a plugin DLL (`HasPlugin`, cached per folder, file names only), and for a statement gated `NEEDS[<plugin folder>]` (`_stmtNeeds`, set per statement in `Guarded`).
- [x] `tests/Periapsis.Data.Tests/ModelPatchGuardTests.cs`: fixture tests (plugin folder keeps lift and adds its own modules; config folder applies whole; `NEEDS`-gated statement held while the plugin is present; stock folder never guarded) and a corpus test (`Tier=Install`, read only).
- [x] Corpus numbers before and after (table in the plan): lifting surfaces 18 to 124, control 17 to 37, cargo 14 to 63, parachute 0 to 5 (raw counts 124, 37, 63, 5).
- [ ] Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, two `Passed!` lines) and the targeted tests: `ModelPatchGuardTests` (with the corpus variable), the ModHost native FAR tests with the corpus.
- [ ] Build `Periapsis.sln` and `godot/Periapsis.Godot.csproj` with no new warnings.
- [ ] Squash-merge into `experimental-native-modssupport` from a fresh worktree; diff stat only this plan's files; push that branch only.
- [ ] Remove the worktrees and the C:\tmp copies.

Not run in this plan: the Godot harness and a flight with FAR on the native host (see the plan's "Not done").
