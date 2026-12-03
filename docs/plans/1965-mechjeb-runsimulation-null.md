# 1965: MechJeb RunSimulation NullReferenceException (not fixed; the Task race lead is not supported, null still unnamed)

Branch `1965-mechjeb-runsimulation-null`, rebased onto `origin/experimental-native-modssupport`. Net code change: none (the
diagnostic from the previous run of this plan, `MechJebStateProbe` reading `ResultReady`, is removed again).

## Goal and result

Goal: the Kerbal X ascent in 5 of 5 harness runs with no MechJeb exception in `godot.log`.

**Not met, and no fix is made.** The null is still not named. The brief's lead (the host runs MechJeb's `Task` continuation early
or inline) is not supported by the host code or by the IL (below). Five more harness runs of the unchanged build would only measure
the rate the earlier plans already recorded (plan 1945: 5 of 5 runs raised it; plan 1950: 3 of 4; plan 1955: 3 of 5), so they were
not run. This deviates from the brief's "5 runs" step on purpose.

## Checked: does the host schedule MechJeb's job early or inline? (no)

- No custom `TaskScheduler`, `SynchronizationContext`, `ExecuteSynchronously` or `TaskCreationOptions` in `modhost/`, `godot/Scripts/`
  or `sim/` other than `LongRunning` on the sim's own loaders (`sim/Presentation/BootstrapData.cs`, `FlightSessionBootstrap.cs`,
  `PartModelData.cs`). `Task.Factory.StartNew` in MechJebLib therefore uses the real `TaskScheduler.Default` (the thread pool).
  The stand-ins do not replace `System.Threading.Tasks`.
- MechJebLib `BackgroundJob<T>` (IL read with `docs/analysis-tools/modil`, no decompiling):
  - `StartJob` (111 bytes): `ResultReady = 0`; `_task = Task.Factory.StartNew(_executeDelegate, None, 8, Default)` (0x24);
    then `_task.ContinueWith(_onTaskCompletedDelegate, OnlyOnRanToCompletion)` reads `_task` **again** (0x2A), and two more
    continuations (faulted, cancelled) read it again.
  - `OnTaskCompleted`, `OnTaskFaulted` and `OnTaskCancelled` set `_task = null` on a pool thread.
  - `IsRunning` reads `_task` twice (`brtrue`, then `get_IsCompleted`).
  - The continuations do not use `ExecuteSynchronously`, so they are queued to the pool, never run inline.
- So the second read in `StartJob` or `IsRunning` races the pool only if the job and its continuation finish between two
  instructions of the main thread. That is a real race in MechJeb's code (plan 1950 noted it) but it is not a rate that explains
  3 or 4 failures in 5 runs. It is recorded as an unlikely cause, not refuted by a run.

## IL reading of the fault (the offsets are approximate)

`RunSimulation` (685 bytes). The reported top-frame offsets sit at the two stack-empty points around the vacuum and atmosphere
`SetInitial` calls:

| Reported | Preceding IL | Following IL |
|---|---|---|
| +496 (0x1F0) | `callvirt SetInitial` at 0x1EB returns; next `ldarg.0 ldfld _vesselManagerVac` (0x1F0), then `callvirt StartFuelFlowSimulationJob` (0x1F6) | the vacuum `SetInitial` argument chain, 0x1AB to 0x1EB |
| +643 (0x283) | `callvirt SetInitial` at 0x27E returns; next `ldarg.0 ldfld _vesselManagerAtmo` (0x283), then `callvirt StartFuelFlowSimulationJob` (0x289) | the atmosphere `SetInitial` argument chain, 0x23D to 0x27E |

- The top frame is `RunSimulation` alone, so the throw is in its own IL or in an inlined callee (`StartFuelFlowSimulationJob`,
  35 bytes, and `SimVesselManager.SetInitial`, 17 bytes, are both inline candidates).
- **Preceding-IL reading:** the fault is in the `StartFuelFlowSimulationJob` body on the manager. Its only dereferences are the
  manager's `FuelFlowSimulation` (written once, in `SimVesselManager`'s constructor; the IL has no other `stfld` to that field) and
  `FuelFlowSimulation.StartJob`, so a null needs an unconstructed manager. Not plausible; this reading needs a fact we do not have.
- **Following-IL reading:** the fault is in the argument chain: `ComputerModule.get_VesselState` (`this.Core.VesselState`), or
  `Planetarium.fetch` inside `WorldToV3Rotated`, or `_vessel` inside the inlined `SetInitial`. `this.Core` is set only by the base
  constructor. The census of plan 1955 read only the dispatched and flight stats modules, so it cannot exclude a module outside them.

## Checked: what the previous runs show

- `/c/tmp/p1965-runs/r1` to `r3` (the brief's runs): none of the three `godot.log` files contains `NullReferenceException`, and
  none contains a mod-logged `Exception in` or `threw an exception` line. r2 stops during the ascent (last `ascent-sample` at
  t=11704, ap 1278 m, against an `-ascent-until` of 12400); r3 stops in a node-trace at ut 11916. No harness JSON survived for an
  ascent, so these runs do not show the fault and do not show a pass.
- The earlier logs for the same fault are in the plan docs 1945, 1950, 1955 and 1961 (rates and offsets quoted there).

## Dispatch, read but not yet correlated with the fault

`MechJebStateProbe` is called from `Part.ForModules` in `modhost/Stubs/Assembly-CSharp/World.cs`. It calls `OnFixedUpdate` on
every module of every part whose `State == ACTIVE`, with no check that the part is still in a live vessel. A part that left the
flight by staging keeps `ACTIVE` in the stand-in (plan 468 stash path). Its MechJeb core then runs `RunSimulation` on a part
whose vessel is not the flight vessel. This is a candidate for the null: it is not checked yet.

## Next steps (not done)

1. Read the exact faulting native instruction instead of the IL offset: run the Godot editor build with `DOTNET_JitDisasm=RunSimulation`
   (the .NET 8 release runtime supports it), so the disassembly names the instruction and the inlined callee at the fault. This
   settles which of the two readings above is right in one run.
2. Census at the first-chance fault of every `MechJebCore` the host has made (weak references at creation, so parts that left the
   flight and the editor ship are included), reading `Core.part`, `part.vessel`, `VesselState`, both managers, `FuelFlowSimulation`
   and `_task` for each. Log the part's `State` as well, to test the `ACTIVE`-after-staging candidate.
3. Only when a reading names the null: the host-side fix (for example, the stand-in stops dispatching module calls to parts that left
   the flight, if that is the null) and a targeted test in `modhost/Tests`. Then the 5-run ascent.

## Verification

- Net code change: none. The branch equals `origin/experimental-native-modssupport` plus this document, so no build, warning
  count or test run was needed for it. The quick tier and the `godot/` build were not run.
- Scratch runs `C:/tmp/p1965-runs/r1` to `r3`: deleted at the end of the work, as the brief asks.
