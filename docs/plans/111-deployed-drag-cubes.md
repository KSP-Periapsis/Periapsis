# 111-deployed-drag-cubes.md — Gear, legs, antennas, radiators and panels drag by their deploy state

**Status:** DONE (2026-10-10). Gear, legs, antennas, radiators and panels fly the cube of their deploy state, blended in
transit; the other label families stay in the backlog stub.
**Branch:** `111-deployed-drag-cubes`
**Picks up:** backlog `deployed-drag-cubes.md` (the deployables the sim already animates; see Scope).

## Goal

A deployed radiator, antenna, solar panel, landing leg or gear drags like a deployed one, a stowed one like a stowed
one, and the drag blends while it moves, as chutes have done since plan 050.

## Problem

Parts whose drag cubes are per-deployment-state always fly one fixed label (the stowed one when there is one, else the
first), except the five chutes (plan 050, `DragCubeBlend` + `VesselDragOcclusion.CubeOverrides`). The sim has tracked
deploy state per part since plans 072/074 (`WorldVessel.DeployStates`, `DeployState.FractionTowardExtended`, launch
defaults in `DeployStateOf`), so the state exists and is not used for drag.

**Census (plan 111 throwaway tool over `PartDatabase.cfg`, 491 resolved part entries, cubes with more than one label),
label sets of the deployables the sim animates:**

| Label set | Parts | Example areas (sum of six faces, m²) stowed → deployed |
|---|---|---|
| `Retracted` / `Deployed` | 8 (all wheeled gear and landing legs) | `GearLarge` 12.35 → 20.07, `landingLeg1-2` 2.65 → 3.19 |
| `RETRACTED` / `EXTENDED_A` / `EXTENDED_B` | 20 (antennas, radiators, solar panels and similar) | `foldingRadLarge` 23.23 → 134.88, `commDish` 0.79 → 11.21 |
| `RETRACTED` / `EXTENDED_A` | 2 | `Magnetometer` 0.47 → 1.00 |

In every listed pair the deployed cube's area is the larger one, consistent with the names. In the census rows
`EXTENDED_A` and `EXTENDED_B` were equal.

## Scope

In: the three label sets above, for parts that have a deploy state in the sim (legs, gear, panels, antennas,
radiators). Out (left in the backlog stub): `A`/`B` animate-generic parts (docking ports, inflatable shield, cargo
bays), control-surface deflection (`neutral`/`fullDeflectionPos`/`fullDeflectionNeg`), part variants (`0`/`1`/…),
robotics (`0`/`50`/`100`), science deploy (`DEPLOY_A`/…).

## Solution

- A pure resolver next to `DragCubeBlend`: given a part's cube set and its fraction toward extended, return the cube to
  fly: `Retracted`→`Deployed`, or `RETRACTED`→`EXTENDED_A` (else `EXTENDED_B`), blended by the fraction with
  `DragCubeBlend.Blend`; null for any other label set.
- Session: each step, build overrides for every part with a deploy state (stored, or the launch default) whose cube set
  resolves, merged with the chute overrides (chutes win for chute parts), for the primary and for debris pieces.
  Cache per part list + deploy-state dictionary reference so a step with nothing moving costs no allocation.
- Tests: resolver cases (both families, fraction 0/0.5/1, unknown label set → null); session: the same craft's drag at
  the same airspeed is larger with a radiator deployed than stowed, by the cube difference.

## Verification

- Unit tests above. `DescentRateTests` and the ascent drag tests unchanged (their craft carry no such parts, or keep
  the stowed default).
- Live: a craft with a large folding radiator (editor-built), in flight at a fixed speed: drag force before and after
  deploying, read through the harness, rises; Kerbal X ascent unchanged within noise (its legs stay retracted).

## Outcome

- `DeployedDragCubes111Tests` (6): resolver cases; `foldingRadLarge` in a slanted 100 m/s flow at 1.225 kg/m³ drags
  29,695 N stowed, 92,995 N half deployed, 180,149 N deployed, ratio 6.067, equal to sampling the raw shipped
  `RETRACTED` / `EXTENDED_A` cubes directly. No existing test moved. `dotnet test`: Data 702/702, Sim 1818/1818.
- Live (harness-built craft: pod, tank, engine, two `landingLeg1`, two `foldingRadLarge`; new `DescribeAero` readout),
  falling stack-first: stowed drag/v² 0.567 (77.8 m/s, 5.7 km); after `DeployAll(true, "Rad")` 36.6 (54.2 m/s,
  5.3 km), the craft slowing hard, an effective CdA of ~120 m², which fits two deployed cubes of 135 m² face area
  each.
- Behaviour change to note: wheeled gear launches extended (`DeployStateOf` default), so it now flies its `Deployed`
  cube until retracted; before it always flew `Retracted`.
