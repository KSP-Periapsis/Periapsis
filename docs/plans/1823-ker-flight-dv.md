# 1823: Kerbal Engineer's flight delta-v under the native mod host

**Status:** partly done on branch `1823-ker-flight-dv` (from `1820-kerbal-engineer`), not pushed. One fix (the stage count) and one unit test. The flight totals still do not match; the cause of the rest is open (below).

## Problem

In a flight with the native mod host (`PERIAPSIS_MODHOST_NATIVE=1`), Kerbal Engineer Redux 1.1.9.5 showed the Kerbal X on the pad as `DeltaV (Current/Total) 0 m/s / 3,652 m/s`. Our stage stack for the same craft reads 6,638 m/s (stages 7, 6, 5, 4, 2 at 301, 350, 419, 3015 and 2553 m/s; the others 0). In the editor, KER and our stack agree (6,639 against 6,638 within the sea-level/vacuum choice).

## How KER reads the stand-in

KER's `SimManager` (`KerbalEngineer/VesselSimulator/SimManager.cs`, upstream master, read for call sites only):

- `Simulation.PrepareSimulation` sets `lastStage = StageManager.LastStage`; `RunSimulation` fills `Stages[0..lastStage]` and walks down from `lastStage`.
- `SimManager.LastStage = Stages[Stages.Length - 1]`, the stage at index `lastStage`. The readout's "Current" is that stage's `deltaV`; "Total" is its `totalDeltaV` (the sum of stages `0..lastStage`).
- In flight the parts are `FlightGlobals.ActiveVessel.Parts`; `Part.inverseStage` gives each part's stage; the atmosphere is `ActiveVessel.staticPressurekPa`.

So `StageManager.LastStage` has to be the index of the highest stage still to fire, not the count.

## Fix

- `modhost/Stubs/Assembly-CSharp/FlightComputers.cs` (`StageManager.LastStage`, flight branch): `vessel.currentStage - 1` (clamped at 0), not `vessel.currentStage`. A vessel on the pad has `currentStage` one above its top stage (here 8 for stages 0 to 7), and the next stage to fire is `currentStage - 1`, the same as the stock staging call (`currentStage--`, then the parts of the new value fire). The editor branch (the highest `inverseStage`) is unchanged; it already gives 7 for this craft.
- `modhost/Tests/StandInSceneDefaultsTests.cs`: `In_flight_the_highest_stage_still_to_fire_is_one_below_the_vessels_current_stage` (8 to 7, 2 to 1, 1 to 0, 0 to 0).
- `godot/Scripts/Harness/Editor/EditorCheck.FlightComputers.cs`: the `-mods-flight-computers` report gains `partsAtFlightStart` (`DumpActiveVesselParts`: each part's stage, parent, attach nodes, decouplers and modules), for the next step of this investigation.

## Measured (`editor-part-mods -mods-flight-computers`, Kerbal X on the pad, `-mods` = the 51 non-stock folders of `KSP-modtest`, `PERIAPSIS_MODHOST_NATIVE=1`, `-mod-log info`, 1600x900, `--max-fps 30`, `--audio-driver Dummy`)

| Run | KER Current | KER Total | Our stage stack (sum) |
|---|---|---|---|
| before (`C:/tmp/p1823-run0`) | 0 m/s | 3,652 m/s | 6,638 m/s |
| with the partsAtFlightStart dump, before the fix (`p1823-run1`) | 0 m/s | 3,652 m/s | 6,638 m/s |
| after the fix (`p1823-run2`) | 973 m/s | 3,652 m/s | 6,638 m/s |

Numbers are read from `flight-mechjeb-ker.png` in each run folder. The run's own check fails on "no mod exception: 315" from other mods (TweakScale, Kopernicus AtmosphereFixer, ...); that is not KER and is not changed here.

## Open

1. **The total does not move (3,652 against 6,638).** After the fix KER's stage 7 reads 973 m/s where the editor's KER reads 301 m/s for the same stage, so the flight inputs differ from the editor's in something other than the stage count. Candidates not yet tested: the atmosphere (`staticPressurekPa`, 1 atm in flight, vacuum in the editor), the engines' `isOperational` (not ignited on the pad: `EngineIgnited && !flameout` in the stub), and the fuel-line targets (`fuelLookupTargets` is empty in flight for the fuel lines). KER's per-stage log (`SimManager.logOutput`, the Log Simulation readout) would show which; it is kept in KER's in-memory message list, not in a file.
2. **TWR 0.96.** Not reconciled in this change. KER's editor value `0.96 (2.01)` (plan 1820) is an actual-thrust figure at sea level against a vacuum figure; our stage list shows 1.7 for the same stage. The flight TWR was not read from our session.

## Tests and builds

- Quick tier (`PERIAPSIS_KSP_INSTALL` at the reference install): Data 1335 passed, ModHost.Native 138 passed (the 4 new cases among them), Sim 6188 passed and 1 skipped; 0 failed.
- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors. `godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.
