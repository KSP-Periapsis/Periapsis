# 433-antenna-radiator-breakage.md - Antennas and radiators break and are repaired; repair levels

**Status:** IMPLEMENTED (2026-10-20), branch `433-antenna-breakage`. Shared `sim/` plus the Godot head (Unity frozen, ADR-017). Builds on plan 430 (part breakage), 332 (deployables break in the air), 408 (repair level gates), 425/428/429 (commnet: antenna power counted by deploy state).

## Goal

Plan 430 made landing legs, wheels and solar panels break and stay on the craft for an engineer to repair; deployable antennas and radiators were still torn off whole by the air (plan 332). Two owner decisions (2026-10-20), both design choices that improve on the original:

1. **Deployable antennas and deployable radiators (cooling panels) break like solar panels.** They stay on the craft, retracted and broken, and stop working: a broken antenna contributes no antenna power, a broken radiator no draw/cooling. The state is saved with the vessel.
2. **Engineer repair levels:** antennas and radiators at level 4; solar panels move from level 4 to level 5. Legs (level 2) and wheels (level 3) are unchanged.

## Solution

- `BreakableKind` gains `Antenna` and `Radiator`; `BreakableKindOf` classifies a part by the same tests the part window uses (`IsAntennaName`, `IsRadiatorName`).
- `BreakExtendedDeployables` (the plan 332 air path) sends every over-tolerance extended panel, antenna or radiator to `BreakPart`; the tear-off branch (`World.RemoveParts`) is gone. `BreakPart` retracts a panel, antenna or radiator and sets the saved `BrokenParts` flag; deploy actions refuse a broken part ("broken") as for a panel.
- **Antenna power.** A broken antenna is retracted, so the commnet count (deploy state) already drops it; `AntennaSummaryOf` also checks the flag explicitly, and science transmission refuses a broken antenna ("the antenna is broken").
- **Radiator.** The sim has no radiator cooling model (census: only `ModuleActiveRadiator`'s charge draw exists), so "no cooling" is realised as: a broken radiator draws no charge (`EcPoolSnapshot.Build`/`ElectricalSystem.BuildSnapshot` take an optional `brokenParts`; the part power line is hidden). `BreakPart` rebuilds the snapshot for the primary vessel. If a cooling model is added later it must skip broken radiators.
- **Repair.** `CrewTraits.AntennaRepairMinLevel` 4, `RadiatorRepairMinLevel` 4, `SolarRepairMinLevel` 5, with `AntennaRepairRefusal` and `RadiatorRepairRefusal`; `RepairRefusal` switches on the kind. A repaired antenna or radiator comes back retracted.
- **Godot head.** No change: `RenderPartSnapshot.Broken` already hides any broken part. The `deploy-debug` flight check (stale since plan 430) now expects the panel to stay on the craft, broken, with the "broke" message.

## File Changes Summary

| File | Change |
|------|--------|
| `sim/Craft/PartBreakage.cs` | `Antenna`, `Radiator` kinds |
| `sim/Crew/CrewTraits.cs` | levels and refusals |
| `sim/Presentation/DemoFreePlaySession.Breakage.cs`, `.Deployables.cs`, `.CommNet.cs`, `.ScienceTransmit.cs`, `.PowerLines.cs`, `DemoFreePlaySession.cs` | break, repair, no antenna power, no radiator draw |
| `sim/Resources/EcPoolSnapshot.cs`, `ElectricalSystem.cs` | `brokenParts` skips a broken active radiator |
| `godot/Scripts/Hub/DeployDebugCheck.Flight.cs` | harness expectation |
| `tests/...PartBreakage430Tests.cs`, `ElectricalSystem076Tests.cs`, `CrewExperience408Tests.cs` | gates, antenna/radiator break, air break, snapshot |
| `docs/35-crew-experience.md`, `docs/00-project-plan.md`, `docs/plans/408-...`, `430-...` | levels and behaviour |

## Verification

Hand-worked: repair by engineer XP 0, 8, 16, 32, 64 (levels 0 to 5) gives leg, wheel, antenna and radiator, panel in turn at levels 2, 3, 4, 4, 5; a pilot never. An extended antenna counts in the direct-antenna power; broken it counts 0 and cannot be deployed; a broken radiator's power line vanishes and the snapshot draw falls by its rate; air above tolerance (2.5 kPa against 2) leaves both on the craft, broken and retracted, and a second call breaks nothing. Repair clears the flag and the part is retracted.

## Not built

A radiator cooling model (none exists); the broken look (the part is hidden, as for panels); what a repair costs.
