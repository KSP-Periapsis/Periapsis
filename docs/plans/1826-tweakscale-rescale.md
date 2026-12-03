# Plan 1826: TweakScale rescale on the B9 part, and the Firespitter float's owner

Status: done on branch `1826-tweakscale-rescale` (from `1822-tweakscale-b9-float`). Committed on the branch, not pushed, not merged.
Continues plan 1822, whose two open problems are the subject here.

## Problem 1: the B9 slider sets currentScale but mass and rescale stay

Measured with `editor-part-mods -mods-tweakscale`, `PERIAPSIS_TWEAKSCALE_PART=B9_Adapter_SM1`, value 2.5, all 51 non-stock GameData folders
(`-mods`), `PERIAPSIS_MODHOST_NATIVE=1`, `--max-fps 30`, fresh `-saves`.

Before (plan 1822 build, `fa897df1`):

| Point | Mass (draft, t) | Part rescaleFactor | Module tweakScale / currentScale | Slider text |
|---|---|---|---|---|
| placed | 0.031 | 1.25 | 1.25 / 1.25 | Scale: 1.25 |
| after set to 2.5 | 0.031 | 1.25 | 1.25 / 2.5 | Scale: 1.25 |
| reloaded | 0.031 | 1.25 | 1.25 / 2.5 | Scale: 1.25 |

After (this plan):

| Point | Mass (draft, t) | Part rescaleFactor | Module tweakScale / currentScale | Slider text |
|---|---|---|---|---|
| placed | 0.031 | 1.25 | 1.25 / 1.25 | Scale: 1.25 |
| after set to 2.5 | 0.248 | 2.5 | 2.5 / 2.5 | Scale: 2.5 |
| reloaded | 0.248 | 2.5 | 2.5 / 2.5 | Scale: 2.5 |

0.031 x 8 = 0.248: the ratio 2.5/1.25 = 2 cubed, the free-scale `stack` exponent on mass.

Cause. The prefab's `GetModule<TweakScale>(0)` (TweakScale's `IsPartMatchesPrefab`, read on every load of a placed part) indexed the
part's module list, not the modules of that type. The B9 part's first listed module is `ModuleB9PartSwitch`, so the call returned null,
`prefab.ScaleType.Name` threw a NullReferenceException, and the part's load returned before `base.OnLoad`, `Setup(part, status)` and
`RestoreScaleIfNeededAndUpdate` (the stack of the NullReference names `IsPartMatchesPrefab` under `OnLoad`). After the fix the same load
completes and the part comes back at 2.5 with its mass. The stock fuel tank has TweakScale as its first module, so the list index and
the type index agree and it was never hit.

KSP's `GetModule<T>(index)` counts the modules of type T: TweakScale calls it with 0 meaning "its first TweakScale module", and real
TweakScale works on B9 parts, so the stock meaning is per type. The stand-in's `_list[index] as T` was the defect.

Fix: `modhost/Stubs/Assembly-CSharp/PartModule.cs`, `PartModuleList.GetModule<T>(int)`, now returns the index-th module of type T in list
order (null for a negative or too large index). Test: `modhost/Tests/PartModuleWakeTests.cs`,
`GetModule_by_index_counts_the_modules_of_that_type` (a module of another type first, then two of T).

Still open (not traced in this plan): `TweakScale.Setup` at a B9 part's `OnAwake` still throws in `SetupFromConfig` (one NullReference
per placed B9 part, in the log). The scale path no longer depends on it: the load's `Setup(part, status)` completes and the rescale
applies. Plan 1822's B9 NRE count was 27 (most from other mods); this plan's runs show 15 NullReference lines in total.

## Problem 2: Firespitter FSfloatStrut, the companion's TweakScale lookup

The owner check is the `shipOwners` probe (plan 1822). In this build, FSfloatStrut's modules are listed on the part they belong to:

```
FSfloatStrut instance 61213317: modules 3, TweakScale listed True
 FSbuoyancy on part this (FSfloatStrut)
 TweakScaleCompanion.FS.Buoyancy.TweakScalerFSbuoyancy on part this (FSfloatStrut)
 TweakScale.TweakScale on part this (FSfloatStrut)
```

So `PartModuleAdding.PendingPart` did not give a module the wrong owner here, and it is not changed. Plan 1821's `AddOnce` in
`PartModule.Awake` (a module is listed before its `OnAwake`) is what the companion's lookup needed; the lookup now finds the module.
The integrator's type (`Implementation.tweakscale`) is the same `Scale.dll` type as the module (`same as module type: True`). The
run's log has no "TweakScale not found" line and no exception from the companion.

The slider now works on this part too:

| Point | Slider text | Mass after (draft, t) |
|---|---|---|
| placed (default 0.9) | Scale: 0.9 | not recorded |
| after set to 2.5 | Scale: 2.5 | 0.107 |
| reloaded | Scale: 2.5 | 0.107 |

Not measured: the FSfloatStrut numbers on the plan 1822 build (its "before" was not run), so no before-mass is given.

## Change

- `modhost/Stubs/Assembly-CSharp/PartModule.cs`: `GetModule<T>(int index)` counts modules of type T.
- `modhost/Tests/PartModuleWakeTests.cs`: one test for the per-type index.
- `modhost/Runtime/ModStateProbe.cs`: `EditorTweakScaleState()` (the scaler class, `ScaleType`, `is_duplicate`, `active`, `available`,
  `enabled`, `IsScaled`, tweakScale/currentScale/defaultScale, and the prefab's module at index 0 with the prefab TweakScale's index).
- `godot/Scripts/Harness/Editor/EditorCheck.TweakScale.cs`: the report adds `tweakScaleStateBefore` and `tweakScaleStateAfter`.

## Verification

- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors (after the stub and probe changes).
- `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter PartModuleWakeTests`: Passed 2 of 2.
- Quick tier: see the commit message and the hand-back for the `Passed!` lines.
- Harness, B9_Adapter_SM1 before and after: `/c/tmp/p1826-b9base` and `/c/tmp/p1826-b9fix` (the run folders are deleted at the end).
- Harness, FSfloatStrut: `/c/tmp/p1826-fs`.
