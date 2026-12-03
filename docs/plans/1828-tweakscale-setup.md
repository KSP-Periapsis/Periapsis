# Plan 1828: TweakScale Setup at a B9 part's OnAwake, and SCANsat after the GetModule<T>(index) change

Status: investigation only, on branch `1828-tweakscale-setup` (from `1826-tweakscale-rescale`). No fix landed: the null member was not isolated.
Continues plan 1826, whose "Still open" paragraph is this problem.

## Problem 1: SetupFromConfig NullReferenceException at a B9 part's OnAwake

Baseline, `editor-part-mods -mods-tweakscale` with `PERIAPSIS_TWEAKSCALE_PART=B9_Adapter_SM1`, `PERIAPSIS_TWEAKSCALE_VALUE=2.5`, all
51 non-stock GameData folders (`-mods`, `PERIAPSIS_MODHOST_NATIVE=1`), `--max-fps 30`, fresh `-saves`:

- The NullReferenceException count in the run log is 20 (before) and 20 (after a temporary diagnostic; see below). Each TweakScale one has
  the stack `TweakScale.TweakScale.SetupFromConfig(ScaleType, UpgradePipelineStatus)` <- `Setup(Part, UpgradePipelineStatus)` <-
  `OnAwake()` <- `PartModule.Awake()`. Only one TweakScale NRE appears in the run's stack-top list; the rest are from other mods.
- The run completes the editor's reload check, but the scale does not take: the slider reads 1.25 after the set (`sliderValueAfter`
  1.25), the mass stays 0.031 t and `keptAfter` reports the module at `currentScale=1.25`. Plan 1826's measured after-state (2.5, mass 0.248)
  was not reproduced in this run; the cause is not traced here.

What was ruled out:

- A missing field. The stand-in's `PeriapsisMiss` listener (the `Fields[name]` miss path) was wired to the mod log for one run (as Error
  lines, so Boot prints them). No `DIAGMISS` line appeared, so `Fields["guiScaleValue"]` and `Fields["guiScaleNameIndex"]` are found.
  The temporary wiring was removed again; this plan commits no code change.
- The prefab's module lookup by name. The TweakScale source (TweakScale/TweakScale master, `Scale.cs`) says `OnLoad` calls `SetupPrefab`
  only when `part.partInfo` is null, which is the stand-in's prefab path (`NativeWorld.PrefabOf`). The 1826 probe prints a non-null
  `ScaleType` for the prefab's scaler.
- The tech-tree filter. B9's `TechRequired` is empty, so `ScaleFactors` returns the stored array.

Open: which `scaleType` member or inlined callee is null inside `SetupFromConfig`. The DLL has no line numbers in its trace, so the next
step needs one of: a debugger break in the editor run, or a try/catch probe around each statement of `SetupFromConfig` in a copy of the
mod DLL (not in the stand-in). Not done here.

## Problem 2: SCANsat and the per-type GetModule<T>(index)

Plan 1628 added `PartModuleList.GetModule<T>(int)` for SCANsat; plan 1826 changed it to count modules of type T. Call sites were checked in
the repo's SCANsat notes and harness scenarios, not in SCANsat's public source (the search did not return its call sites, and the public
repository could not be read by search). Result of the SCANsat harness run is recorded in the hand-back.

## Verification

- Quick tier and the 0-new-warnings check: see the hand-back.
- No commit of product code: the diagnostic listener was added and removed, the tree matches `1826-tweakscale-rescale` apart from this file.
