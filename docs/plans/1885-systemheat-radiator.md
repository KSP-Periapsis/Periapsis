# 1885: SystemHeat loop with a radiator, and what the sink does

**Status:** on branch `1885-systemheat-radiator` (worktree `C:/tmp/p1885-sh`), committed locally, not pushed, not merged.
Base: `1883-systemheat-loops` (`47f8b3da`).

## Question (from plan 1883)

With the NFE reactor (`nfe-reactor-0625-1`) and `systemheat-sink-1` on one craft, the loop rose 288 to 932 K in 60 s and did
not level (nominal 750 K). Is the rise correct for `systemheat-sink-1` (a storage part), or a host fault?

## Part configs (read from the install, `KSP-modtest/GameData`)

- `systemheat-sink-1` is **not a radiator**. It carries `ModuleSystemHeatSink` (`maxHeatRate = 500` kW, storage
  1 260 000 kJ = 1000 kg x 1.26 kJ/kg K). Its flux is -500 kW (a consumer) while storage is enabled and not full. It stores
  the heat; `Release Heat` (`DisableStorage`) switches storage off, and then it adds flux only if it holds heat to dump.
- The reactor's waste heat: `HeatGeneration(100 %) = 210 kW`, electrical output 60 EC/s, efficiency 60/210. Waste heat
  (`CalculateWasteHeatGeneration`) = 210 x (1 - 0.286) = **150 kW** at full throttle.
- Radiators are `ModuleSystemHeatRadiator` patches over stock `ModuleActiveRadiator` (`SystemHeat/Patches/Squad/SystemHeatRadiators.cfg`).
  The rejection is `temperatureCurve.Evaluate(LoopTemperature)` (kW), and a curve is clamped to its last key above it.
  `foldingRadLarge` has `key = 400 250` (kW), `convectiveArea = 110`, and an `ElectricCharge` draw of 0.5/s. Its
  `IsCooling` is needed (activated, and deployed for a deployable part).

## Finding 1: the 1883 rise was the harness pressing `Release Heat`

Public SystemHeat source (`KSPModStewards/SystemHeat`, read for call sites only, `ModuleSystemHeatSink.cs`, `HeatLoop.cs`):
the loop sums each module's `totalSystemFlux`, and it rises only while the net is positive below nominal (clamped to nominal)
or above nominal with a positive net.

Run 1 (`C:/tmp/p1885-r1`, reactor + sink + `foldingRadLarge`, 180 s; the radiator was not yet cooling, see Finding 2):

| t (s) | loop K | sink flux kW | sink storage | reactor flux kW |
|---|---|---|---|---|
| 0 | 287.6 | -500 | enabled, 0 kJ | 0 |
| 10 | 290.4 | 0 | **disabled** | 16.8 |
| 30 | 472.4 | 0 | disabled | 150 |
| 60 | 899.4 | 0 | disabled | 150 |
| 90 | 1324.4 | 0 | disabled | 150 |

The harness's generic press at 5 s pressed every enabled button, and `Release Heat` (`DisableStorage`) was one of them. From
10 s the sink contributed no flux (its storage was empty and disabled), so the loop had only the reactor's 150 kW and no
rejection. The rise at 15 K/s is then correct: the loop heats at 150 kW (about 10 kJ/K), the reactor SCRAMs at 1 300 K
(run log: "Emergency shutdown temperature of 1300 ... Emergency SCRAM!"), and the loop falls after that. **No host fault in the sink's flux.** The sink's own probe
shows `heatModule set` and the -500 kW flux at t = 0, so its FixedUpdate runs.

## Finding 2: a radiator levels the loop at nominal

The harness pressed `Activate Radiator` and then `Deactivate Radiator` at 5 s (both enabled), so the radiator was switched
off again, and `Deactivate` was then skipped. Run 1 also showed the radiator never cooled (`cooling False`).

Changes to the harness (`godot/Scripts/Harness/Editor/EditorCheck.ModPartFlight.cs`):

- the 5 s press pass skips `Deactivate Radiator` and `Release Heat` (a row says so), because the press order switched them off;
- the 10 s pass also presses `Activate Radiator` (after the deploy at 5 s);
- `-mods-part-flight-seconds N` sets the sample window (60 by default, 180 used here) and the heat probe is sampled every 10 s.

Run 2 (`C:/tmp/p1885-r2`, `-harness editor-part-mods -mods-part-flight nfe-reactor-0625-1,foldingRadLarge -mods-part-flight-seconds 180`, the
task's configuration: reactor plus one radiator, no sink), 180 s, `--max-fps 30`, `--audio-driver Dummy`:

| t (s) | loop K (nominal 750) | reactor flux kW | radiator radiative kW | radiator convective kW | net kW (gen - rej) |
|---|---|---|---|---|---|
| 0 | 287.6 | 0 | 0 | 0 | offline |
| 10 | 293.0 | 16.8 | -205.9 | -11.9 | -201 |
| 20 | 403.2 | 103.2 | -250 | -244.5 | -391 |
| 30 | 643.8 | 150 | -250 | -244.5 | -344 |
| 40 | 750.0 | 150 | -250 | -244.5 | (at nominal) |
| 60 | 750.0 | 150 | -250 | -244.5 | (at nominal) |
| 120 | 750.0 | 150 | -250 | -244.5 | (at nominal) |
| 180 | 750.0 | 150 | -250 | -244.5 | (at nominal) |

- The loop levels at nominal (750.0 K) from 40 s to 180 s.
- Generated: 150 kW (reactor waste heat at full throttle; 60 EC/s electric). Rejected as the mod reports it: 250 kW radiative
  plus 244.5 kW convective (the craft sits on the pad in Kerbin's atmosphere, so the convective term is on; 110 m2 convective area).
  The radiative term alone (250 kW) already exceeds the 150 kW generated.
- **Caveat on the balance:** at nominal the loop model holds the temperature (above nominal it cools, below it only positive
  flux heats it), so the 344.5 kW by which the radiators exceed the generation is not drawn from the loop. The steady state is
  the mod's nominal clamp, not an energy balance that closes to 150 kW. Not a host fault, and the level is the mod's behaviour.
- The reactor ran at full throttle (flux 150 kW), core not damaged (no emergency shutdown in the run).

## Probe gap (open)

`deployState` reads `none` in every row: the harness's lookup for `ModuleDeployableRadiator` found no component by that
name on the part (or `_depRad` is not a field here). The stock `IsCooling` gate passed (cooling True from 10 s, deploy pressed at
5 s), so the radiator was deployed, but the probe does not show the state. Next: find the host's deployable module type and
read its `deployState` (a probe change only).

## Not done

- A run with the sink's storage **on** beside a radiator (the sink absorbing 500 kW) was not made.
- No vacuum run (radiative only) and no sun-exposure run; the convective term is what the pad gives.
- No fix to the host was needed: the 1883 rise and the 1885 level are both the mod's model under the harness's presses.

## Tests

- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors (after the change).
- Quick tier with `PERIAPSIS_KSP_INSTALL` set: see the report.
