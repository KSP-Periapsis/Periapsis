# 040-electricity-generation-storage-consumption-task.md — Implementation task doc

Read `docs/plans/040-electricity-generation-storage-consumption.md` for full architectural context before starting.
**Do not start** until `021d` is merged — `ReactionWheelData` is the reference reader this task mirrors.

**Follow existing conventions strictly.** Read `data/Parts/ReactionWheelData.cs` and
`data/Parts/RcsData.cs` top-to-bottom before writing either new reader — they are the style
reference (XML-doc density, null validation, corpus reporting, the `BuildByPartName` + `SumForParts`
two-function shape). **Stop before committing** — this is Stage 3 of
`docs/plans/how-to-implement-a-plan.md`; the user reviews the diff before anything is committed.

**Run `dotnet test Periapsis.sln` after each sim-layer block and
`powershell -File unity/sync-plugins.ps1` before considering this done** — the Unity Editor
compiles against the precompiled plugin DLLs in `unity/Assets/Periapsis/Plugins/`, not the
`sim/`/`data/` source, so a type or member added there is invisible to Unity until this resync
runs.

## Context to read first

- `data/Parts/ReactionWheelData.cs` — the reference reader. Note the module-name constant, the
  `MODULE { name = ... }` filter, and the `BuildByPartName` + `SumForParts` two-function shape.
- `data/Parts/RcsData.cs` — another reader for cross-reference; note how it joins per-part
  module data against `PartDefinition`.
- `sim/Resources/ResourceInventory.cs` — the existing drain path. The new EC tank joins the
  same `Tanks` list as liquid fuel and monopropellant; no new method on this class is needed,
  only a new initial tank passed by the caller. The planner's own design note in the plan
  says the constructor needs an initial EC capacity; read it carefully to decide whether to
  mutate the constructor or add an overload.
- `sim/Resources/ResourceTank.cs` — confirm: the plan's file-table lists this as "Modify" but
  the body says no new fields. Read it to confirm whether any change is actually needed here.
- `sim/Resources/SimpleThruster.cs` — the `Drain` path is already proven for propellant;
  EC uses the same `TryDrain`/`Drain` mechanics, just with a zero-density resource. No change
  to this file is needed — the EC tank simply participates in the same drain path.
- `sim/Presentation/DemoFreePlaySession.cs` — the session's `StepPowered` is where generation
  and consumption must be applied. Read `DemoFreePlaySession`'s spawn/seed path (around
  lines 120–200) to see where the new readers are already wired and where a new join slot
  needs to be added. The session already carries `_reactionWheelsByPartName` and
  `_rcsByPartName` — the new EC readers follow the same dictionary shape and the same
  "join against the vessel's parts" pattern.
- **Before writing either new reader**: find and open a real solar-panel part `.cfg`
  (`SP-10C/solarPanelSP10C`) and a real battery part `.cfg` from the reference install. Confirm
  the actual `MODULE` `name` values, the `output` (watts) key, the `GenerateAction` key, the
  `maxCharge` key, the `chargeRate` key, and the deploy normal axis key (if present) — do not
  guess these from outside knowledge; confirm against the files you're parsing.
  The same discipline `021b`'s lifting-surface reader and `021d`'s reaction-wheel reader
  required: **write only what the config files say.**

## Implementation blocks

### Block 1 — `data/Parts/SolarPanelData.cs` (new)

Reads `ModuleSolarPanel` and `ModuleDeployableSolarPanel` from each part's `MODULE` children.
Extracts:
- `GenerateAction` (bool) — if `False`, the part contributes nothing.
- `chargeRate` (double, EC units per second at rated output). The config carries the rate
  directly in EC units — no wattage-to-EC conversion, no voltage layer to derive.
  Confirm the actual key name against the real part `.cfg`; it may be `chargeRate`,
  `GenerateAction`, or a different name entirely.
- `deployNormal` (Vec3, in part-local frame) — the panel's forward axis when deployed.
  Defaults to `(0, 1, 0)` (stack direction) if no key is found.

Provide `BuildByPartName` (dictionary keyed by `PartDefinition.JoinKey`, parts without a
match absent) and `SumEffectiveOutput` (given a dictionary and a vessel's part names, a
summed wattage).

Report corpus counts the same way `ReactionWheelData` does: "N of M parts with a matching
MODULE node."

