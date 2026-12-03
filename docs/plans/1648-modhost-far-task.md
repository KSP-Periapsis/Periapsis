# 1648 task: modhost slice 34 (the replacement aerodynamics mod, the community fixes)

Plan: `1648-modhost-far.md`. Branch `1648-modhost-far` from `origin/experimental-native-modssupport`, squashed back onto it.

## Steps
- [x] Census of the mod's three DLLs and the community fixes (`ModLoadCensusTests`, `PERIAPSIS_CENSUS_OUT`); close the members and assemblies it lists.
- [x] Measure option (a) and record the decision (b) with what (a) needs.
- [x] Loader: assembly-name presence; loading-screen frames; bodies before addons; patch-only DLLs.
- [x] `FerramAerospaceFromDllTests`: every scene, 0 exceptions, the toolbar button.
- [ ] The mod's windows open (not done: the button press records no window).
- [ ] Harness pictures (not done: nothing to draw but the button).
- [x] Slice 33's two corpus failures: the census's 10 canvas members; compatibility notes for the two new folders and `docs/43` regenerated.

## Verification (2026-11-14, rebased on f7943d00)
- Builds `--no-incremental`: `Periapsis.sln` and `godot/Periapsis.Godot.csproj`, 0 warnings, 0 errors.
- Quick tier: ModHost **36/36**, Data **1,329/1,329**, Sim **6,073/6,074** (1 skipped).
- Targeted with corpus and install: see the hand-back (the whole ModHost project, `ModCompatibilityDocTests`, `LandingPredictionEncounterSkipTests`).
