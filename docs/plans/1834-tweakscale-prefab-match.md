# 1834: TweakScale's prefab match and setup NullReferenceExceptions

**Status:** on branch `1834-tweakscale-prefab-match` (based on `1833-texloader-geometry`). Committed, not pushed, not merged.

Continues plan 1833 (`docs/plans/1833-texloader-geometry.md`, section 2), which left the `IsPartMatchesPrefab` group open.

## Problem

In plan 1833's run (`-harness launch`, native host, every non-stock GameData entry) TweakScale threw a `NullReferenceException` in
`IsPartMatchesPrefab` (called from `ExecuteMyUpgradePipeline` <- `OnLoad`), in `UpdateFirst` (`near get_IsScaled`), and in `SetupPrefab`
(`near Func<UrlConfig,bool>::.ctor`). Plan 1833 listed the stand-in members it could not pin.

## Cause (found by reading TweakScale's `Scale.cs` and `ScaleType.cs`, and by a temporary probe)

Source: TweakScale master, `Source/Scale/Scale.cs` (public, read for call sites only).

- `IsPartMatchesPrefab` reads `this.part.partInfo.partPrefab.Modules.GetModule<TweakScale>(0)` and then `prefab.ScaleType.Name`. Two stand-in
  faults give the same null: (a) `PartModuleList.GetModule<T>(int)` returned the list's index-`n` module **if it was a `T`**, not the `n`-th module
  **of type `T`**. A part whose first listed module is another class (B9's `ModuleB9PartSwitch`) gave null. (b) The prefab's `TweakScale`
  had no `ScaleType`, because its `SetupPrefab` threw first (see c).
- `SetupPrefab` finds the part's config by `GameDatabase.GetConfigs("PART").FirstOrDefault(c => c.name.Replace('_', '.') == part.name).config`.
  The stand-in named the prefab and instance game objects with the config name **as written**. For a name with underscores (`Decoupler_2`,
  `Rockomax16_BW`, `ksp_r_largeBatteryPack`, `liquidEngine2-2_v2`, `B9_Adapter_SM1`) no config matched, the lookup returned null, `.config`
  threw, and the prefab's `ScaleType` stayed null. Probe (temporary, in `PrefabOf`/`Create`, reverted): `cfgMatches=[]` for exactly those names,
  and `prefab ... ownScaleType=null` on each. Plan 1822 (`fa897df1`, on another branch) found the same cause for B9 parts; it is not in this
  branch's base.
- `UpdateFirst` (75 + 4 + 2 + 1 in the digest, `near get_IsScaled`): a part whose `OnLoad` aborted kept its saved scale (`IsScaled` true) but
  never created its `scaler`, so `this.scaler.FirstUpdate()` threw. It falls with the `IsPartMatchesPrefab` fault.
- `SetupFromConfig` (plan 1828's stack, `Setup` <- `OnAwake`): it reads `scaleType.*` of the prefab's `ScaleType`. Null there, as above. Not
  reproduced in this plan's launch run (0 in both runs); see Open.

Ruled out in this plan: the `Fields[...]` lookups (`active`, `available`, `availabilityStatus`, `tweakScale`, `tweakName`, which exist on the
module and carry their `UI_` attributes); `AvailablePart.partPrefab` (set before `Load`).

## Fix

1. `modhost/Stubs/Assembly-CSharp/PartModule.cs`, `PartModuleList.GetModule<T>(int)`: the `index`-th module **of type `T`**, in list order (null
   when there are not that many). Same change as plan 1826 (`2a4e7789`), which is on another branch.
2. `modhost/Runtime/NativeWorld.cs`, `NativePartHost.GameObjectNameOf(configName)` (`configName.Replace('_', '.')`), used for the game object of
   the prefab (`PrefabOf`) and of each instance (`Create`). Same change as plan 1822 (`fa897df1`). `partInfo.name` and the prefab
   dictionary key keep the config name. A name without underscores is unchanged.

## Tests

`modhost/Tests/PartModuleLookupTests.cs` (new):
- `GetModule_by_index_counts_the_modules_of_that_type_not_the_part_list`
- `GetModule_by_index_is_null_when_no_module_has_that_type`
- `Game_object_name_reads_underscores_as_dots` (theory: `B9_Adapter_SM1`, `Decoupler_2`, `fuelTank`, `radialDecoupler1-2`)
- `Tweak_scale_config_lookup_finds_the_config_of_a_game_object` (theory: the TweakScale lookup finds the config for each game object name)

## Measurements

Harness `-harness launch`, native host (`PERIAPSIS_MODHOST_NATIVE=1`), `-mods` and `PERIAPSIS_MODHOST_NATIVE_MODS` = every GameData entry of the
modtest install except `Squad` (58 folders, loose DLLs included), `-mod-log info`, `--max-fps 30 --audio-driver Dummy`, fresh `-saves`. The
install was used in place (not copied). Counts are the run's `modExceptions` digest (`x N` lines).

| NullReferenceException | before (base `e082796f`) | after (this plan) |
|---|---|---|
| `TweakScale.IsPartMatchesPrefab` | 20 (digest `x20`; the tick-done line also says 22) | **0** |
| `TweakScale.UpdateFirst` (`near get_IsScaled`) | 24 (digest `x24`; plus 75 + 4 + 2 + 1 in the per-tick lines) | **0** |
| `TweakScale.SetupPrefab` (`near Func<UrlConfig,bool>`) | 5 | **0** |
| `TweakScale.OnLoad` (`near SetupPrefab`) | 5 | **0** |
| `TweakScale.SetupFromConfig` | 0 | 0 |
| `TweakScale.PrefabDryCostWriter` coroutine (not in this plan's scope) | 1 | 1 |
| TweakScaleCompanion coroutines (`SanityCheck`, not in scope) | 3 | 3 |
| `modExceptions.total` | **261** | **155** |

Plan 1833 recorded 263 for its after-state; this plan's "before" run, on the same base (`e082796f`), measured 261 (the same set of folders, one run each, so the 2-count difference is run-to-run noise).

Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, `PERIAPSIS_KSP_INSTALL` set to the reference install), three `Passed!` lines, none failing: Data `Passed! 1335`, ModHost.Native `Passed! 145` (136 before this plan, +9 new cases), Sim `Passed! 6188` (1 skipped). Build: `dotnet build godot/Periapsis.Godot.csproj --no-incremental`, 0 warnings, 0 errors.

## Open

- `SetupFromConfig`: plan 1828 saw 20 at a B9 part's `OnAwake` (`Setup` <- `OnAwake`) on a base that had plan 1822 and 1826 but not this
  plan's probe. Not measured here: the `editor-part-mods -mods-tweakscale` run on this base (`PERIAPSIS_TWEAKSCALE_PART=B9_Adapter_SM1`,
  value 2.5) printed a flood of `KerbalEngineer.Editor.BuildOverlayPartInfo.Update` NullReferenceExceptions every frame and did not finish
  in more than 15 minutes, so no digest was written. Re-measure it when that mod's per-frame error is fixed or muted.
- `TweakScale.PrefabDryCostWriter` coroutine and the TweakScaleCompanion `SanityCheck` coroutines: a separate group, not changed here.
- Plan 1833 section 2's remaining part-load NREs (`Restock.ModuleRestockLaunchClamp.LateUpdate`, `Restock.ModuleRestockLinkedMesh.OnStart`,
  `Restock.ModuleRestockLaunchClamp.OnStart`) are not touched.