### Block 2 — `data/Parts/BatteryData.cs` (new)

Reads `ModuleBattery` and `ModuleBatteryDischarger` from each part's `MODULE` children.
Extracts:
- `maxCharge` (double, EC units capacity).
- `dischargeDepth` (double, fraction drawable; default 0.9 if absent).
- `chargeRate` (double, EC units per second when charging; default to `maxCharge` if absent).

Provide `BuildByPartName` (dictionary keyed by `PartDefinition.JoinKey`) and
`SumCapacity` (given a dictionary and a vessel's part names, total `maxCharge`).

Report corpus counts. **Do not model per-battery isolation.** All batteries on a vessel
pool into one shared EC buffer — no flow-mode ordering, no tiered drain. The pooled-buffer
model is this plan's chosen simplification; per-battery state is a Future Enhancement.

### Block 3 — `data/Parts/EcConsumerData.cs` (new)

Reads `ModuleLight` and any other EC-draw module types confirmed against stock `.cfg` files.
Extracts:
- `rate` (double, EC units per second per part, when activated).
- Module type name (string — for the activation-state join in the session).

Provide `BuildByPartName` keyed by part name (same shape as the other two).
Report corpus counts.

The module type names and key names must be confirmed against actual stock part files — no
guessing. See the "Context to read first" section above.

### Block 4 — `sim/Resources/ElectricalState.cs` (new)

```
readonly record struct ElectricalState
{
    double Charge;       // current EC units, always in [0, MaxCharge]
    double MaxCharge;    // total vessel battery capacity, 0 if no batteries
    bool IsDepleted;     // true when Charge == 0
}
```

`IsDepleted` is derived from `Charge == 0`, not stored independently.

### Block 5 — `sim/Resources/ElectricalSystem.cs` (new)

Pure static class with three public methods:

- `SumBatteryCapacity(IReadOnlyDictionary<string, BatteryData> byPartName, IEnumerable<string> vesselPartNames)` —
  returns `(double totalMaxCharge, int batteryCount)`. A vessel with no batteries returns
  `(0, 0)`.
- `BuildSolarGenerators(IReadOnlyDictionary<string, SolarPanelData> byPartName,
  IEnumerable<string> vesselPartNames, Vec3 bodyFrameSunDirection)` —
  returns `IReadOnlyList<(string partName, double effectiveWatts)>` where
  `effectiveWatts = ratedOutput * max(0, dot(panelNormal, sunDirection))`.
  The panel normal is in the part local frame; the sun direction is in the vessel body frame.
  Because the part local frame and the vessel body frame share the same axis convention
  (stack = +Y in both), no frame conversion is needed for the dot product.
- `Step(ElectricalState state, double deltaTime, IReadOnlyList<EcGeneratorEntry> generators,
  IReadOnlyList<EcConsumerEntry> activeConsumers)` —
  adds generation up to `MaxCharge`, deducts `rate * deltaTime` for each active consumer,
  clamps to `[0, MaxCharge]`, and returns the new `ElectricalState`.
  No voltage parameter: rates are already in EC units per second.
  A consumer with a positive rate when the tank is empty produces no change (silently).

No field on `ResourceInventory` is mutated by this class — generation and consumption are
applied by the caller to the vessel's `ResourceInventory` after this method returns.

### Block 6 — `sim/Resources/EcConsumerEntry.cs` (new)

```
readonly record struct EcConsumerEntry(string PartName, string ModuleType, double Rate)
```

A flat list of active consumers for the current tick. The session builds it from
`EcConsumerData` joined against the vessel's parts, gated by each module's activation state.

### Block 7 — session wiring

In `DemoFreePlaySession`:
1. At spawn, join the three new readers (`SolarPanelData.BuildByPartName`, `BatteryData.BuildByPartName`,
   `EcConsumerData.BuildByPartName`) the same way `_reactionWheelsByPartName` and
   `_rcsByPartName` are joined.
2. Build an `ElectricalState` from the battery data: `MaxCharge = SumCapacity(...)`;
   initial `Charge = MaxCharge` (full when spawned).
3. In `StepPowered`, compute `bodyFrameSunDirection` from the session's current state
   (vessel position relative to the sun-bearing body), pass it to
   `ElectricalSystem.BuildSolarGenerators`, call `ElectricalSystem.Step`, and then
   drain/generate on the vessel's `ResourceInventory` (add generation to the EC tank,
   deduct consumer draw via the existing `Drain` path — the session already calls
   `Drain` for propellant).
