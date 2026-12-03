# 1928: TweakScale's launch coroutines find a prefab for every loaded part

**Status:** branch `1928-tweakscale-launch-coroutines` (from `origin/experimental-native-modssupport`, `61ef05e3`). Fix committed on the branch, not pushed.

## 1. Problem

A full-mods `-harness launch` still logged four TweakScale coroutine NullReferenceExceptions (plans 1908, 1913): `TweakScale.PrefabDryCostWriter.WriteDryCost` and the Waterfall, FS and KIAS `SanityCheck` coroutines. Each walks `PartLoader.LoadedPartsList` from its first frame and reads `AvailablePart.partPrefab`, which is null for every part until the native host builds that part's prefab at its first spawn (`NativePartHost.PrefabOf`). The original game gives every part a prefab while it loads.

Plans 1913 and 1915 tried building every prefab at load. The full build (1913 a1) cost about 120 s of load, and the load-time module variants cost 200 s or more. Plan 1923 fixed the module-add flags bug in `PrefabOf` (commit `400e01c0`), but that does not make a load-time build cheap.

## 2. Member reads (IL, not source)

Read with `docs/analysis-tools/modil` (method bodies from metadata, no decompiler) over `TweakScale/Plugins/Scale.dll` and the three companion DLLs.

All four coroutines read the same members:

- `PartLoader.LoadedPartsList` and its `Count`.
- `AvailablePart.partPrefab`, as a null test (wait loop, then read), and `AvailablePart.name` and `title` for logs.
- `Part.get_Modules` on the prefab, then `PartModuleList.Contains("TweakScale")` (or the companion's module name) for the gate.

Only when that gate is true does a walk read more: `Part.partInfo`, `Part.partName`, `Part.CrewCapacity`, `AvailablePart.partUrl`, `partConfig`, `GetModule<TweakScale>(0)`, and `Part.RemoveModule`. A prefab with no modules never reaches those reads.

The wait loop logs `Timeout waiting for {name}.prefab.Modules!!` and then falls into the read on the null `partPrefab`. That is the baseline's `Timeout waiting for B9_Adapter_C125.prefab.Modules` followed by the NRE.

## 3. Fix

`modhost/Runtime/NativeWorld.cs` (in `NativePartHost`): `BuildLightPrefabs(world)` gives every `AvailablePart` of the loader's list that has no prefab a light prefab. A light prefab is a `Part` with its `partName`, its `partInfo` set to the entry (as the original's prefab has it), and `avail.partPrefab` set to it. It has no modules, model or collider, and it adds no list entry. The static set `LightPrefabs` and `IsLightPrefab(part)` mark them.

`modhost/Runtime/NativeModuleProvider.cs`:

- `EnsureWorld` calls `NativePartHost.BuildLightPrefabs(_world)` before the "instantly" addons start (before their coroutines' first frame).
- `DebugAddKisItems` treats a light prefab as not yet built, so its debug path still builds the item's full prefab.

A full prefab replaces its entry's light one at the first spawn, because `PrefabOf` already sets `known.partPrefab` to the new full prefab.

Why the walks write nothing: with no TweakScale or companion module on a light prefab, each walk only counts the part (unscalable or not-checked) and logs an info summary. Their writes (`OriginalCrewCapacity`, `RemoveModule`) run only for parts that have the module, so none happen. In the baseline, the walks threw on the first part, so they also wrote nothing. The fix therefore leaves the set of side effects where it was.

## 4. Measurement

Harness: `-harness launch`, install `KSP-modtest` (read only), the 60-entry mod list of plan 1891, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` set to the same list, `PERIAPSIS_HARNESS_STALL_S=600`, fresh `-saves` and `-content-settings` per run, runs under `C:\tmp\p1928-runs`, one at a time. Godot with `--max-fps 30 --audio-driver Dummy --log-file`. Base and branch alternated: base 1, branch 1, base 2, branch 2.

| run | wall (s) | digest total | TweakScale NRE sites | light prefab line |
|---|---|---|---|---|
| base 1 | 290.3 | 4 | 4 (`Timeout ... prefab.Modules`, then NRE in each walk) | none |
| branch 1 | 307.6 | 0 | 0 | `1435 of 1435 loaded parts, 138 ms` |
| base 2 | 256.9 | 4 | 4 | none |
| branch 2 | 239.9 | 0 | 0 | `1435 of 1435 loaded parts, 129 ms` |

Means: base 273.6 s, branch 273.8 s, so the branch is within +20 % (about +0.1 %). The spread between runs of one build is about 50 s, which is the shared-machine noise plan 1487 described; the wall time is the whole process, not the load phase alone, so it is a coarse measure.

The one `TweakScale ERROR` line left in each branch run (and in each base run) is `Could not check the presense of TweakScale Companion ... Cannot dynamically create an instance of type 'KSPe.Util.AddOnVersionCheck'`. It is not from this change and is present in base too. It is not in the digest.

The goal counted TweakScale sites 0, no new sites, and load within +20 %: met. The digest's "other" entries were not present in any run.

## 5. Not done

- The 1913 a1 and a8 variants (full or module-loaded prefabs at load) were not re-measured after 1923. The light prefab meets the goal at 0.13 s, so the costlier builds were not needed.
- The light prefab has no resources, mass or attach nodes. Only the four coroutines' reads were answered. Any other mod that reads `partPrefab` of an entry before its first spawn now sees a prefab with no modules, where it used to see null. The repository has no such reader in the core. The harness runs above show no new error from a mod reading it.
- The walks' real effects (setting `OriginalCrewCapacity` on prefab TweakScale modules, removing a companion module that fails its check) do not run. They did not run in the baseline either.

## 6. Tests

- Install-tier: `modhost/Tests/TweakScaleFromDllTests.cs` `Every_loaded_part_has_a_prefab_once_the_world_is_made_and_a_light_one_has_no_module` (run with `PERIAPSIS_MOD_CORPUS` set to the install root).
- Quick tier and build results: see the commit's hand-back.
