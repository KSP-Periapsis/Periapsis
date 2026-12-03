# Plan 1753: TweakScale through the native host, round 2 (the binding and the addons)

Status: partly done. Continues `1750-mod-tweakscale.md`. Branch `mod-tweakscale-2` (from `origin/experimental-native-modssupport`). Target
`experimental-native-modssupport`, never `main`.

## Goal and what this round did

The goal was: a player rescales a part with TweakScale in the editor. Not reached. This round removed the load failure that kept TweakScale's
own addons from starting and found the step that is still missing.

- **The monolithic engine name.** TweakScale's `Scale.dll` and `KSPe.Light.TweakScale.dll` reference `UnityEngine` (the single-assembly name). The
  loader answered that name with the core stand-in, whose simple name is `UnityEngine.CoreModule`. The runtime rejects that:
  `InvalidOperationException: Resolved assembly's simple name should be the same as of the requested assembly` (surfaced as
  `FileLoadException 0x80131509`). It stopped every type that names the engine, 37 of TweakScale's, and the addon classes with them.
  Fix: `modhost/Stubs/UnityEngine` is an assembly named `UnityEngine` whose `Forwards.cs` type-forwards the 246 public `UnityEngine` types of
  the module stand-ins to them. `NativeModLoadContext.Load` answers the name with that assembly. `StandIns["UnityEngine"]` stays the core stand-in,
  for the census.
  Measured: `TweakScaleFromDllTests.TweakScale_assemblies_load_every_type_through_the_layer` (install copy): the 7 assemblies the loader holds for the
  folder (`KSPe.Light.TweakScale`, `Scale`, `TweakScale.WatchDog` and the four `Scale.PartDB.*` variants) load every type, and the loader's failure
  list has no `0x80131509` entry.
- **The addons start.** Through the layer's loader on the install copy, the `editor-part-mods -mods-tweakscale` diagnostic lists 15 addons from
  TweakScale and KSPe (`TweakScale.TweakScaleRegister`, `TweakScale.ModuleManagerListener`, `TweakScale.GUI.SettingsGui`, `TweakScale.WatchDog.Startup`,
  ...). Before, the list was empty.
- **Not done: the module on the part.** `Scale.dll` attaches `ModuleTweakScale` through the config database (`GameDatabase.GetConfigs("PART")`,
  `ConfigNodeWithSteroids`, `PartLoader.LoadedPartsList`). The native host builds a part's modules from the part definition the data layer reads, and
  nothing carries the addon's change to it. The diagnostic's fuel tank has no module at all after the addons ran (`shipModules: fuelTank: `).
  Without that module there is no scale field in the part window, no rescale, and nothing to save or reload.

## What the ModuleManager check found (and why it is not in the change)

Scale.dll's `ModuleManager` string is a type namespace, not an assembly reference. The holdback rule (`MissingDependencies`) never held
TweakScale back, so ModuleManager was not needed. A loader change that loaded installed dependencies was tried and reverted, because it changed
nothing for TweakScale.

## Census before and after (owner's full copy, `KSP-modtest`, `ModLoadCensusTests`)

Base: `origin/experimental-native-modssupport` at `c97697ff` (plan 1751 on top of 1750). Same corpus copy for both runs (63 DLLs).

| | before | after |
|---|---|---|
| DLLs loaded | 63 of 63 | 63 of 63 |
| types loaded | 7,695 of 7,900 | 7,695 of 7,900 |
| methods compiled | 66,113 of 67,964 | 66,107 of 67,964 |
| stand-in references present | 24,326 of 27,918 | 24,308 of 27,918 |
| distinct missing members | 3,359 | 3,376 |

Per DLL, only two rows move, and no DLL loses a loadable type:

- `KSPSteamCtrlr.dll`: its 22 `0x80131509` method failures are gone; the first failure is now a `TypeLoadException` for
  `Steamworks.ControllerActionSetHandle_t` (a stand-in gap, not a binding error).
- `KSPCommunityFixes.dll`: 6 methods (`ChutePhantomSymmetry` handlers on `GameEvents.onPartDeCoupleNewVesselComplete`, `MuParser` collider reads on
  `Collider.set_isTrigger`) now fail at the member, not at the binding. Its present references drop from 2,045 to 2,028.
- `Kopernicus.dll`: one present reference fewer (1,455 to 1,454).

The 17 new missing members are stand-in gaps that the forwarder now exposes: `Collider.set_isTrigger`, `Joint`/`ConfigurableJoint` accessors,
`Transform.SetPositionAndRotation`, `GameEvents.OnCollisionEnhancerHit`, `GameEvents.onPartDeCoupleNewVesselComplete`, `KSPUtil.PrintModuleName`,
`PartModuleList.IndexOf`. None is a new failure of a mod that worked before; they are the names the stand-ins still lack.

## Tests

- `UnityEngineForwardTests.The_monolithic_engine_name_is_answered_by_an_assembly_of_that_name_that_forwards_to_the_modules` (new).
- `TweakScaleFromDllTests.TweakScale_assemblies_load_every_type_through_the_layer` (new, corpus-gated; install copy).
- `ModLoadCensusTests` on the owner's copy (the census above).

## Not done

- **The rescale.** No `ModuleTweakScale` on a part, so no scale field, no rescale, no mass or size change in the sim, and no save or reload check.
  The next step is the config-database path: make the stand-in `GameDatabase` config and `PartLoader.LoadedPartsList` reach the part definition the
  native host builds parts from, then rescale through the part window.
- **The harness scale check** (fuel tank, 2x, screenshot, save, reload, launch): not run, because the module is not attached.
- **Default folders.** `PERIAPSIS_MODHOST_NATIVE_MODS` still defaults to `DMagicOrbitalScience`. TweakScale is loaded with
  `PERIAPSIS_MODHOST_NATIVE=1 PERIAPSIS_MODHOST_NATIVE_MODS=DMagicOrbitalScience,TweakScale`; it is not made a default, because its addons now run
  (a settings GUI, a toolbar support) without a rescale behind them.
- **The copy.** The install copy (`C:\tmp\mod-ts2-install`) carries the owner's `ModuleManager.4.2.3.dll` and TweakScale's `GameData/TweakScale` and
  `999_Scale_Redist.dll`, but not `ModuleManagerWatchDog` (the copy could not delete it under the shell guard; it is not loaded, as only named folders load).

## Harness

`editor-part-mods -mods-tweakscale` (`godot/Scripts/Harness/Editor/EditorCheck.TweakScale.cs`) places a stock fuel tank and writes the layer's state
into the JSON: `layerOn`, the started addons, the loader's assemblies and failures, and each editor-ship part's modules (`ModStateProbe.EditorShipModules`).
It is a diagnostic, not a scale check. Run (background, `--max-fps 30`, `--audio-driver Dummy`, temp saves and settings):
`-harness editor-part-mods -mods-tweakscale` with `PERIAPSIS_MODHOST_NATIVE=1 PERIAPSIS_MODHOST_NATIVE_MODS=DMagicOrbitalScience,TweakScale`.
