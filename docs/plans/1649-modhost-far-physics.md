# Plan 1649: modhost: the replacement-aerodynamics mod and our flight (patch guards)

**Branch:** `experimental-native-modssupport` (slice after 1648). **Fixes:** the "capsules make no body lift and cargo bays shield nothing" consequence recorded in
plan 1648 and in the mod's compatibility row.

## Problem
Plan 1648 kept our aerodynamics as the flight's (option b). The mod's part patches are data, so our config database applies them whenever it is installed, on any
branch, and they were written for a game where its own model replaces the stock one. Measured on the mod copy (`PERIAPSIS_MOD_CORPUS`, 1,486 parts) [C]:
- 44 `!MODULE[ModuleLiftingSurface]` hits (pods, heat shields, nose parts, Mk2 bodies and wings) and 31 `!MODULE[ModuleControlSurface]` hits;
- 63 `!MODULE[ModuleCargoBay]` hits (every cargo bay, fairing base and service bay);
- on its wing patches, the part keys our wing lift and drag read zeroed or changed: `maximum_drag` 121, `minimum_drag` 115, `angularDrag` 115, `dragCoeff` 86,
  `deflectionLiftCoeff` 86, `ctrlSurfaceRange` 4, `ctrlSurfaceArea` 4, `module` 22;
- its chute patch renames `ModuleParachute` to its own chute module on all 5 chutes and deletes their two stock sound keys.
So a player with the mod installed flew our model with no wing lift on the patched wings, no capsule body lift, no cargo shielding and no working parachutes: worse
than either model. (Plan 1648 named only the first two; the wing keys and the chute rename were found here.)

## Decision: goal 1 by patch guards, in the data layer [C: measured below]
Choices:
1. **Patch guards (chosen).** A mod support project declares, per `GameData` folder, which stock modules its part patches may not delete or rename and which part keys
   they may not change; the patch applier holds exactly those back and applies everything else (the mod's own `GeometryPartModule`, `FARAeroPartModule`,
   wing-model modules and settings), so its hosted plugin still finds its modules on the parts. Generic (`IPeriapsisMod.PatchGuards`, `PatchGuard`), the core
   never names the mod; the mod's list is in `mods/FerramAerospaceResearch/Sim`.
2. Teach our aerodynamics to read the mod's wing and voxel modules as lift and shielding. Rejected: its wing modules carry geometry (MAC, sweep, taper) our
   model does not use, and its cargo shielding is a result of its voxel model, which does not run; we would be writing a second wing model from its keys.
3. Skip all of its part patches. Rejected: its plugin (plan 1648 loads it whole) expects its own modules on the parts.
4. Host its model (goal 2). Not built in this slice; see below.

The guard is held while our model flies the craft. When a later slice hosts the mod's model, its support project drops the guard (one list) and the
`IAeroModel`-style hook takes over.

## Goal 2: hosting its model - not attempted in this slice
Nothing new measured; what plan 1648 recorded stands: stand-in parts carry no render-mesh vertex data, the flight integrator stand-in steps nothing, and the
core has no per-part aero override hook [C, plan 1648]. Whether its voxeliser has a CPU path that runs with `SystemInfo.supportsComputeShaders == false`
was not checked here [H: plan 1648 says the GPU exposure path is off, which suggests the CPU path is what it would use]. Stress breakage (plan 1618) is
unchanged: it reads our forces, the only ones applied.

## Goal 3: its windows - not attempted in this slice

## Outcome (2026-11-14)
- Mod copy, whole database (`ModPatchGuardTests.In_the_mod_corpus_no_part_loses_its_lift_or_cargo_module`) [C]: 706 patch items held back, all from files
  under `FerramAerospaceResearch/`: lifting surface 44, control surface 31, cargo bay 63, parachute rename 5, chute sound keys 10, wing/drag keys 553.
  After it: of 1,486 parts, 62 carry `ModuleLiftingSurface`, 37 `ModuleControlSurface`, 63 `ModuleCargoBay`, 5 `ModuleParachute`, 0 the renamed chute module;
  the mod's `FARAeroPartModule` is on 1,485 (every part but the launch clamps' exclusion).
- Fixtures (`ModPatchGuardTests`, 3 quick tests): the guarded patches keep the modules and keys and still add the mod's modules; the same patches from another
  folder apply whole.
- No lift/drag comparison between the models: the mod's model does not run (goal 2 not attempted).
- Quick tier (install set, mod copy unset): ModHost 36/36, Data 1,332/1,332, Sim 6,073/6,074 (1 skipped). `--no-incremental` build of the solution and the
  Godot head: 0 warnings.

## Not done
- Goal 2 (hosting its model: mesh data, voxeliser CPU path, stepped integrator, per-part aero hook, comparison, harness flight).
- Goal 3 (its flight-data, stability and editor-analysis windows; harness pictures).
- A harness flight of a stock plane with the mod copy (the guard is a config-level change; flight behaviour then equals a craft without the mod) [P].

## Found on the way (corpus, not code)
- `PatchOracle669Tests` (3 quick-tier tests) fail with `PERIAPSIS_MOD_CORPUS` set: the corpus's `ModuleManager.ConfigCache` now lists `Physics.cfg` without the
  leading `/` (`Cache_format_is_as_documented`, which reads only the cache file). The cache was rewritten after plan 1529's snapshot; not caused here.
