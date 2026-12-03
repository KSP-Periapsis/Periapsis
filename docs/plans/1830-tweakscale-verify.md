# Plan 1830: verification of the TweakScale B9 rescale (1826 vs 1828)

Status: verification only, no code change. Branch `1830-tweakscale-verify` (from `1826-tweakscale-rescale`, 2a4e7789). Not pushed, not merged.

## Question

Plan 1826 reported that `editor-part-mods -mods-tweakscale` with `PERIAPSIS_TWEAKSCALE_PART=B9_Adapter_SM1`, value 2.5, gives slider 2.5,
draft mass 0.248 t, the same after reload. Plan 1828's run on the same code read slider 1.25 and mass 0.031 t after the set. Which is true, and why do they differ?

## Method

- Fresh `dotnet build godot/Periapsis.Godot.csproj --no-incremental` in the worktree `C:\tmp\p1830-ts` (0 warnings, 0 errors).
- Harness: `-harness editor-part-mods -mods-tweakscale`, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_TWEAKSCALE_PART=B9_Adapter_SM1`,
  `PERIAPSIS_TWEAKSCALE_VALUE=2.5`, `-install` = `<modtest-install>`, fresh `-saves`, `-content-settings`, `-game-settings`
  and `TEMP`/`TMP` per run (so the `periapsis-modhost-rewritten` cache is per run). Godot launched with `--log-file`, `--max-fps 30`, `--audio-driver Dummy`.
- The log of every run shows the Godot assembly from the worktree and the Scale.dll copies from that run's own temp folder (no stale cache).
- Two mod lists. The first (`-mods` = the 51 non-stock folders) leaves out the two loose DLL files of GameData, `ModuleManager.4.2.3.dll`
  and `999_Scale_Redist.dll`. The second (`mods2`) includes them (53 entries): the list the coordinator asked for.
- Each run's launch stalls after its checkpoint (`harness-tweakscale-checkpoint.json`, written before the launch), so the runs were stopped there.
  The checkpoint holds all numbers below.

## Results

| Run | List | Slider before | Slider after set | Mass after (t) | Stand-in rescaleFactor after | Slider reloaded | Mass reloaded (t) | Prefab modules (B9) | MM loaded | Redist loaded | `ScalingFactor` MissingMethod on set |
|---|---|---|---|---|---|---|---|---|---|---|---|
| old 1 | 51 folders | 1.25 | 2.5 | 0.248 | 2.5 | 2.5 | 0.248 | 3 | no | no | no |
| old 2 | 51 folders | 1.25 | 2.5 | 0.248 | 2.5 | 2.5 | 0.248 | 3 | no | no | no |
| old 3 | 51 folders | 1.25 | 2.5 | 0.248 | 2.5 | 2.5 | 0.248 | 3 | no | no | no |
| mods2 1 | 53 entries | 1.25 | 1.25 | 0.031 | 1.25 | 1.25 | 0.031 | 6 | yes | yes | yes |
| mods2 2 | 53 entries | 1.25 | 1.25 | 0.031 | 1.25 | 1.25 | 0.031 | 6 | yes | yes | yes |
| mods2 3 | 53 entries | 1.25 | 1.25 | 0.031 | 1.25 | 1.25 | 0.031 | 6 | yes | yes | yes |
| ablation | 52 entries (no redist) | 1.25 | 2.5 | 0.248 | 2.5 | 2.5 | 0.248 | 6 | yes | no | no |

Each run's `sliderCallbacks` shows the TweakScale field with 2 `onFieldChanged` subscribers.

## Cause

Not flakiness: three runs of each list agree to the digit. The two results come from two different mod sets, not from timing or the cache.

1. `ModuleManager.4.2.3.dll` is a loose file in GameData, not a folder. The "all non-stock folders" list leaves it out, so ModuleManager's
   patches do not run and the mods that need it (Kopernicus and others) are not loaded. With it, B9's prefab carries 6 modules instead of 3.
   This alone does not break the slider (ablation: 2.5 with MM and no redist).
2. `999_Scale_Redist.dll` is a second copy of the Scale library (its own assembly, `Scale_Redist`, next to `Scale.dll`). With it in the
   set, the slider change reaches `TweakScale.TweakScale.OnTweakScaleChanged` -> `StandardPartScaler.ScalePartModelTransform`, which calls
   `TweakScale.TweakScale.get_ScalingFactor()` and gets `MissingMethodException`. The scale aborts: the module's `currentScale` stays 1.25,
   the stand-in's rescale stays 1.25, the draft mass stays 0.031 t, and the slider reads 1.25 (`NativeModuleProvider.EditorSetField`
   catches it and logs it as a warning). The ablation shows the redist copy is the trigger.

So 1826's numbers hold for the 51-folder set (no ModuleManager file, no redist). A run whose set includes the two loose DLLs (as 1828's
apparently did; its list is not recorded here) reads slider 1.25 and mass 0.031 t. Both are right for their set; neither is a timing bug.

## Not fixed in code

No code changed. The failure is a duplicate Scale library in the install, and the loader loads both copies as the install lists them; whether
the loader should refuse a second copy is a design question, not a fix for this plan. Next step if wanted: decide what a player with
`999_Scale_Redist.dll` should get (the redist removed from the set, or the duplicate Scale types de-duplicated by the loader).

## Harness note

The 51-folder list (`-mods`) the harness scenario receives must include file entries that are mods (`ModuleManager.4.2.3.dll`,
`999_Scale_Redist.dll`); `ls -d */` lists only folders and missed them. The mods2 list: 51 folders + the two DLLs.
