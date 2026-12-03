# Task 2152: two FAR gaps

Plan: `docs/plans/2152-far-gaps.md`.

1. `modhost/Runtime/BundlePrefabs.cs`: `ComputeShader` case in `ResolveLocal`.
2. `modhost/Stubs/UnityEngine.CoreModule/EngineRuntime.cs`: main-thread identity, queue for coroutines started from other threads, drained at the
   end of `RunTick`; pending checks and `StopCoroutines` include the queue.
3. Tests as in the plan; run the quick tier, the FAR and modhost classes with `PERIAPSIS_MOD_CORPUS`, build `godot/` (0 warnings).
4. Harness: `-harness launch`, standard list, count `CountPixels` lines and FAR exceptions.
5. Docs: known-bugs (delete the CountPixels entry, reword the 2006 one), FAR row in `sim/Docs/ModCompatibilityNotes.cs`, regenerate `docs/43-mod-compatibility.md`.
