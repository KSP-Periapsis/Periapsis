# 2006: FAR's LoadGlobals throws "Collection was modified" (intermittent)

**Status: diagnosed, not fixed.** No host change is committed. The mechanism is traced to FAR's own settings load running on a
pool thread while its main-thread coroutine enumerates the list that load fills. The owner's rule (fix the host so the load order
matches the engine, do not special-case FAR) has no verified host change yet, so this plan records the evidence and the open choice.

## Problem

In one ascent harness run with the standard mod list, Ferram Aerospace Research's `FARAeroData.LoadGlobals` threw
`InvalidOperationException: Collection was modified` during load, and the scenario failed. Intermittent: the owner's run is the only
one seen in this plan's time.

## What LoadGlobals enumerates (IL, `modil`, FerramAerospaceResearch.dll)

`FARAeroData/<LoadGlobals>d__10::MoveNext` (412 bytes) is a coroutine. It has one `WaitWhile` yield, then:

1. enumerates `FARAeroData.AtmosphericData` (`List<BodySettings>`, FAR's own list), and for each entry enumerates
   `FlightGlobals.Bodies` (`List<CelestialBody>`) to find the body index, adding to `AtmosphericConfiguration` (a `Dictionary`);
2. enumerates `FlightGlobals.Bodies` again and adds a `BodySettings` per body that has none.

Both enumerations run inside one `MoveNext`, so a `List` enumerator throws only if its list's version changes while it runs on
another thread. The only host-served list it reads is `FlightGlobals.Bodies` (host stub `World.cs`: `Bodies => fetch.bodies`).
`AtmosphericData` is FAR-only.

## Who writes what, and on which thread

- `FARAeroData.BeforeLoaded` clears `AtmosphericData` and `AtmosphericConfiguration`; `FARAeroData.Load` (reflection, `NodeReflection.Load`)
  fills them; `FARAeroData.AfterLoaded` calls `MainThread.StartCoroutine(LoadGlobals)`.
- `ConfigAdapter.LoadConfigs` runs on a pool `Task` (`TaskFactory.StartNew`, from `DoLoadConfig`) and calls `Load<object>` for every
  reflected config in turn (BeforeLoaded, Load, AfterLoaded). It is started by `ConfigAdapter.DoSetup` (at `Start`) and again by
  `DoReload`. `FARKSPAdapter.ModuleManagerPostLoad` reaches the reload: the host calls every `ModuleManagerPostLoad` in
  `RunPostLoadHooks` (`modhost/Runtime/NativeModuleProvider.cs`), so FAR's settings are loaded a second time after the database is
  patched. The EnsureWorld comment already names this ("the aerodynamics mod reloads its settings from its hook").
- Host bodies: `NativeWorld.Body` appends to `FlightGlobals.fetch.bodies` (and `MirrorBodies` calls it). Those run on the
  world-creation thread.

## Evidence from harness runs

Build: `dotnet build godot/Periapsis.Godot.csproj --no-incremental` on the branch base: 0 warnings, 0 errors.

Five launches were run with the standard list (`-harness launch`, `PERIAPSIS_MODHOST_NATIVE=1`, the list in
`modhost/README.md`):

| Run | Trace | Result | Collection-modified lines |
|---|---|---|---|
| r1 | off | pass | 0 |
| r2 | off | pass | 0 |
| r3 | `PERIAPSIS_P2006_TRACE=1` (no `-mod-log info`, so Info lines were not printed) | pass | 0 |
| r4 | trace on, `-mod-log info` | pass | 0 |

The trace (temporary, reverted; logged `thread=` for `EnsureWorld`, `NativeWorld.Body` adds, coroutine starts, and each step of
`LoadGlobals`) showed, in r4:

- `EnsureWorld` on managed thread 6, which is the thread-pool worker running `FlightSessionBootstrap.Create` (`Boot.cs` `Task.Run`).
- All 32 `Body` adds on thread 6 (the mirror of the 32 stock bodies).
- `DoLoadConfig`, `DoSetup`, `DoReload`, and the `LoadGlobals` coroutine were all started on thread 6. `LoadGlobals` stepped twice
  (once to its `WaitWhile`, once to resume), both on thread 6.

So in these runs no body write ran on another thread, and the enumerator and writer of `FlightGlobals.Bodies` never overlapped.
The exception needs a second writer that the four runs did not hit.

## Most likely mechanism (not reproduced)

`AtmosphericData` is the collection with a second writer: FAR's pool-thread `LoadConfigs`, which runs `BeforeLoaded` (Clear) and
`Load` (fill) for the reload started from `ModuleManagerPostLoad`. `LoadGlobals` (queued by the first pass's `AfterLoaded`, or by the
reload's) resumes on the bootstrap thread once `FlightGlobals.fetch` exists and enumerates `AtmosphericData` while the reload's Task
is still clearing and refilling it. `RunLoadingFrames` keeps frames running while a pool worker is busy (`BusyWorkers`), but it does
not wait for the one Task that owns the list. That race is timing-dependent, which matches "intermittent".

This is a hypothesis: the trace above did not log `AtmosphericData` writes, and no run has thrown. Confirming it needs a trace of
`BeforeLoaded`/`AfterLoaded` with the thread id and a count of runs that hit the exception.

## Candidate host fixes (not done)

1. Run the post-load reload to completion before any main-thread work that reads its settings resumes: the host joins every pool
   thread that a mod started (not possible generically) or waits for the mod's loading `Task` (`ConfigAdapter.loading`), which is
   FAR-specific and so against the rule.
2. Generic: `EngineRuntime.StartCoroutine` and the coroutine step run on the thread that calls them, so a `MainThread` queue item
   resumes on the bootstrap thread with no ordering against FAR's pool work. Make a background-started coroutine wait for the
   thread that owns its `MainThread` identity to be idle, mirroring the engine's single main thread. Needs a design decision.
3. Keep `ModuleManagerPostLoad` reloads, but run the post-load frames until the pool is idle for a full quiet window (the current
   25 quiet frames check `BusyWorkers` only while a coroutine is pending). Cheapest, but it narrows the window and does not close it.

Decision needed from the owner: option 2 is the engine-faithful one (one main thread, in order); option 1 is FAR-specific and is
ruled out by the brief.

## Tests

No code changed on this branch, so no new test. A deterministic test would need a fake pool-thread writer and a coroutine that
enumerates the same list, which the current host does not expose. The FAR test classes and the quick tier were not re-run for a
commit that only adds this document.