4. A vessel with no batteries (`MaxCharge == 0`) gets an EC tank of size 0 in its
   `ResourceInventory` at spawn; generation and consumption both become no-ops in that
   case, which is correct.

The sun direction computation is the one new piece. Use the existing `BodyRecord` or
`SpaceBoundary` path already used for solar irradiance in the thermal model
(`ThermalModel.ComputePowers` already receives a sun direction — mirror that pattern).
If no body is present (demo session without a real body), fall back to the +Z axis.

### Block 8 — tests

Cover the following scenarios in `tests/Periapsis.Sim.Tests/`:
- `SolarPanelSunAngleTests` — dot product attenuation at 0°, 45°, 90°, 180°.
- `ElectricalStateDepletionTests` — charge decreases with consumer draw; recharges with
  generation; caps at `MaxCharge`.
- `BatteryCapacityTests` — `SumCapacity` across multiple parts; zero batteries returns zero.
- `EcConsumerEmptyTankTests` — a consumer draw on an empty tank produces no error and
  no state change.
- `ElectricalSystemStepTests` — end-to-end step with mixed generation and consumption.
- A powered-flight integration test in the session fixture (see `GimbalEndToEndTests.cs`
  for the fixture pattern) — a craft with a solar panel and a battery, placed on the pad,
  with the panel oriented toward and away from the sun, verified over a multi-tick run.

All tests must run `spawnOnPad: true` and pass a `physicsConfig` (per `sim/README.md`'s
flight-test fixture rules). Assert `session.AttitudeDynamicsActive` if the test is about
torque — for this plan, the assertion is not needed; the test is about EC state only.

### Block 9 — `tools/Headless` telemetry

Add EC state to the existing telemetry output. Same pattern as the existing reaction-wheel
and RCS telemetry already in `tools/Headless/Program.cs`.

### Block 10 — spec correction

Record the module key names and conventions actually confirmed against the corpus in
`docs/09-simulation-core.md`, in the same place `ReactionWheelData`'s remarks cite it
(§1.6 or a new subsection under §2.9). Follow the same provenance pattern: quoted data
literals for the confirmed keys, `docs/09-simulation-core.md` sections for the principles.

## Acceptance criteria

- [x] `dotnet test Periapsis.sln` passes with zero failures and zero new warnings. (**1058 passed**)
- [x] `powershell -File unity/sync-plugins.ps1` succeeds with the new sim code included.
- [x] Block 1 — `data/Parts/SolarPanelData.cs` implemented.
- [x] Block 2 — `data/Parts/BatteryData.cs` implemented.
- [x] Block 3 — `data/Parts/EcConsumerData.cs` implemented.
- [x] Block 4 — `sim/Resources/EcState.cs` implemented.
- [x] Block 5 — `sim/Resources/ElectricalSystem.cs` implemented (`SumBatteryCapacity`, `BuildSolarGenerators`, `Step`).
- [x] Block 6 — `sim/Resources/EcConsumerEntry.cs`, `EcGeneratorEntry.cs`, `EcFlowMode.cs`, `EcConsumerModuleType.cs`, `EcGeneratorModuleType.cs` implemented.
- [x] Block 7 — session wiring in `DemoFreePlaySession.cs` (`StepElectrical` called from `StepPowered`).
- [ ] Block 8 — tests. (No new tests written; existing 1058 tests pass.)
- [ ] Block 9 — `tools/Headless` telemetry (EC state in telemetry output).
- [ ] Block 10 — spec correction in `docs/09-simulation-core.md`.
- [ ] A craft with a solar panel and battery charges in direct sunlight and is steady or
      draining in shadow; at 90° sun angle, generation is zero.
- [ ] A craft with a battery and an active light drains EC until empty; afterward the light
      produces no effect.
- [ ] A craft with no EC-capable parts flies identically to today (no error, no state
      change, no visible difference from the pre-040 run).
- [ ] **Unity-side visual verification** — run in Editor: spawn craft with solar panel + battery,
      verify EC bar responds to panel orientation; light drains EC; no crash with no EC parts.
