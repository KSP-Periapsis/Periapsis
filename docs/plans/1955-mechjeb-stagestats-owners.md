# 1955: MechJeb RunSimulation NullReferenceException, census of every stage-stats owner (diagnostic; cause not named)

Branch `1955-mechjeb-stagestats-owners`, from `origin/experimental-native-modssupport` (612a68c5, the plan 1950 diagnostic). Committed locally, not pushed.

## Goal and result

Goal: the MechJeb ascent runs with zero mod exceptions in 4 of 4 runs.

**Not met.** 2 of 5 ascents passed with zero mod exceptions (r1, r3). In the other 3 runs (r2, r4, r5) the
`MechJebModuleStageStats.RunSimulation` NullReferenceException fired once each. The null is still not named, so no fix is made.

## Setup (all runs)

The plan 1950 setup: `editor-part-mods -mods-flight-computers -mods-autopilot ascent -ascent-until 12400`, `-craft "<install>/Ships/VAB/Kerbal X.craft"`,
the 55-entry mod list of plan 1891 (`docs/plans/1891-kopernicus-altitude.md`), `PERIAPSIS_MODHOST_NATIVE=1` with `PERIAPSIS_MODHOST_NATIVE_MODS` the same
list, `PERIAPSIS_MJ_DIAG=1`, `PERIAPSIS_FAULT_SITES=1`, `PERIAPSIS_HARNESS_STALL_S=600`, `--max-fps 30 --audio-driver Dummy --log-file <run>/out/godot.log`,
fresh `-saves` and `-content-settings` per run, install `<install>` (read only). One run at a time. Head: `godot/Periapsis.Godot.csproj` from this branch.

## Per-run table

| Run | Build | Passed | `modExceptions` | First-chance NRE in a MechJeb frame, IL | Census (see below) |
|---|---|---|---|---|---|
| r1 | census v1 (flight walk over `FlightGlobals.Vessels`, found nothing) | **yes** | 0 | none | not reached |
| r2 | census v1 | no | 1 | `RunSimulation` +496 (0x1F0) | 0 stats found |
| r3 | census v2 (provider `FlightModules`, `PartModule` name) | **yes** | 0 | none | not reached |
| r4 | census v2 | no | 1 | `RunSimulation` +496 (0x1F0) | 0 stats found |
| r5 | census v3 (per-core submodule walk) | no | 1 | `RunSimulation` +643 (0x283) | 1 flight stats, dispatched, all fields set |

`hit max steps` was 0 in every run. Every run reached orbit (apoapsis about 80.1 km, periapsis about 79.4 km).

## Why the census was rebuilt three times

`MechJebModuleStageStats` is a `ComputerModule` submodule held in a `MechJebCore` field. It is **not** a `PartModule`, so it never appears
in `Part.Modules`. The first two census versions walked `Part.Modules` for the stats type and so found nothing (r2, r4). The third version walks each
`MechJebCore` on the flight provider's parts (`NativeModuleProvider.FlightModules("MechJebCore")`, handed to the probe as
`MechJebStateProbe.FlightModulesSource`, because the stand-in assembly cannot name the sim's provider) and on the editor ship, and reads its stats
submodule. Plan 1950's "all reachable" set was therefore never enumerated before this plan.

## What the census shows (r5)

- One flight stats module, dispatched, with its core, `VesselState`, both managers and each manager's `_vessel` set. The editor ship had none
  (the run is a flight).
- Two cores were dispatched in r5 (`Remember`), but the provider's flight walk returned one core. **The second dispatched core is not on the
  provider's flight parts.** Its location is not known. This is the open lead: it may be a part the provider does not list (a throwaway part, a
  part of a second vessel, a part that was removed from the flight list but still dispatched).
- At the fault, every field the RunSimulation IL reads from `this` is set on every reachable instance that the census found.

## What the IL rules out (MechJeb2.dll, MechJebLib.dll, MechJebLibBindings.dll read with `docs/analysis-tools/modil`, IL only)

- `RunSimulation` at 0x1EB/0x27E is `callvirt SimVesselManager::SetInitial` on `this._vesselManagerVac`/`_vesselManagerAtmo`. A null receiver
  raises the NRE in `RunSimulation`'s own frame, which matches the one-frame stack. The managers are set in the census.
- `SimVesselManager.SetInitial` is `ldarg.0; ldfld _vessel; <args>; callvirt SimVessel.SetInitial` (17 bytes).
- `SimVessel.SetInitial` stores four fields into `this` and cannot throw for a non-null `this` (30 bytes, four `stfld`).
- So a null inside SetInitial needs a null `_vessel` (census: set) or a null `this` (impossible here). The only other reads before the call are
  `ComputerModule.get_VesselState()` and the `VesselState` fields `time`, `orbitalPosition`, `orbitalVelocity`, `forward`, and
  `Planetarium.fetch.rotation` through `WorldToV3Rotated`. The census found `VesselState` and `Planetarium.fetch` set.
- The reported offset is approximate (the JIT maps a native fault to the nearest preceding IL offset), so the faulting read may be one of the
  `get_VesselState()` chain reads just before the call, not the call itself. None of those reads is null in the census at fault time.

## Open possibilities (not tested)

- The second dispatched core (above). If its stats is the one that faults, the first census would not show it, and its `VesselState` or managers
  could be null. Next: report the location of every `Remember`ed core (flight part id, part name, vessel index, editor or flight) in the census,
  and read its stats at fault time.
- A read on a null object inside `get_VesselState()` on a different core than the one `RunSimulation` belongs to (the `this` and the core it reads
  are different objects when `Core` is set by the base constructor).

## Verification

- Godot head `godot/Periapsis.Godot.csproj` and `Periapsis.sln`: `dotnet build --no-incremental`, **0 warnings, 0 errors** each.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, `PERIAPSIS_KSP_INSTALL` set): Data 1347 passed, ModHost.Native
  376 passed (7 skipped), Sim 6209 passed, 6 failed, 1 skipped. The six failures are all `ChuteWobble329Tests` (sim chute physics), which this
  change does not touch; not checked against a baseline run in this plan.
- No new test: the change is a diagnostic that reads state and changes none.
- Licence headers: `MechJebStateProbe.cs` and `MechJebFaultSites.cs` already carry them.
- Scratch runs `C:/tmp/p1955-runs/r1` to `r5` (and `stagestats-il.txt`), deleted at the end of the plan.

## Next steps (not done)

- Report every dispatched core's location in the census and read its stats at fault time (the open lead above).
- Only after a reading names the null, write the stand-in fix and a targeted test.
