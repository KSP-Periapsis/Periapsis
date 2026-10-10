# 162-engine-groups-by-propellant.md — engines that burn different propellants never share a thruster group

**Status:** DONE (2026-10-10). Groups keyed by feed set + propellant signature; the stock lander now reaches orbit from body 6.
**Branch:** `162-engine-groups-by-propellant`

## Found by the harness sweep

`Two-Stage Lander` taking off from body 6 (`AscentToOrbitReport(15000, 30, 15, 600)` after `PoweredLandingReport`):
after the side pods drop, the centre stack keeps one `LV-909`-class engine (`liquidEngine3_v2`, 60 kN, LiquidFuel +
Oxidizer) and four `sepMotor1` (solid, 8 units SolidFuel each, ~18 kN) bolted to the same centre tank. The circularise
burn planned with **132 kN** and `DescribeEngineFeed` shows `groups=1 engines=5 thrust=132000 mix=LiquidFuel:0.45+
Oxidizer:0.55`: the four solid motors were merged into the liquid engine's group and, long after their own 8 units
were gone, kept adding 72 kN while drawing the tank's liquid propellant.

Cause: `ActiveEngines.BuildThrusterGroups` keys groups by feed set only, and `BuildThruster` gives the combined group
the mix of its strongest member (`bestMix`). Any solid booster attached directly to a liquid tank (no decoupler between)
is affected, not just this craft.

## Change

Key groups by feed set **and** propellant mix signature (the engine's own propellant names and ratios, primary or
secondary mode as `IsSecondary` says). Engines with the same feed and the same mix still share a group exactly as now.
A solid motor's group drains only its own SolidFuel and goes dry when that is gone.

## Tests

- Unit: a stack with one liquid engine and four solid motors in one feed section → two groups; the solid group's mix
  is SolidFuel only; after the solid fuel is drained only the liquid group is live, with the liquid engine's thrust.
- Regression: engines of one kind in one section → one group as before (existing tests stay green).

## Acceptance (live)

Repeat the lift-off from body 6: after the motors burn out, `DescribeEngineFeed` lists the liquid group alone at 60 kN;
the circularise plan uses 60 kN.

## Outcome

- `ActiveEngines.BuildThrusterGroups` keys groups by feed set + propellant signature (names, ratios, ignore-for-Isp;
  primary/secondary mode as resolved). New `EngineGroupsByPropellant162Tests` (3; the two split tests fail on the old
  code). Data 736, Sim 2081.
- **Live, `Two-Stage Lander` lift-off from body 6:** `DescribeEngineFeed` → `groups=2`: `engines=4 thrust=72000
  mix=SolidFuel:1.00` and `engines=1 thrust=60000 mix=LiquidFuel:0.45+Oxidizer:0.55`. The motors burn out at 5 s and
  stay out. **Before: sub-orbital (Pe −1.8 km), 0 kg propellant left. After: orbit 15.3 × 11.3 km, 357 kg left.**
- Not changed: `DemoFreePlaySession.ThrustForceNewtons` is the nameplate sum of every activated engine, dry or not,
  so the harness's circularise planner still quoted 132 kN. A readout, not physics.
