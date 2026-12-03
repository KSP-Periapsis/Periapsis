# 1973: modhost world-state leak (a second native world in one process)

**Status:** fixed on branch `1973-modhost-world-state-leak` (from `origin/experimental-native-modssupport`), committed, not pushed. Follows plan 1971, which recorded the order dependence of `TweakScaleFromDllTests` (3 of 11 failing after `Tank_set_to_2_5_holds_eight_times_its_stock_fuel`) and of `EditorShipTests`.

## Goal

A new native world (`NativeWorld`) started in a process that already ran one must give what a fresh process gives. Find the state one world leaves for the next, fix the parts that are ours, and leave the mods' own statics alone.

## Method

A temporary probe test (removed before the commit) built two worlds in one process, with the failing test's work in each:

1. World A: a stock `fuelTank` set to 2.5, then `PartScale`.
2. Snapshot every non-value static field of the stand-in and runtime assemblies (`Assembly-CSharp`, `UnityEngine.*`, `Periapsis.ModHost.Native`, `Periapsis.Sim`, `Periapsis.Data`).
3. World B: a new provider, the same work. Snapshot again.
4. List the fields that still hold the same object reference in world B: state that the world's construction did not replace.
5. Print world B's log lines (exceptions, warnings, TweakScale's own lines).

Reproduction: world B gave `scaled mass 0,25 ratio 1` (world A: `2, ratio 2`). Run alone, world B is correct.

## Causes found

### 1. The PluginData library list is process-wide (the cause of the TweakScale failures)

World B's log, before the fix:

    [TweakScale] ERROR: The Assembly Scale.PartDB.19x is already loaded!
    System.MissingMethodException: Constructor on type 'TweakScale.PartDB.StandardPartScaler' not found.

TweakScale checks "is my library already loaded?" through `AppDomain.GetAssemblies()`. Our `System.AppDomain` shim (`modhost/Stubs/FrameworkShims/AppDomain.cs`) lists a `PluginData` DLL only once a mod has loaded it. The list of such DLLs (`ModLoadedPluginData`) is static and was never cleared, so world B listed world A's copy and TweakScale refused to load its own.

Fixing that alone was not enough. `NativeModLoadContext.LoadHidden` loaded the `PluginData` DLLs into the **default** load context and cached them there (`HiddenInDefault`). A default-context copy outlives its world, and it was compiled against world A's copies of the mod DLLs it names (`Scale`). World B then built its scalers from the old types: `Constructor on type 'TweakScale.PartDB.StandardPartScaler' not found`.

Checked and ruled out along the way: a fresh default-context copy per world (still failed, because the shim still listed the old one); the same DLLs' static fields (`Scale.PartDB.*` holds no object state).

### 2. The editor singleton outlives the world (EditorShipTests)

`EditorLogic.fetch` (with its `ship`, the previous world's craft) is not reset by `NativeWorld`: the probe found it the same object in world B. Every reader of it is null-safe (`RootPart`, `FlightComputers`, `MechJebStateProbe`), and the stand-ins create it when an editor scene or a supplied craft needs it. The reset is kept; no failing run of `EditorShipTests` after `TweakScaleFromDllTests` was reproduced here (both classes passed in every order tried), so this is a fix by inspection, not by a measured failure.

### Not the cause (measured)

- `GameDatabase._instance`, `HighLogic.CurrentGame` and `EditorLogic.fetch` cleared before world B: TweakScale still failed (probe run with those three reset). `EditorLogic.fetch` alone was then cleared in the fix.
- Mods' own statics: the `Scale.PartDB.*` DLLs hold none. `Scale.dll` and `KSPe.Light.TweakScale.dll` are loaded per world, so the mods' statics start fresh in each world already. Nothing was reset inside a mod.

### Left open (not measured)

- `Harmony` (`modhost/Stubs/0Harmony/Harmony.cs`): `Records` is static and keeps every patch record of every world. A second world's `PatchAll` adds duplicates, and a cached assembly whose `PatchAll` already ran adds none. Clearing the list would drop the records of those cached assemblies, so it is not a plain reset; a per-world record keyed by the loaded assembly is the right fix. Only the stand-in patch points (`PeriapsisRunPrefixes`) read the list. No test shows an effect.
- Our leak-only statics that are per-process by design and hold no world data: `ModelObjectVisibility._hooked`, `NativeBodySources._installed` (one-time hooks whose delegates have no world reference).

## Fixes

- `modhost/Stubs/FrameworkShims/AppDomain.cs`:
  - `PeriapsisResetLoadedPluginData()` clears `ModLoadedPluginData`.
  - `Load(name)` answers first from the caller's own load context, so a world gets its own copy of a library, not an older world's (the older contexts are not collectible, so they stay listed).
- `modhost/Stubs/Assembly-CSharp/ShimForwards.cs`: `Periapsis.ModHost.Native.Shims.ShimHostState.ResetForWorld()` forwards the reset (the runtime project cannot name the shim type; this assembly can, through the `shims` alias).
- `modhost/Runtime/NativeModLoader.cs`: `LoadHidden` loads a `PluginData` DLL into the world's own context (`LoadMod`). `HiddenInDefault` and `DefaultCopyOf` are removed.
- `modhost/Runtime/NativeWorld.cs` (constructor): `EditorLogic.fetch = null` and `ShimHostState.ResetForWorld()`, after `GameHooks.Reset()`.
- `modhost/Tests/TweakScaleFromDllTests.cs`: `Second_world_scales_the_tank_like_the_first` builds two worlds in a row and checks that the second gives the first world's ratio (2), mass (8x stock), resources, and no `already loaded` or `MissingMethodException` line.

Scope of the loader change: `PluginData` DLLs occur only in the TweakScale family in the corpus (`TweakScale`, `TweakScaleCompanion`). The other corpus mods load no `PluginData` library.

## Results

`PERIAPSIS_MOD_CORPUS=<corpus> dotnet test modhost/Tests --filter "FullyQualifiedName~TweakScaleFromDllTests|FullyQualifiedName~EditorShipTests"`:

| | Failed | Passed | Total |
|---|---|---|---|
| Before (no change) | 3 (all `TweakScaleFromDllTests`) | 13 | 16 |
| After | 0 | 17 | 17 (the new two-world test is the 17th) |

Build: `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors.

Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): the three `Passed!` lines are in the hand-back.

Plan 1816's `PluginDataDllsTests.A_PluginData_DLL_is_loaded_once_and_the_mods_own_load_of_the_file_gets_that_copy` asserted that a second load and the mod's own `Assembly.LoadFrom` return the default context's copy. That is the behaviour this plan removes. It is now `A_PluginData_DLL_is_loaded_once_per_world_from_its_own_file`: one copy per world, and a second world gets its own copy. Its cleanup also tolerates a library the process still holds (`UnauthorizedAccessException`).

## Next steps

- Harmony records per world (see "Left open").
- A full corpus run (plan 1969 measured 43 of 567 failing) to confirm the loader change does not move the other classes.
