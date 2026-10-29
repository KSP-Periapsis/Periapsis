# 739-map-markers-target.md - Map markers with a target vessel

## Goal
With a target vessel in orbit and the player's own orbit a little lower, the map shows both vessels' Ap and Pe, each label ringed in the colour of its own orbit, the relative AN and DN against the target with the relative inclination (a target body too), and the closest-approach markers stay when the orbits are nearly matched.

## Problem
- **Missing own Ap/Pe.** `MapView.UpdateOverlay` placed every marker of `OrbitLineSet.Markers` under the key "pe" or "ap". Once the target vessel's path is sampled (plan 416) its apsides are in that list too, so the target's markers took the player's key and the player's were never drawn.
- **Missing CA markers.** `TargetApproach.Scan` kept only strict local minima of the sampled distance over one revolution. Two orbits of the same shape and period (after a matching burn, e.g. 152 by 156 km against 152 by 160 km) keep an almost constant or monotonic distance, so no sample was a minimum and no approach (marker, distance) was returned.
- **No AN/DN.** Nothing computed the crossings of the two orbital planes.

## Solution
- Every vessel's markers have their own key (the controlled vessel keeps "pe/ap/an/dn", others add "-v<index>").
- `Place` takes a label ring colour (`MapMarkers.LabelOutlines` for the harness): the vessel orbit colour for the player, the target colour for the target, the patch colour for patch markers; opaque.
- `sim/Orbit/RelativeNodes` (pure): the line of nodes is hTarget x hSelf, the nodes are the orbit's points on it, the relative inclination is the angle of the two angular momenta; null for open or coplanar orbits. `OrbitLines.AddRelativeNodes` adds `OrbitMarkerKind.AscendingNode`/`DescendingNode` markers ("AN 15deg") for a vessel target or a body target that orbits the vessel's own body; it runs in the sampler (already throttled), two state evaluations.
- `TargetApproach.Scan`: when no minimum lies ahead, the smallest sample of the revolution is refined and returned (refinement window clamped to now).

## File Changes Summary
| File | Change | Rationale |
|------|--------|-----------|
| `sim/Orbit/RelativeNodes.cs` | New | relative nodes and inclination |
| `sim/Orbit/TargetApproach.cs` | Modify | fallback for orbits with no strict minimum |
| `sim/Presentation/OrbitLines.cs` | Modify | marker kinds, `TargetBody`, `AddRelativeNodes` |
| `godot/Scripts/Map/MapMarkers.cs`, `MapView.cs`, `MapView.Station.cs`, `Ui/UiTheme.cs` | Modify | keys, label ring, node colours |
| `godot/Scripts/Map/MapCheck.Markers739.cs`, `MapCheck.cs` | New/Modify | harness phase `markers739` |
| `tests/Periapsis.Sim.Tests/Plan739Tests.cs`, `RelativeNodes739Tests.cs` | New | unit tests |

## Outcome
Owner's orbits (player Ap 156 / Pe 152 km, target Ap 160 / Pe 152 km): without the fallback both phase-offset tests fail, with it all pass. Harness `-harness map` with `PERIAPSIS_MAP_PHASE=markers739` shows Pe of both vessels, DN, CA, rings in yellow (player) and pink (target). Full suite: Data 1503, Sim 1656 passed.
