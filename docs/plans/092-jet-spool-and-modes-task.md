# 092 task — jet spool-up and two-mode engines

Read `docs/plans/092-jet-spool-and-modes.md` for full context, the census, and the `[H]` labels. Read before writing code:

- `AGENTS.md` (hard rules; "Writing a flight test"; epsilon comparisons; C# 9 under `unity/`; "A clean console is not a
  compile check")
- `docs/09-simulation-core.md` §"jet" table near the `IntakeAir` rules (~1020-1050), where the new rules go
- `sim/Craft/StockEngineSpec.cs`, `sim/Craft/DemoEngineModule.cs` (`TryParseStockEngine` and its callers: `grep -rn
  TryParseStockEngine sim`)
- `sim/Craft/ActiveEngines.cs` (`BuildThruster`, `BuildThrusterGroups`, `ThrusterGroup`), and how `thrustLimits` is
  threaded through it: **`EngineModes` follows the exact same path**
- `sim/Physics/PoweredPhysics.cs` (`GroupJetScales`, `GroupScale`, `GroupsThrustN`, `StepWithThrusterGroups`) and the
  call in `sim/Physics/FlightSession.cs` (~770-840)
- `sim/World/World.cs`: `WorldVessel` (~2411), `SetThrustLimits`, and every `ThrustLimits:` in splits/merges
  (`KeepForParts`, `MergeById`); `sim/Save/FlightSave.cs` (`ExtractThrustLimits`, and where limits are written);
  `sim/Save/FlightVesselSnapshot.cs`; `sim/Craft/CraftDeployStates.cs` (`ReadThrustLimits`)
- `sim/Presentation/PartActions.cs` (the `ActionThrustLimit` and gear toggle actions), `sim/Presentation/
  DemoFreePlaySession.cs` (`StepPowered`, `EngineThrustFractions`, the jet readout ~6450-6660)
- `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs`: `DescribeIntakes`, `ClimbReport`, `TakeoffReport`,
  `DescribeEngineFeed`, `ExecutePartAction`, `StepSim` — new calls copy their style (return `string`, no sim types
  in signatures)
- Tests to copy: `AirIntakeParse091Tests.cs` (corpus test pattern, `KspCorpus.InstallRoot == null` early return),
  `AirIntake091Tests.cs`, `AirIntakeFlow091Tests.cs`, `StockEngineSpecTests.cs`, `GearControl091Tests.cs`

## Milestone 1 — census tool, mode-aware parse

- `docs/analysis-tools/enginemodecensus.py`: takes the GameData root as its only argument (no hardcoded path). Counts
  active `MultiModeEngine` modules and their keys, checks each part's engine `engineID`s against
  `primaryEngineID`/`secondaryEngineID`, tabulates `engineAccelerationSpeed`/`engineDecelerationSpeed` per engine
  module, and (given the install root's `Ships`/`saves` too, optional second argument) the saved `MultiModeEngine`
  keys in `.craft`/`.sfs`. Commit its output as `enginemodecensus-output.txt`. Numbers must match the plan's table;
  if they do not, report the difference, do not edit the plan.
- `StockEngineSpec`: add `EngineId` (string?, null when absent), `AccelerationRate` and `DecelerationRate` (double?,
  null when absent). Parse in `TryParseStockEngine`.
- New `sim/Craft/EngineModes.cs`: parse `MultiModeEngine` (primary/secondary IDs, `autoSwitchAvailable` defaulting to
  true); list a part's engine specs in mode order (primary first); pick the spec for "secondary or not". A part without
  `MultiModeEngine` has one mode.
- `DemoEngineModule.TryParseStockEngine(def, bool runningSecondary, out spec)` overload; the existing signature calls
  it with `false` and must behave exactly as today for every part.
- Tests (`EngineModes092Tests.cs`): cfg-text tests for both stock layouts (IDs in either order in the file), a part
  with no `MultiModeEngine`, an ID mismatch falling back to file order. Corpus test: 2/2 multi-mode parts resolve both
  modes by ID with different `maxThrust` (turbojet 85 vs 130; RAPIER air-breathing vs closed-cycle with an oxidizer
  propellant); 18/18 engine modules with `engineAccelerationSpeed` parse it.
- `dotnet test Periapsis.sln` green. **Commit milestone 1** is done by the reviewer — stop and report.

## Milestone 2 — modes in flight

- `WorldVessel` gains `EngineModes` (`IReadOnlyDictionary<string,bool>?`, part id → running secondary, sparse: only
  secondary entries) and `EngineAutoSwitch` (`IReadOnlyDictionary<string,bool>?`, explicit entries only). Mirror
  every `ThrustLimits` handling in `World.cs` (set method, splits, merges, snapshot restore).
- Saves: write and read both maps beside thrust limits in `FlightSave`/`FlightVesselSnapshot`. Round-trip test.
- Launch: `CraftDeployStates` reads `runningPrimary = False` → secondary, and `autoSwitch` per `MultiModeEngine`
  module; the session applies them like `ReadThrustLimits` (both spawn paths, ~2586 and ~3430).
- `ActiveEngines.BuildThruster` / `BuildThrusterGroups` (and the other flight call sites that build thrust: the
  session's `primary.ThrustLimits` call sites ~951, 1001, 4187, 4740, 4825, 4912, `PartActions` engine info,
  `PartInfo`) take the vessel's `EngineModes` and parse the current mode. Editor/catalogue sites keep the primary.
- `PartActions`: `ActionToggleEngineMode` shown on multi-mode parts, label `Mode: <engineID>`; also
  `ActionToggleEngineAutoSwitch` shown when auto-switch is available. Executing rebuilds thrust like a thrust-limit
  change does.
- Auto-switch (`[H]`, constants 0.05 / 0.15 in one place with a doc comment): on powered steps, for each active
  multi-mode part with auto-switch on, evaluate the primary mode's `JetThrust.EngineScale` at the current conditions;
  below 0.05 (or primary mix starved) → secondary; in secondary and the primary scale above 0.15 → primary.
  A primary mode with no jet terms never auto-switches.
- Tests (`EngineModes092Tests.cs`, flight fixtures per AGENTS.md "Writing a flight test"): turbojet `Wet` vs `Dry`
  static sea-level thrust ratio ≈ 130/85 (assert against the authored `maxThrust` values times the same jet scale,
  not a recomputed expression); RAPIER secondary gives thrust with density 0; auto-switch flips to secondary when the
  air mode's scale is 0 and back when it recovers; a decoupler split keeps modes on each piece; save/load round trip.
- `dotnet test` green. Stop and report.

## Milestone 3 — spool

- New `sim/Resources/EngineSpool.cs`: pure update `next = current + (target − current)·(1 − exp(−rate·dt))`, rate by
  direction, null rate → `next = target`. Unit tests against the closed form (63.2% after `1/rate` s of steps,
  independent of step size within 1%).
- Session: per-vessel spool state (part id → output fraction), created at the target on spawn/load/relaunch, so nothing
  spools from zero on a resumed flight; a newly activated engine starts at 0. Updated before each powered step from
  target = throttle × thrust limit (0 when the engine's group is not live). On the rails path, set to target.
- `ActiveEngines.ThrusterGroup`: expose per-engine max thrust (for weights) if not already available. Session computes
  each group's effective throttle (thrust-weighted mean of its engines' output fractions).
- `PoweredPhysics` (and `FlightSession`'s powered call): optional per-group effective throttle map replacing the
  vessel throttle for that group's thrust, flow and `t_fire`. When absent or equal to throttle for every group, results
  must be **bit-identical** to before: test a rocket fixture stepped N times both ways and compare state exactly
  (this is the one place `==` on doubles is right — it asserts the code path, not a computation; say so in a comment).
  Make sure a group with effective throttle > 0 while the vessel throttle is 0 still burns (the gate on vessel
  throttle at the top of the step must look at the effective throttles).
- `EngineThrustFractions` (EC draw) uses the output fraction.
- Tests (`EngineSpool092Tests.cs`): turbofan fixture 0 → 1 reaches 63% ±5% of its full thrust at `1/0.2 = 5 s`;
  cut 1 → 0 falls to 37% at `1/0.4 = 2.5 s`; a solid booster is ≥ 99% within 0.5 s; a rocket without keys is
  identical with the feature on.
- `dotnet test` green. Stop and report.

## Milestone 4 — harness

Add to `PeriapsisHarness` (C# 9, return strings, sim types only inside method bodies):

- `DescribeEngines()`: one line per engine of the primary: part name, id, mode (`engineID` or `-`), auto-switch,
  target, output fraction, current thrust kN, jet scale.
- `SetEngineMode(string partNameOrId, bool secondary)`, `SetEngineAutoSwitch(string partNameOrId, bool on)` — through
  `PartActions`, the same path as the UI.
- `SpoolReport(double seconds, double throttleFrom, double throttleTo)`: holds `throttleFrom` until steady, then steps
  the session at 0.02 s with `throttleTo`, printing time, mean output fraction, thrust every 0.5 s.
- `ClimbReport` gains the primary's engine modes in each line.
- **Acceptance (must be in the report):** after a Unity recompile, call `DescribeEngines()` via `Unity_RunCommand`
  and show its output (a positive compile check, see AGENTS.md). Grep changed `.cs` files under `unity/` for lines
  starting with `"`.
- Stop and report. Do not commit.

## Conventions

- Mass units per AGENTS.md; no `==` on doubles except the deliberate bit-identity test.
- Labels `[C]`/`[P]`/`[H]` in doc comments where a rule is chosen, as 091 did.
- No trademarks in prose or identifiers; `engineID` values and part names are data literals.
- Run `powershell -File unity/sync-plugins.ps1` after sim changes, before any Unity check.
