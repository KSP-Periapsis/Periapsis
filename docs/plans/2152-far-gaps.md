# Plan 2152: two FAR gaps (CountPixels asset, background coroutine starts)

**Status:** done on branch `2152-far-gaps` (not pushed). **Fixes:** known-bugs entry "FAR: Could not find asset CountPixels in bundle" (plan 2031),
deleted. The "LoadGlobals Collection was modified" entry (plan 2006) is **kept and reworded**: see part 2.

## Part 1: CountPixels

`CountPixels` is a `ComputeShader` (class 72) in `Assets/farshaders_windows.far`. `BundlePrefabs.ResolveLocal` made no object for it, so
`AssetBundle.LoadAsset` returned null and FAR logged "Could not find asset CountPixels in bundle". Change: a `ComputeShader` case in the object
switch makes the existing stand-in (`ComputeShader`, no kernel found, a dispatch does nothing) carrying the object's name.
FAR's `SystemInfo.supportsComputeShaders` stays false, so FAR keeps its shader-based counting path; the harness run counts the warning and any
new FAR exception before and after (Outcome).

## Part 2: one main thread for coroutines (plan 2006, option 2)

`EngineRuntime.StartCoroutine` ran the routine's first step, and added to the routine list, on the calling thread. A start from a pool thread
therefore stepped mod code beside the main thread. Change: the engine remembers the thread that drives it (the last caller of `Tick`,
`StartNow` or `AdvanceRoutinesOf`); a start from any other thread is queued (`ConcurrentQueue`) and made by the main thread at the end of its
next tick (first step included), as a start from an `Update` would be. A queued start counts as pending for the load barrier
(`PeriapsisRoutinesPending`, `PeriapsisRoutinesPendingOf`) and `StopCoroutines` reaches it.

Limit, stated plainly: this does not close the mechanism plan 2006 diagnosed. FAR starts `LoadGlobals` through its own main-thread queue, so
the start already reaches the engine on the main thread; the overlap is between that coroutine and FAR's pool `Task` that refills
`AtmosphericData`, and plan 2008's barrier hold covers only the load. Closing it for the whole session needs the per-mod task tracking
(`RunUnder` per message and per coroutine step, a task allocation each) and the hold kept after the barrier: a change to the per-frame cost of
every mod frame, more than a contained scheduling change. Not done; the known-bugs entry says so.

## Tests

- `ModLoadBarrierTests.A_coroutine_started_from_a_pool_thread_first_steps_on_the_main_thread_at_the_next_frame` (a real second thread starts the
  routine; nothing steps until the main thread ticks; the step threads are the main thread's; pending is true while queued).
- `ModBundleTests.A_compute_shader_in_a_bundle_is_a_named_asset` (mod corpus: FAR's shader bundle).
- Quick tier, FAR/modhost classes with `PERIAPSIS_MOD_CORPUS`, godot build, one `-harness launch` with the standard list.

## Outcome

- Quick tier: three `Passed!` lines (ModHost 664 passed 8 skipped, Data 1395, Sim 6353). Targeted (`PERIAPSIS_MOD_CORPUS` set): `Far*`, `NativeRuntime*`,
  `ModLoad*` 55 of 55, the new `ModBundleTests` test 1 of 1. A whole-project corpus run was stopped after about 20 minutes with no failure printed.
- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.
- `-harness launch`, standard list (60 entries), `PERIAPSIS_MOD_LOG=info`, install copy not used (the modded install read only, saves under a temp
  folder): exit 0. `Could not find asset CountPixels` lines: **0** (2 in plan 2031's run of the same list on the base build; no new baseline run
  was made). `Collection was modified`: 0 (one run, not evidence either way). FAR exceptions: none; FAR's one warning, `Could not find
  SaveUpgradePipeline`, is unchanged and not part of this plan.
- Part 2 closes the generic hole (a start from another thread stepping mod code on that thread) but not plan 2006's case: see the plan above.
