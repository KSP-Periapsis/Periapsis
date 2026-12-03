# 1750 task: TweakScale through the native host

Plan: `1750-mod-tweakscale.md`. Branch `mod-tweakscale` (from `origin/experimental-native-modssupport` at 5d517c68). Worktree `C:/tmp/mod-tweakscale`.

## Steps and results

1. **Install copy.** `C:\tmp\mod-tweakscale-install`: a robocopy of the reference install (4,508 files, all present in the copy). TweakScale 2.4.8.9 zip
   downloaded to its own folder and expanded to another; `GameData/TweakScale` and `GameData/999_Scale_Redist.dll` copied in. Deleted at the end.
2. **Probe.** `TweakScaleFromDllTests` (corpus-gated, Install tier): census rows of the four TweakScale DLLs with their denominators. Passes; numbers in the plan.
3. **Forwards.** `UnityModuleForwards.cs` (Assembly-CSharp), `ModAssemblyRewriter.UnityEngineForwards` and `ForwardedType`, `NativeLoadCensus.Present` follows forwards.
   Tests: `UnityEngineForwardTests` (2), and the probe's no-forwarded-name-missing assertion. All three pass.
4. **Compatibility note.** `sim/Docs/ModCompatibilityNotes.cs`, row `TweakScale` (`Not loaded`, plan 1750). `docs/43` table not regenerated (needs the owner's full copy).
5. **Harness.** Not run: no double-precision Godot editor on this machine and no C++ toolchain to build one.

## Checks

- Targeted: `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter "FullyQualifiedName~TweakScaleFromDllTests|FullyQualifiedName~UnityEngineForwardTests"`: 3 passed.
- Build, `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors. `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Quick tier, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: Data 1311 of 1311 passed; ModHost.Native 67 of 67 passed; Sim 6161 of 6163
  (1 skipped, 1 failed). The failure is `LandingPredictionEncounterSkipTests.A_prediction_on_a_star_orbit_costs_next_to_nothing_and_finds_no_landing`, a
  timing assertion (under 5 ms a call; measured 5.93 ms in the full run and 9.48 ms alone, on a machine running dozens of other dotnet processes).
  This branch changes no code under `sim/` (`git diff origin/experimental-native-modssupport -- sim` is the one docs file). The test was not run on the base
  branch, so whether it fails there too is not known.
- Not run: the other native-host corpus tests. They skip on this copy (they need DMagic, Near Future and the rest). The rewriter change now points any
  `UnityEngine.<listed name>` reference of any DLL at the forwards, so the owner's full corpus census (`ModLoadCensusTests`, `PERIAPSIS_MOD_CORPUS` on
  `KSP-modtest`) should be run before merging to main; it was not run here.
