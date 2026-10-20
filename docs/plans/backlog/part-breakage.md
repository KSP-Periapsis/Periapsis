# Backlog stub: parts that break and the repairs that fix them

**Status:** stub (written with plan 408, 2026-10-20). Needs the next plan number when picked up. Godot head and shared `sim/` and `data/`; Unity is frozen.

## Goal

Landing legs and wheels break from an overload or an impact over the limits their cfgs state, show as broken, and cannot be used until an engineer repairs them on EVA at the level the owner observed: a landing leg at engineer level 2, a wheel at level 3, and, by an owner design choice that the original does not have, a broken solar panel at level 4. Plan 408 built the gates (`CrewTraits.LegRepairRefusal`, `WheelRepairRefusal`, `SolarRepairRefusal`) and the level an engineer has; this stub is the other half, a part that can be broken and a repair action that restores it.

## What exists

- **Breakage today:** only plan 332: extended solar panels, antennas and radiators are **torn off whole** by the air (`DeployableBreakage.BrokenByAir`), the part is removed from the vessel and there is no broken state to repair. Parts are destroyed by impact (plan 388) and overheating (plan 358 family), also removed. Legs and wheels never break.
- **Repair gates and the engineer's level:** plan 408 (`docs/35` section 3).

## Data the cfgs carry (census over the install, `GameData/Squad/Parts`)

- **Wheels and legs:** `ModuleWheelDamage` on 13 parts (3 landing legs, 6 gear, 4 rover wheels) with `stressTolerance` (99,999,999 on 3 parts, i.e. unbreakable by stress; 560 to 55,000 on the others), `impactTolerance` (150 on a wheel, 1000 on 2 parts), `damagedTransformName` (4 parts name the transform that shows the damage) and the deflection and slip keys. `ModuleWheelBase`, `ModuleWheelSuspension` on the same 13, `ModuleWheelBrakes` on 9, `ModuleWheelSteering` on 6, `ModuleWheelMotor` on 4.
- **Motors:** `ModuleWheelMotor` keys are the drain, drive response, speed limit and the electric charge curve; **no key names an overheat or burnout limit** (grep over the install: none of `overheat`, `OverheatTemp`, `heatDamage`).
- **Part-wide:** `crashTolerance` on 357 part files (the part is destroyed above it, in use by plan 388), `breakingForce` and `breakingTorque` on the attach joints.
- **Solar panels:** `ModuleDeployableSolarPanel` on 11 parts with `impactResistance`, `impactResistanceRetracted`, `isBreakable` (false on 2).

## What is owner observation

Everything about the behaviour: whether a leg breaks on a hard landing or only a wheel on lateral load, what a broken leg or wheel does (collapses, locks, stops supporting), the visual (the 4 `damagedTransformName` parts have one), whether a motor can burn out and at what, whether a repair restores full health or leaves wear, what a repaired panel does (the owner chose: returns to retracted and working), and which other parts break in the original that the sim lacks (antennas and radiators already break per plan 332 but are removed rather than broken; engine and tank failures are not in stock).

## Repairable parts as decided so far

Landing legs (engineer level 2 `[P]`, owner), wheels (level 3 `[P]`, owner), solar panels (level 4, an owner design choice, not the original's).

## Pieces

1. A broken flag per part (`WorldVessel` map, saved with the vessel as plan 405 and 332 do for other per-part state), and the breaking rule from `stressTolerance` and `impactTolerance` on touchdown and on lateral load.
2. A broken look in the Godot head (the `damagedTransformName` transform where there is one).
3. A repair action in the part window of a person outside, within reach, gated by `CrewTraits`; the panel keeps its place and returns to retracted instead of being removed by the air (a change to plan 332: the part stays, broken).
4. Tests: a leg over its limit breaks, a repair at level 1 is refused, at level 2 restores it; the same for wheel and panel; save and load keep the flag.
