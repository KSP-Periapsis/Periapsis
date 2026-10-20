# 430-part-breakage.md - Legs, wheels and solar panels break; engineers repair them

**Status:** IMPLEMENTED (2026-10-20), branch `430-part-breakage`. Shared `sim/` and `data/` plus the Godot head (Unity frozen, ADR-017). Turns the stub `backlog/part-breakage.md` (written with plan 408) into a plan. Builds on plan 408 (the level gates `CrewTraits.LegRepairRefusal`, `WheelRepairRefusal`, `SolarRepairRefusal`), 332 (extended panels break in the air), 341 and 105 (wheels, suspension, legs) and 333 and 388 (impacts and crash tolerance).

## Goal

A landing leg or a wheel that carries more than its config allows breaks: it is not drawn, gives no suspension, contact or drive, and stays broken in the save. A solar panel torn off by the air stays on the craft, broken. A person outside who is an engineer of the right level, within reach, gets a Repair action in the part window: legs at level 2, wheels at level 3 (owner observations, `[P]`), solar panels at level 4 (an owner design choice, not the original's; level 5 from plan 433). A repaired panel comes back retracted.

## Sources

1. **The install `[C]`** (census recorded in the stub, 2026-10-20): `ModuleWheelDamage` on 13 parts with `stressTolerance` (99,999,999 on 3 parts, 560 to 55,000 on the others), `impactTolerance` (150 on a wheel, 1000 on 2 parts) and `damagedTransformName` (4 parts). **No key names an overheat or motor-burnout limit** on `ModuleWheelMotor` (grep over the install: none of `overheat`, `OverheatTemp`, `heatDamage`), so nothing breaks from heat or from a motor here.
2. **Owner observations `[P]`:** repair levels (legs 2, wheels 3); an engineer repairs; the repair is an action on the part outside.
3. **Owner design choice:** panels at level 4; a repaired panel returns retracted.
4. **`[H]` (the config gives numbers, not units or times):** the load limits are kilonewtons of the load on one wheel; a load above the stress limit must last 0.5 s to break the part; the impact limit applies in the first second after the wheel touches the ground (a landing). Both are named constants in `PartBreakage` and say `[H]` at the declaration.

## Solution

- **Data.** `WheelSpec` carries `StressTolerance`, `ImpactTolerance` and `DamagedTransformName` from `ModuleWheelDamage`; `StressLimitKilonewtons` and `ImpactLimitKilonewtons` are null when the module is absent or the value is 10^7 or more.
- **Rules.** `PartBreakage` (sim/Craft): `Advance` takes a wheel's load, how long it has touched the ground and the step, keeps the overload timer and says whether it breaks; `BreakableKind` says leg, wheel or panel (a landing leg is `WheelKind.Leg`, every other wheel module including retractable gear is a wheel; panels are the deployable solar panels).
- **State.** A sparse `BrokenParts` map (part instance id to true) on `WorldVessel` and `FlightVesselSnapshot`, saved as `PERIAPSIS_BROKEN_PARTS` like the other per-part flags, kept through merge, dock, undock, decouple and part removal like them; `World.SetBrokenParts`.
- **Session** (`DemoFreePlaySession.Breakage.cs`). Every ground-contact step feeds each element's load to `ApplyWheelLoad` (also the seam for tests and the harness). `BreakPart` sets the flag, retracts a panel and posts a message. `SelectWheelParts` skips broken parts, so a broken leg or wheel is no contact element from the next step: no suspension, no drive, no support. `SetDeployState` and the leg toggle refuse a broken part; its menu entry is greyed "broken". The air path of plan 332 now breaks a solar panel (kept on the craft, retracted, broken); antennas and radiators were still torn off whole here, until plan 433 made them break the same way. **Plan 433 also moved the solar-panel repair level from 4 to 5** (antennas and radiators are level 4).
- **Repair.** `ActionRepairPart`, listed through plan 408's `AddCrewSkillActions` for a person outside on another craft's broken part, gated by `CrewTraits` by the part's kind and by `ReachRefusal` (the plan 405 reach). Executing it clears the flag and posts a message; a panel is already retracted. No funds or parts are consumed (not in the data). Since plan 451 a repair also uses up repair kits from the person's inventory (`[H]` count, one kit; see `451-inventory-kits-pickup.md`).
- **Godot head.** `RenderPartSnapshot.Broken`; `VesselNodes.PosePart` hides the part until it is repaired. `damagedTransformName` is parsed but the head does not swap transforms yet (owner item: how the broken look is meant to read).

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Parts/WheelPartData.cs` | Modify | read `ModuleWheelDamage` |
| `sim/Craft/PartBreakage.cs` | New | the rules |
| `sim/Presentation/DemoFreePlaySession.Breakage.cs` | New | break, repair, per-step check |
| `sim/Presentation/DemoFreePlaySession.cs`, `.Deployables.cs`, `.CrewExperience.cs`, `PartActions.cs` | Modify | skip broken wheels, panels break and stay, repair action, refusals |
| `sim/World/World.cs`, `sim/Save/FlightVesselSnapshot.cs`, `sim/Save/FlightSave.cs` | Modify | `BrokenParts` state and save |
| `sim/Presentation/RenderFrameSnapshot.cs`, `SimPresentationAdapter.cs`, `godot/Scripts/VesselNodes.cs` | Modify | broken flag to the head, hidden |
| `tests/Periapsis.Sim.Tests/PartBreakage430Tests.cs`, `DeployableBreakage332Tests.cs` | New / modify | thresholds, save, gates, range |
| `docs/...` | Modify | `35`, `00-project-plan`, backlog stub removed |

## Verification

Hand-worked from the rules above: the config limits parse (99,999,999 is none); a load at the limit is not over it; over the stress limit it breaks after 0.5 s and a relief resets the clock; over the impact limit it breaks in the first second of contact and not later or in the air; a part with no limits never breaks; a broken wheel leaves the contact readouts; a broken panel is retracted and cannot deploy; the flag is saved only when something is broken and loads back; repair by level (engineer 0, 8, 16, 32 points: leg, wheel, panel in turn; a pilot never), out of reach refused, not broken refused, only a person outside; repair clears the flag and a panel is retracted. Regression: plan 332 test updated (the panel stays, broken); ground contact, gear, hull contact, EVA, crew and flight-save classes and the full `dotnet test`.

## Not built (owner items)

Heat and motor burnout (no key in the data); what a broken leg does to the craft beyond giving no support (collapse, lean); the broken look (a `damagedTransformName` swap or a visible wreck instead of hiding); whether a repair costs anything or leaves wear; (antennas and radiators breaking instead of being torn off is decided: plan 433); the unit and the time constants marked `[H]`.
