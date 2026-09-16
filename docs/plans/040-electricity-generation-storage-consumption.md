# 040-electricity-generation-storage-consumption.md — Vessel electrical system

**Status: PLAN.** Companion task doc: `docs/plans/040-electricity-generation-storage-consumption-task.md`.
Builds on the resource system already in place (`ResourceInventory`, `ResourceDefinition`,
`ResourceTank`, `SimpleThruster`'s existing `Drain` path). **No prior plan** models EC; it is
currently a ghost resource — defined in the definitions table but completely absent from any
session logic.

**Depends on:** 021d (reaction wheels and RCS — its `ReactionWheelData` reader already reads a
`ModuleReactionWheel`'s nested `RESOURCE { name = ElectricCharge }` but explicitly says torque is
free), and the `ElectricCharge` `ResourceDefinition` in the stock config (already confirmed, see
`docs/09` §1.6).

**Blocks:** 021d's own Future Enhancement 2 (reaction-wheel EC constraints), any future plan that
adds deployable parts (solar panels, lights, comms antennas, science instruments), and M5's
"resources, thermal, comms" umbrella.

## Goal

A craft with solar panels charges its vessel's EC buffer while exposed to sunlight and drains it
when powered modules draw; a craft with only batteries runs until the buffer empties; a craft
with neither has zero EC availability. Solar-panel output falls off with the cosine of the
sun-to-panel angle; a panel rotated away from the sun produces less. Recharging, depletion, and
generator cut-off are all in-game, not just in the UI.

## Current state

- `ResourceDefinitionConfig` already knows about `ElectricCharge`: density 0, `STAGE_PRIORITY_FLOW`,
  transfer `PUMP` (`docs/09` §1.6, the 10-of-10 definitions table is fully confirmed).
- `ResourceInventory.Drain` and `ResourceTank.TryDrain` can move EC units, but nothing ever
  calls them for EC — no generator writes into the vessel inventory, no consumer reads from it.
- `ReactionWheelData` reads `ModuleReactionWheel` but explicitly documents (in its own remarks)
  that EC is a simplification left out: "torque is available whenever the part is present."
- Solar-panel, battery, light, and comms-module data are entirely unmodelled; the only
  encounter is a count of 212 `ModuleGenerator` instances in the staging census.

## What needs to be modelled

### Solar-panel generation

A `ModuleSolarPanel` produces EC while deployed and sun-facing. The module's data keys are
`GenerateAction` (bool) and `generateAction` / `output` or equivalent — read against the
actual stock part `.cfg` to confirm the key name. The module's declared generation rate is
*already* in EC units per second (not watts) — there is no voltage layer, no watt-to-EC
conversion. The rate is a raw EC-unit-per-second value from the config. Directional
dependence is a cosine factor between the panel's normal axis and the sun direction at the
panel's position. A panel pointed straight at the sun is at full rate; parallel to the sun
is zero.

### Battery storage

A `ModuleBattery` or `ModuleBatteryDischarger` carries a `maxCharge` (capacity in EC units) and a
`dischargeDepth` (fraction of capacity that may be drawn — typically 0.9). All batteries on the
vessel contribute to and draw from the same shared EC buffer simultaneously — there is no
flow-mode or tiered ordering. A craft with no batteries has zero EC and no source; consumers
cannot succeed even if generators are present and producing.

### EC consumers

Lighting (`ModuleLight`), comms (`ModuleComms`, though comms-range itself is M5 scope), and any
future EC-draw module consume a per-second rate read from its module data. The rate is already
in EC units per second — no conversion. Whether a specific module is actually drawing at a
given tick is gated by player activation state (lights toggled on, comms active) — this plan
wires the *capacity* and *rate* into the sim; the player-facing toggle lives in the UI layer,
whose integration is scoped into this plan's wiring.

### Recharge / drain interaction

The vessel carries one EC `ResourceTank`. At each physics tick:
1. Generated EC units are added to the tank up to the tank's max capacity.
2. Active consumers are deducted in a single pass.
3. If the tank reaches 0 while consumers are still active, those consumers produce no effect
   that tick (silently — not an error).

Generation and consumption rates are both in EC units per second, directly from the module
data. No voltage, no wattage conversion — just EC units in and EC units out.

## Solution

### Data layer: three new readers

Same corpus-validated discipline as `ReactionWheelData`, `RcsData`, and `LiftingSurfaceData`:
confirm module names and key names against actual stock `.cfg` files before writing the parser.

- **`data/Parts/SolarPanelData.cs`** — parses `MODULE { name = ModuleSolarPanel }` and
  `MODULE { name = ModuleDeployableSolarPanel }`. Extracts:
  - `GenerateAction` (bool — whether the part produces when active)
  - `chargeRate` (EC units per second at rated output; the rate is directly in EC units,
    not watts — no voltage conversion)
  - `deployAngle` (normal axis in the part local frame — defaults to +Y, the stack direction)
  Part has no entry when the module is absent or `GenerateAction != True`.

- **`data/Parts/BatteryData.cs`** — parses `MODULE { name = ModuleBattery }` and
  `MODULE { name = ModuleBatteryDischarger }`. Extracts:
  - `maxCharge` (EC units capacity)
  - `dischargeDepth` (fraction drawable; defaults to 0.9 if absent)
  - `chargeRate` (EC units per second when plugged into the charging path; defaults to
    `maxCharge` if absent, i.e. full capacity per tick)
  Part has no entry when the module is absent.

- **`data/Parts/EcConsumerData.cs`** — parses `MODULE { name = ModuleLight }` and any other
  module type whose `name` is confirmed to consume EC at a known per-second rate. Extracts:
  - `rate` (EC units per second while activated)
  - `name` (module type — to support multiple consumer types with different parsing)
  Part has no entry when the module is absent.

### Sim layer: electrical state and engine

- **`sim/Resources/ElectricalState.cs`** — `readonly record struct` with `Charge` (current EC
  units), `MaxCharge` (total vessel battery capacity), and `IsDepleted`. Charge is always clamped
  to `[0, MaxCharge]`. `Charge == 0 && IsDepleted == true` when the tank is empty;
  `MaxCharge == 0` means the vessel has no batteries at all.

- **`sim/Resources/ElectricalSystem.cs`** — pure static class, no state of its own.
  - `SumBatteryCapacity(partsByName, batteryDataByPartName)` — total `MaxCharge` across a
    vessel's batteries; the vessel's inventory max capacity for `ElectricCharge`.
  - `BuildSolarGenerators(partsByName, solarDataByPartName, vesselPose, sunDirection)` —
    per-part generator entries with effective output after sun-angle attenuation.
    Sun direction is the unit vector from vessel to sun in vessel body frame (the caller
    — `DemoFreePlaySession` or `tools/Headless` — provides it).
  - `Step(state, generators, consumers, deltaTime)` — adds generated EC up to `MaxCharge`,
    then deducts consumer draw, clamps, and returns `(ElectricalState, bool depletedAfter)`.
    No voltage parameter — rates are already in EC units per second.

- **`sim/Resources/EcConsumerEntry.cs`** — part-name keyed list of active EC consumers for the
  current vessel, each carrying a per-second rate. Built each tick from `EcConsumerData` joined
  against a vessel's parts plus the player activation state.

### Session wiring

- **`sim/Presentation/DemoFreePlaySession.cs`** — reads the new readers at spawn, assembles an
  `ElectricalState` alongside the existing `ResourceInventory`, and threads it through the
  powered step:
  - Solar generation adds to EC at the computed rate per tick.
  - Consumer draw deducts from EC; if depleted, active consumers are silently no-ops that
    tick and the next.
  - The vessel's `ResourceInventory` is given a max capacity for `ElectricCharge` equal to the
    summed battery capacity (a craft with no batteries has an EC tank of size 0 — impossible
    to charge or drain).

- **`sim/Resources/ResourceInventory`** — extends its constructor to accept an initial EC tank
  capacity alongside other tanks; the existing `Tanks` list keeps the same shape, a new
  `ElectricCharge` tank joins liquid fuel, oxidiser, etc.

- **`unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs`** (minimal) — wires any activation
  toggles that control EC consumers into the `ElectricalState` the session carries. This is
  a pass-through, not a UI feature; the toggles are whatever the original carries and is
  confirmed against a real part `.cfg` during implementation.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Parts/SolarPanelData.cs` | New | Parses `ModuleSolarPanel`/`ModuleDeployableSolarPanel` data |
| `data/Parts/BatteryData.cs` | New | Parses `ModuleBattery`/`ModuleBatteryDischarger` data |
| `data/Parts/EcConsumerData.cs` | New | Parses `ModuleLight` and other EC-draw modules |
| `sim/Resources/ElectricalState.cs` | New | Vessel EC buffer state (charge, maxCharge, depleted) |
| `sim/Resources/ElectricalSystem.cs` | New | Pure functions: capacity sum, solar generator build, step |
| `sim/Resources/EcConsumerEntry.cs` | New | Per-part EC consumer entry with rate |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Join readers, thread EC state through powered step |
| `sim/Resources/ResourceInventory.cs` | Modify | Add initial EC tank to constructor |
| `sim/Resources/ResourceTank.cs` | Modify | No new fields; the EC tank joins via the caller's list |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | Modify | Wire any activation toggles into session state |
| `tests/Periapsis.Sim.Tests/*` | New/Modify | Solar generation, battery depletion, consumption, sun-angle attenuation |
| `tools/Headless/Program.cs` | Modify | EC telemetry output for manual inspection |
| `docs/09-simulation-core.md` | Modify | Record the module key names and conventions actually confirmed against the corpus |

## Implementation Order

1. Three data readers (solar panel, battery, EC consumer) — corpus-validated the same way
   `ReactionWheelData` and `RcsData` were: confirm module names and key names against actual
   stock part `.cfg` files before writing the parser.
2. `ElectricalState` and `ElectricalSystem` — pure functions, tests first.
3. `EcConsumerEntry` and inventory integration with EC tank setup.
4. `DemoFreePlaySession` wiring — join readers, thread `ElectricalState` through `StepPowered`,
   apply generation and consumption each tick.
5. Full regression pass, then spec correction (`docs/09-simulation-core.md`) recording the
   module shapes and conventions actually confirmed.

## Verification

**Functional tests**
- A craft with one solar panel and one battery: in direct sunlight, EC charge increases; in
  shadow (cosine = 0), it is steady or falls via consumer draw. In direct sunlight with the
  panel rotated 90° to the sun, generation is zero.
- A craft with one battery and one light (activated): EC drains at the light's rate until empty,
  after which the light produces no effect.
- A craft with no batteries: `MaxCharge == 0`, solar generation is accepted into an empty tank
  (no-op, capacity is 0), and any consumer draw succeeds silently with no change to state
  (the tank can't hold anything).

**Regression tests**
- Staging, decoupling, and resource drain for liquid/monopropellant/Xenon paths keep working
  unchanged — the EC path is additive, not replacing any existing drain.
- A craft with no EC-capable modules flies identically to today (zero generation, zero max
  capacity, zero consumers; no failure, no state change).

**Corpus-wide acceptance**
- Each reader reports "N of [total parts with a matching `MODULE` node]" resolved. Solar panel
  and battery readers are expected to resolve the majority of their respective module types;
  `EcConsumerData` may resolve fewer, which is acceptable for an early pass (not all stock
  EC consumers are confirmed in the corpus sample).

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|------------|
| Solar-panel sun-angle depends on the panel's local-frame normal, which may be axis-aligned or arbitrary | Medium — a radially-mounted panel's normal may not be +Y | Implementer reads the confirmed normal axis from the part `.cfg` data (key names to confirm) and uses it; if no axis is found, defaults to +Y and records it |
| The exact module key names (generation rate, deploy normal, etc.) need corpus confirmation | Low — the discipline is the same as every other data reader in this project | Confirmed against actual stock `.cfg` files at implementation time; quoted data literals in the reader's remarks, not guessed at |
| Multiple battery types (charge/discharge, simple storage) may have subtly different shapes | Low — both are modelled as a shared max-capacity contributor; the distinction is cosmetic at vessel level | Both parsed into the same `BatteryData` shape; differences (e.g. charge-only vs discharge-only) are noted in code |
| EC consumer activation state (lights on/off) lives in the UI layer | Medium — the sim's `ElectricalState` needs to know what's active | Plan wires the *capacity and rate* into the sim; the UI toggle is a separate concern. The session carries a boolean per-consumer type (or a generic `IsActivated` flag); the host sets it from the player input |
| Battery self-discharge — the original game drains batteries over time even when idle | Low — a known stock behaviour not modelled here | Documented as a Future Enhancement; out of scope for this plan |

## Known simplification from 021d

`ReactionWheelData` carries a documented note that EC draw for reaction wheels is a simplification
left out. **040 closes that gap only for the parts it directly models** (solar, battery, light);
reaction-wheel EC constraints remain a Future Enhancement unless 040's data readers discover
that `ModuleReactionWheel` already carries a `RESOURCE` block with a real consumption rate, in
which case the same draining path is wired in.

## Future Enhancements

1. Per-battery state (each battery is a separate tank, not a pooled vessel-level buffer).
2. Battery self-discharge over time.
3. EC-dependent reaction-wheel gating (021d's own Future Enhancement 2, now that the sim
   carries EC state).
4. Deployable solar-panel animation from `.mu` tag 2 clips (tag 2 is decoded but not wired at runtime —
   see risk register in `00-project-plan.md` §8).
5. Comms-range model gated by EC availability (M5 scope).
6. **Fuel flow rules.** `ResourceFlowMode` (`AllVessel`, `NoFlow`, `StagePriority`) is partially
   defined and wired into RCS propellant drain, but main-engine propellant drain for
   liquid fuel / oxidiser / xenon does not yet follow the flow-mode graph. Closing this gap
   is a separate plan — same infrastructure (`ResourceInventory.Drain` with a non-default
   `ResourceFlowMode` already exists), but the main-engine path in `PoweredPhysics` needs the
   mode threaded through. EC also gains a flow-mode dimension once per-battery-state is in
   place (multi-tank EC pools need ordering rules, not just a single pooled buffer).
