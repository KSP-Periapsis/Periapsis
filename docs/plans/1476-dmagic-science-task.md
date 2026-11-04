# Task 1476: DMagic Orbital Science's science modules

- [x] `DMagicScienceModules` (`DMagicScienceModuleDefinition` for 12 names, `DMagicReadoutModuleDefinition` for 2), registered in `ModuleBehaviourRegistry.BuiltIn`.
- [x] `ScienceModuleRules` (rule key, space scale, bathymetry, bio drill bodies); `ScienceExperimentModule` gained `Rule` and `CustomFailMessage`.
- [x] Session: `ScienceViewFor(module)` (situation and biome key per module) used by the run refusal, the preview, the subject id and `RunExperiment`; `customFailMessage` replaces the generic refusal.
- [x] Notes in `ModdingSurfaceDoc` (14 modules), `docs/42-modding-surface.md` regenerated (`tools/modding-doc.sh --write`).
- [x] Tests: `DMagicScienceTests` (4 quick: registration, stock equivalent keys and clip, rules; 3 install-tier: census, pad and orbit runs, recon scope).
- [x] Harness: `science` script `dmagic` (`ScienceCheck.DMagic.cs`, `Boot` writes the craft).
- [x] Stub `backlog/mod-support-queue.md`, backlog README and `docs/00-project-plan.md` updated.
- Not built (stub): `DMAnomalyScanner`, `DMAsteroidScanner`, `DMSeismicHammer`, `DMSeismicSensor`; DMagic's contract types (out of scope).
