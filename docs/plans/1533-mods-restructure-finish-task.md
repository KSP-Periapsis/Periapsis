# Plan 1533 task: finish the mods folder restructure

1. Hooks on `ModuleBehaviourDefinition` and the registry: `ReadsFeed`, `PanelTransformName` (the core reads the transforms from the model: `PanelTransformFan`, was `CurvedSolarPanelFan`), `IsEngine`, `DeploysLike`; `AntennaFeedReadout` into the core.
2. Session hook `IFeedModel` and `FeedModels` (sim, found in the `Periapsis.Mod.*` assemblies); the plain records of the feed rule stay in `sim/CommNet/AntennaFeedModel.cs`.
3. Move to `mods/NearFuture/Sim`: curved solar panel, discharge capacitor, variable engines (with `EngineSettingInstance`), advanced colour changer, the antenna feed family and its geometry; the project references `sim/` too. `NearFutureMod` lists them, their `ModuleNotes` and the `NearFuture*` compatibility rows.
4. Rename the heat loop namespace `Periapsis.Data.Parts.Modules.SystemHeat` to `HeatLoops` (folder too).
5. Replace the literals `FSengine`, `ModuleDeployableReflector` in the core with the hooks.
6. Tests: usings and the renamed fan class. No test changes in behaviour.
7. Docs: ADR-019 consequences (what stays in the core), `AGENTS.md`, project plan; delete the backlog stub and its README row.
8. Verify: quick tier (two `Passed!` lines), the mod targeted tests with `PERIAPSIS_KSP_INSTALL` and `PERIAPSIS_MOD_CORPUS` (none skipped), `-harness firespitter`, `editor-catalogue` and `science -science-script dmagic` against an `origin/main` worktree, 0 warnings for `Periapsis.sln` and `godot/Periapsis.Godot.csproj`.
