# 1923: TweakScale's ScaleType null in the editor run (fixed in the prefab's build)

Branch `1923-tweakscale-scaletype-null`, from `origin/experimental-native-modssupport` (85a765d9). Committed locally, not pushed.

## Problem

Plan 1917's MechJeb ascent run (`editor-part-mods -mods-flight-computers -mods-autopilot ascent`) logged 17 TweakScale NullReferenceExceptions
at `TweakScale.SetupFromConfig`, one per scaled part, and plan 1922's base run of the same kind logged 18 `Scaletype==null!` lines. The brief said
the module's `part` was null; the logs show it is not.

## What the IL says (`Scale.dll`, read with a scratch method-body lister outside the repo, not decompiled source)

- `SetupFromConfig(ScaleType scaleType, UpgradePipelineStatus status)`: if `this.ScaleType` is null it logs `Scaletype==null! part={0}`, where
  `part` is `PartModule.get_part()` (non-null: the log prints its name). It then reads `scaleType.IsFreeScale` (offset 0x2E). So the null is the
  *argument*, not the part. The NRE is at that `ldfld` (the fault-site report names `ScaleType.IsFreeScale` among its candidates).
- The argument comes from `Setup(Part, UpgradePipelineStatus)`: `this.ScaleType = this.part.partInfo.partPrefab.Modules["TweakScale"].ScaleType`,
  then `SetupFromConfig(this.ScaleType, status)`. So a flight/editor instance takes its ScaleType from its **prefab's** TweakScale module.
- The prefab's module gets its ScaleType in `SetupPrefab`, which runs from `OnLoad` while the part has no `partInfo`.
- `OnAwake` calls `Setup(this.part, null)` when `LoadedSceneIsEditor` is true.

## Cause (from the stack, not guessed)

The fault log (plan 1922 base, `godot.log`) has the NRE's stack: `SetupFromConfig` <- `Setup` <- `OnAwake` <- `PartModule.Awake` <- `Part.AddModule(Type, string)`
<- `NativePartHost.AddModules` <- **`NativePartHost.PrefabOf`** <- `NativePartHost.Create` <- `DescribePart` <- the editor's craft load.

So the NRE happens while the **prefab's** modules are added, in the editor scene. `PrefabOf` added the modules under the editor's flags (`LoadedSceneIsEditor` true),
and only afterwards switched to the loading scene's flags for their `OnLoad`. The original's loader adds the prefab's modules in the loading scene. Under
the editor flag the prefab's `OnAwake` called `Setup` before `SetupPrefab` (which runs later, in `OnLoad`) had set the prefab's ScaleType, so
`SetupFromConfig(null)` threw. One NRE per part built in an editor scene.

## Change

`modhost/Runtime/NativeWorld.cs`, `NativePartHost.PrefabOf`: the loading-scene flags (`LoadedScene = LOADING`, `LoadedSceneIsFlight`, `LoadedSceneIsEditor`,
`LoadedSceneIsGame` false) are set before `AddModules`, and restored in the `finally` that already wrapped the `OnLoad` loop. `part.partInfo` is still
set during `AddModules` and cleared before the loop, as before. Nothing else in the prefab build changes.

## Test

`modhost/Tests/TweakScaleFromDllTests.cs`: `Prefab_of_a_scaled_part_is_built_without_a_setup_in_the_editor_scene` (install-tier, skipped without
`PERIAPSIS_MOD_CORPUS`). It sets `LoadedSceneIsEditor` true, builds `fuelTank` through `ExternalModules.PartScale`, and asserts the runtime log holds no
`SetupFromConfig` or `Scaletype==null` text. Passes alone (1 of 1).

## Harness (C:/tmp/p1923-runs, one folder per run, fresh saves and settings)

Same mod list as plan 1891 (60 entries), `PERIAPSIS_MODHOST_NATIVE=1`, `--max-fps 30 --audio-driver Dummy`, install `KSP-modtest` (read only in intent).

| run | TweakScale `Scaletype==null` lines | TweakScale NRE groups | other digest entries |
|---|---|---|---|
| base (plan 1922 base log, same mod list, MechJeb ascent-type editor run) | 18 | 18 | Kopernicus, MechJeb, KSPCommunityFixes groups as in 1917 |
| after (ascent, `-ascent-until 12400`) | **0** | **0** | digest `modExceptions` 7 in the final sample; groups: Kopernicus `StarLightSwitcher` x3, `ShadowMan.Init` x2, IOException x1, KSPCommunityFixes x1 |
| after (launch, `-harness launch`) | **0** | 4 coroutine NREs remain | digest total 4: `PrefabDryCostWriter.WriteDryCost` and the Waterfall, FS, KIAS `SanityCheck` coroutines |

The ascent digest had one transient group in its first sample (MechJeb `MechJebModuleStageStats.RunSimulation` in `DrawGUI`, x3, 10 total) that is absent
from the final sample (7). It is not a TweakScale site; it is noted here because it is a site the base run of plan 1917 did not show.

The four launch coroutine NREs (`PrefabDryCostWriter`, the three companions' `SanityCheck`s) are the plan 1908/1913 cause: their coroutines walk
`PartLoader.LoadedPartsList` from the first frame, before any prefab exists. This fix does not change them; they are not the `ScaleType` null.

## Not verified

- The targeted TweakScale test class (`TweakScaleFromDllTests`) fails as a class on this machine: `CorpusGuard` reports the mod corpus changed during
  the run, because the harness runs wrote `GameData/MechJeb2/Plugins/PluginData/MechJeb2/mechjeb_settings_*.cfg` into the shared `KSP-modtest` install.
  The new test passes alone. The other tests of that class were not run against an unchanged install.
- The new test was not run against the pre-fix code (no negative control). The stack in the base log is the evidence that it would fail there.

## Open

- The four launch coroutine NREs (plan 1913 section 6 item 1 territory): the coroutine should wait until `PartLoader` has prefabs, or the prefab build
  should happen earlier. Not in this plan.
- The shared `KSP-modtest` install is written to by the MechJeb settings of every harness run (the guard above). Runs should use a copy of the install.
