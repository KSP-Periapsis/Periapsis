# 1883: SystemHeat readouts "-" with the reactor, and mod press refusals reported as "ok"

**Status:** on branch `1883-systemheat-loops` (worktree `C:/tmp/p1883-sh`, removed after the commit). Committed locally, not pushed, not merged.
Base: `1881-mod-parts-flight-2` (`dfb609e8`).

## Problem (from plan 1881)

1. With the NFE reactor and `systemheat-sink-1` on one craft, every loop and core temperature readout stayed "-" (no exception).
2. ExecuteAction returns no status, so a mod that refuses (DMagic scope on the surface posts a screen message) read as "ok".

## Finding 1: the loops are built and ticked; the readouts were never written

Probe added to the harness (`ModStateProbe.HeatProbe`, run at 0 and 10 s per part row, for every vessel that holds parts).

- Run 1 (`C:/tmp/p1883-run1`): the probe read the stand-in placeholder vessel (`World.Vessel`), not the flight craft. Loaded False, 0 parts. Wrong vessel, not a host fault. Corrected by reading `World.Vessels` for the vessel with parts.
- Run 2 (`C:/tmp/p1883-run2`): the flight craft. Vessel module present, enabled, activation `FlightScene, UnloadedVessels`, should-be-active true, simulator set, 1 loop (id 0, 2 members: the reactor and the sink), loop temperature 287.6 K at 0 s and 290.6 K at 10 s. The vessel module's `OnStart` ran, `ResetSimulation` built the loop, and `FixedUpdate` ticked it. So the earlier suspicion (vessel module never built its simulator, or loops never ticked) does not hold for this build. Plan 1647's activation fix is still in place.
- The readouts stayed "-" in run 2 because of the mod's own gate. `SystemHeat`'s `ModuleSystemHeat.Update` writes `SystemTemperatureUI`, `LoopTemperatureUI` and `SystemFluxUI` only while `part.IsPAWVisible()`, which is `part.PartActionWindow != null && isActiveAndEnabled` (SystemHeat `Utils.cs`). The host's `Part.PartActionWindow` was hard-wired to null (the host draws its own part windows), so the strings kept their "-" default.

### Fix (host)

- `modhost/Stubs/Assembly-CSharp/World.cs`: `Part.PartActionWindow` is now settable (it was `=> null`).
- `modhost/Runtime/NativeWorld.cs`: `ShowHeatPartWindows(v)`, run in the existing once-per-part-count-change block of `RefreshVesselModuleActivation`. A loaded flight part that carries a `ModuleSystemHeat` gets an active `UIPartActionWindow` stand-in. No per-frame scan.
- [H] The stand-in is the window's only effect the mod reads. It is limited to parts with a SystemHeat module, so other mods that check the window see no change.

### Verification (run 3, `C:/tmp/p1883-run3`)

Reactor (`nfe-reactor-0625-1`) on the pad, flown 60 s with the reactor on:

| t | Loop temperature | System flux | Generation |
|---|---|---|---|
| 0 s | 288 / 288 K | 0 W (offline) | offline |
| 10 s | 291 / 750 K | 17 kW | 6.7 Ec/s |
| 20 s | 350 / 750 K | 102 kW | 40.9 Ec/s |
| 30 s | 484 / 750 K | 150 kW | 60.0 Ec/s |
| 40 s | 634 / 750 K | 150 kW | 60.0 Ec/s |
| 50 s | 782 / 750 K | 150 kW | 60.0 Ec/s |
| 60 s | 932 / 750 K | 150 kW | 60.0 Ec/s |

- The loop temperature now rises with the reactor (288 to 932 K). **It does not level off within 60 s.** The flux holds at 150 kW from 30 s on, so the sink's rejection is steady while the loop keeps heating past its 750 K nominal. Whether that is the mod's real behaviour (the sink's rejection capacity against 150 kW of generation) or a remaining host fault is not settled by this run. Not claimed as fixed. Next step: a longer run, or the sink's rejection against temperature from the mod's own loop code, read as call sites only.
- The "-" readouts are now filled (System Flux, System Temperature, Loop Temperature, Core Temperature) at every sample.
- `exceptionGroups` for run 3: no SystemHeat entries. The single logged exception line is MechJeb's `DrawGUI` (not this change). Run 2 had none either.

## Finding 2: refusals reported as "ok"

`ExecuteAction` returns no status for a mod's own refusal. The mod posts a screen message through the stub `ScreenMessages.PostScreenMessage`, which records it in `GameHooks.Messages`. The harness now captures the messages posted during each press.

- `modhost/Runtime/ModStateProbe.cs`: `ScreenMessageCount` and `ScreenMessagesFrom(from)` expose the record (the harness cannot reach the stub type).
- `godot/Scripts/Harness/Editor/EditorCheck.ModPartFlight.cs`: `PressResult(press)` counts messages before a press and appends the new ones to the press result. Used by the 5 s press rows, the deploy row and the 10 s "Log" re-press rows.

Result in run 3: `press Log Visual Observations: ok, screen message: "This telescope is not suitable for use during atmospheric flight or on the surface, try again in space."` (the 5 s press and the 10 s re-press). Before, the row read "ok".

## Tests

- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors (after the change).
- Quick tier with `PERIAPSIS_KSP_INSTALL` set: see the report for the `Passed!` count.

## Not done

- The 60 s loop temperature does not level (above).
- The launch-time heat readouts of the sink alone (no reactor) were not run.
