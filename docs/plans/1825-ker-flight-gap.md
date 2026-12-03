# 1825: the flight engineer's flight delta-v gap on the pad (continues 1823)

**Status:** investigation, no stand-in fix yet. Probes added (reflection in the native host, the harness report). Plan 1823's stage-count fix stands. The
remaining gap (KER flight total 3,652 m/s against our 6,638 m/s, and KER's stage 7 at 973 m/s in flight against 302 m/s in the editor) is not explained yet.

## What was added

- `modhost/Runtime/NativeModuleProvider.Autopilot.cs`:
  - `DumpEngineerStages()`: the flight engineer's `SimManager.Stages`, read by reflection, one line per stage with every numeric and boolean field.
  - `DumpEditorShipParts()`: the editor's ship parts in the same line format as `DumpActiveVesselParts()`, each part named by its editor index (so the two dumps can be compared part by part).
  - `PartDumpLine()` (shared line format): adds each engine's atmosphere curve (keys, value at vacuum, value at the pad's pressure) and `(noflow)` for a resource that does not flow.
  - `DumpActiveVesselParts()` header adds `staticPressurekPa`.
- `godot/Scripts/Harness/Editor/EditorCheck.FlightComputers.cs`: the `-mods-flight-computers` report gains `kerStagesEditor`, `editorShipParts`, `kerStagesFlightStart` and `kerStagesFlight`.

No file is written outside the report; the stage dump is read from the mod's own static simulation manager.

## Measured (`editor-part-mods -mods-flight-computers`, Kerbal X, `-install` KSP-modtest with the 51 non-stock folders, `PERIAPSIS_MODHOST_NATIVE=1`, `-mod-log info`, 1600x900, `--max-fps 30`, `--audio-driver Dummy`)

KER's stages, deltaV (m/s), isp (s), resource mass (t), thrust (kN). Stages with no engine or no fuel are left out.

| KER stage | Editor deltaV | Editor isp | Editor fuel | Flight deltaV | Flight isp | Flight fuel |
|---|---|---|---|---|---|---|
| 2 | 2,553 | 350 | 8.0 | 667 | 91 | 8.0 |
| 4 | 3,035 | 310 | 48.0 | 0 | (no engine) | 28.0 |
| 5 | 420 | 312 | 12.0 | 0 | (no engine) | 33.6 |
| 6 | 351 | 314 | 12.0 | 2,012 | 270 | 44.4 |
| 7 | 302 | 315 | 12.0 | 973 | 270 | 39.6 |
| total | 6,662 | | | 3,652 | | |

Run folder: `C:/tmp/p1825-run1` (the 1823 state plus the probes). The editor and the flight both come from `kerStagesEditor` and `kerStagesFlight`. The fuel-line trial (`C:/tmp/p1825-run4`, reverted) gave flight stage 4 at 442 m/s (isp 285, fuel 4.8) and stage 7 at 2,528 m/s (fuel 79.2).

Engine atmosphere curves (the stand-in reads them as the original does; keys time:value):

| Engine | Keys | Value at vacuum | At the pad (0.988 atm) | Editor reads |
|---|---|---|---|---|
| liquidEngine2-2_v2 (stage 2) | 0:350, 1:90, 3:0 | 350 | 91.4 | 350 (vacuum) |
| liquidEngine1-2 (stage 7) | 0:310, 1:285, 9:0 | 310 | 285.4 | 310 |
| liquidEngine2 (stage 7, radial) | 0:320, 1:250, 6:0 | 320 | 250.6 | 320 |

Pad pressure: `staticPressurekPa` = 100.152 (1 atm, correct for the pad).

## What is ruled in and out

1. **Atmosphere (`staticPressurekPa`): expected, not a stand-in error.** KER's flight simulation reads the vessel's pressure (`SimManager`: `Atmosphere = staticPressurekPa * KpaToAtmospheres`), so in flight it gives sea-level Isp. The curve of `liquidEngine2-2_v2` drops from 350 to 90 at one atmosphere, so its flight Isp is 91 by the curve itself. The stand-in evaluates the same curves KER does. On its own, sea level lowers the flight numbers; it does not explain stage 7 reading higher in flight (973 against 302) with a lower Isp (270 against 315).
2. **`isOperational` (ignition): not the cause on this path.** On the pad no engine is ignited (`ign=False`), so KER's `EngineSim.isActive` is false for all of them. KER's `Simulation` then sees `anyActive == false` and calls `ActivateStage()` without the extra "current" stage (`doingCurrent && anyActive`), so the stage's engines are used as in the editor. The engines do produce thrust in KER's flight stages (2,391 kN at stage 7), so ignition does not zero them. Changing `isOperational` would also change our own engine firing (`requestedThrottle`), so it is not a candidate for the stand-in.
3. **Fuel lines: real difference, not the fix.** In the editor, each fuel line lists the part it feeds in its own `fuelLookupTargets` and the fed part lists the line's parent (plan 1659's editor loop). In flight only the fed part's list is set (`LinkFlightPart`), so the six fuel lines have empty lists. Trial (run4): adding the line's own list in flight made stage 7 worse, 2,528 m/s with 79.2 t of fuel. Reverted. Our crossfeed rebuild (`PeriapsisRebuildCrossfeed`) also reads these lists, and plan 1686's note says a fuel line reaches the sets it draws from "not the other way", which the trial contradicts. The editor and flight wiring therefore differ, but this change is not the fix.
4. **Part stages and crossfeed flags: equal.** Compared part by part (name, stage, crossfeed flag, resources, engine state, attach nodes), editor and flight differ only in the pod and the heat shield (`inverseStage` -1 in the editor, 0 in flight) and in `periapsis_*` attach-node labels that the flight adds. Engine states and `fuelCrossFeed` match.

## Open

- The stage-7 fuel pool in flight is 39.6 t against 12 t in the editor, and the stage-4 pool is 28.0 t against 48 t (the stage-5 and -6 pools differ the same way). The stages' parts and flags agree, so KER's own draw assignment differs. The next step is KER's per-part draw in the simulation (its `SimManager` `dumpTree`/`logOutput` flags, which `FlightComputerModsTests` already sets, and the `PartSim`/`Simulation` source: `GetSourceSet_Internal`, `UpdateResourceDrains`). Read those call sites in the flight and in the editor run with the same probe.
- Without that, the fix cannot be named. No unit test was added for a fix that does not exist.

## Tests and builds

- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors after the probes (run1 onwards).
- Quick tier (`PERIAPSIS_KSP_INSTALL` at the reference install, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1,335 passed, ModHost.Native 138 passed, Sim 6,188 passed and 1 skipped; 0 failed; 0 build warnings.
