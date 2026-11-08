# Plan 1584: ASAP shows for every planet target, and the star-orbit plan is the cheapest phasing transfer

**Branch:** `1584-asap-checkbox-visibility`. Owner reports 2026-11-08 (no approval stop).

## Problem

- The Transfer panel's ASAP checkbox was hidden when the player planned through the Target row, and when the craft orbited the star (the planet is then a body of the craft's own sphere, not "interplanetary").
- From a star orbit close to the innermost planet's, the planner gave a node at +24 days costing about 4,000 m/s. The owner reached an encounter with about 500 m/s by hand, with a phasing orbit over 3 to 4 turns.

## Change

- `TransferToolModel.VisibleOptions(hasBody, bodyIsPlanet)` (pure): ASAP for a planet, in-plane for a moon or nothing planned to. `IsInterplanetaryTarget` now means "the body orbits the star" (`HohmannPlanner.IsPlanetOfStar`), whatever the craft orbits; `TransferPlanBodyId(useTargetRow, selected)` names the body from the list or the Target row.
- `Lambert.TrySolve` takes a number of whole turns and a branch (multi-turn conics; the lower and upper branch of the flight time).
- `OrbitOverlapTransfer` searches flights of up to 4 turns, departures over the synodic period of the two orbits (at least the craft's period, at most 16 of them; the owner's rule: the default is the cheapest plan however long the wait), polishes the best 6 local minima, and with ASAP takes the earliest departure row within `CheapestTransfer.AsapCostFactor` of the cheapest. `HohmannPlanner.TryPlanToBody` uses it first for a planet target from a star orbit whose range is near the target's orbit radius (0.75 x periapsis to 1.33 x apoapsis), else the older aim first with this as the fallback.
- Not drawn: the map's one-orbit path preview does not reach an arrival several turns later, so a phasing plan shows no encounter patch (the plan's closest approach and the arrival miss are checked in tests).

## Outcome

Stock innermost planet, craft 4.29 by 6.44 Gm (100 Mm outside the planet's semi-major axis), 1 radian along: default 68 to 93 m/s at +138 d, ASAP 88 to 111 m/s at +79 d (earlier default measured with a one-turn search: 253 m/s; the previous planner: about 4,000 m/s in the owner's case). A planning call takes about 1.3 to 2.5 s (parallel over departure rows).
