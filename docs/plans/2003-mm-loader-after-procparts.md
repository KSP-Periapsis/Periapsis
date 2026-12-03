# Plan 2003: ModuleManager's loader after the Procedural Parts tests

**Status:** fixed on branch `2003-mm-loader-after-procparts`, committed, not pushed. Closes the open item of plan 2001 (`ModuleManagerLoaderTests`).

## Problem

`ModuleManagerLoaderTests.Module_manager_starts_through_the_layer_and_its_patching_thread_ends_cleanly` passes alone. Run after `ProceduralPartsFromDllTests` in one process (which loads its own `ModuleManager.4.2.3.dll` copy) it fails: ModuleManager logs `Can't find LoadingScreen type. Aborting ModuleManager execution`, so no "Patching started" line.

## Cause

The IL of ModuleManager's `Awake` (IL token scan with `docs/analysis-tools/modil`, `--type ModuleManager.ModuleManager` and `--refs LoadingScreen`) does this:

1. `LoadingScreen.Instance == null` (Unity null check): if so, destroy itself. Otherwise continue.
2. The election (`ElectionAndCheck`) and the rest of the start-up, then the load screen's loaders are read through `LoadingScreen.Instance`.
3. `UnityEngine.Object.FindObjectOfType<LoadingScreen>()`. If it is null: log "Can't find LoadingScreen type. Aborting" and return.

So the abort is step 3, not the election. Step 1 passes because the stand-in's `LoadingScreen` singleton (`modhost/Stubs/Assembly-CSharp/GameLoading.cs`, a static `_instance`) was made by the earlier test's ModuleManager and is never cleared. `EngineRuntime.Reset()` (called by every `NativeWorld`) starts a new world, and its doc comment says the old objects are "dropped without messages", but it did not mark them destroyed. The stale singleton still compares non-null, while `FindObjectsOfType` searches only the new world's objects, so it finds nothing.

The election is not the cause: the abort is reached only after it passes. Two ModuleManager copies share no state, since each copy has its own statics; the shared thing is the stand-in's static `LoadingScreen`, which is process-wide in the stand-in but per-world in a real game.

## Fix (host)

`modhost/Stubs/UnityEngine.CoreModule/EngineRuntime.cs`: `Reset()` first ends the old world (`EndWorld`): its game objects, their components and its behaviours get `Destroyed = true`, with no messages, as before. A destroyed object compares equal to null, so the stale `LoadingScreen` is null in the new world, `Instance` makes one in the new world, and `FindObjectOfType` finds it. This is what a fresh game process has: no load screen from an earlier one.

Nothing special-cases ModuleManager or the test. The alternative of resetting the load screen by name in `NativeWorld` (as plan 1973 does for `EditorLogic.fetch`) would fix this one singleton; ending the world fixes every stand-in static that holds an old object.

**Knock-on (found by the quick tier):** the sun and the sun flare are stand-in statics too. Their fields were set once, by a static initialiser (`Sun.Instance = MakeInstance()`), and `NativeWorld.EnsureSunInstance` re-made a destroyed one with a bare `AddComponent<Sun>()`, which has no light, flare or target. Before this fix the old, complete object survived the reset, so nothing exposed that. Three `KopernicusStandInTests` failed on it. The factories are now public (`Sun.PeriapsisMakeInstance`, `SunFlare.PeriapsisMakeInstance`) and `EnsureSunInstance` builds through them, so a re-made sun is the whole object, as the static initialiser makes it.

**Not changed, watch:** two more stand-in statics are set by a static initialiser and would now be destroyed by a world reset: `HighLogic.fetch` and `EngineersReport.Instance`. Nothing in the quick tier or in the 9 classes below depends on them being alive across worlds; a test that compares them with null after a second world would now see null.

## Verification

Corpus `PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL` = the mod test install (`KSP-modtest`).

| Run | Result |
|---|---|
| The pair: `ModuleManagerLoaderTests` + `ProceduralPartsFromDllTests` | 10 passed, 0 failed (was 9 of 10) |
| `ModuleManagerLoaderTests` alone | 2 passed |
| `ProceduralPartsFromDllTests` alone | 8 passed |
| All ModuleManager-touching classes together (`TweakScaleFromDllTests`, `RestrictedBinaryFormatTests`, `ProceduralPartsFromDllTests`, `ModuleManagerLoaderTests`, `ModWriteOverlayHarnessTests`, `ModLoggedExceptionDigestTests`, `ModLoadCensusTests`, `FerramAerospaceFromDllTests`, `CustomBarnKitFromDllTests`) | 61 passed, 0 failed |
| Quick tier, `Periapsis.ModHost.Native.Tests` (`--filter "Tier!=Install&Tier!=Slow"`) | 422 passed, 0 failed (3 failed before the sun fix, see above) |
| Quick tier, `Periapsis.Data.Tests` and `Periapsis.Sim.Tests` (`Periapsis.sln`) | 1347 passed; 6211 passed (neither references the modhost stand-ins) |
| `dotnet build Periapsis.sln --no-incremental` | 0 warnings, 0 errors |
| `dotnet build godot/Periapsis.Godot.csproj --no-incremental` | 0 warnings, 0 errors |

The other ModHost install-tier classes (all `[ModCorpusFact]` ones) were not run; the orchestrator's full suite covers them, and the reset change touches every ModHost test.

## Not done

- The full suite is the orchestrator's (AGENTS.md).
- Plan 2001's other polluter claims (RasterPropMonitor, TerrainStand) are untouched: this plan only explains and fixes ModuleManager.
