# 1585: closest-approach markers at the orbit crossing

**Owner request (2026-11-08):** if an orbit crosses, or very nearly crosses, the target's orbit, the CA markers of the active vessel belong there, so the player sees what to change to make the other CA marker meet it. A billion metres apart somewhere else on the orbit does not matter.

## Change

- `sim/Orbit/OrbitCrossing.cs`: the nearest points of two closed orbits as curves (independent of timing). A 360 x 360 grid over the two paths finds the local minima of the distance, each refined by nested golden-section searches; up to two (`MaxResults`) come back, in the order the vessel reaches them. Vessel path points outside the dominant body's sphere of influence are not on its path.
- `DemoFreePlaySession.Target.cs` (`MapTargetApproaches`, current orbit and planned path after the last node): when the curve distance of a crossing is under `CrossingThresholdFraction` (5 %) of the target's semi-major axis (a body target: or inside its sphere of influence; only a body that orbits the vessel's own dominant body), the markers sit there: the vessel's at the point it passes (time = its next pass), the target's where the target is at that moment, the label the separation then. Otherwise the time-based closest approach as before. `TargetApproaches` (HUD readout, transfer panel) is unchanged.
- Cost: the crossing search (about 100 000 distances and a few hundred state evaluations) runs when the orbit shape key changes (at most 20 a second, so a burn is held to that) or a crossing has passed; between, the two positions at the stored times are all that is computed, at most 20 a second.

## Tests and harness

`OrbitCrossingTests` (crossing, inclined circles on the line of nodes, near crossing, disjoint, coincident circles, open orbit, a brute-force comparison, the session's marker choice both ways). `-harness map` with `PERIAPSIS_MAP_PHASE=markers739 -site orbit` reports `crossings1585` (each marker's distance to the target's orbit) and fails over 5 % of the target's semi-major axis.
