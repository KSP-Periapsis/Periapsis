# Plan 1581: the transfer planner plans the cheapest transfer at the window the alarm reports

**Branch:** `1581-transfer-planner-cheapest-window`. Task doc: `1581-transfer-planner-cheapest-window-task.md`. Owner reports 2026-11-08 (no approval stop, design described by the owner).

## Problem

Save in a 100 km circular orbit of the home planet, target the innermost planet (tilted, eccentric orbit).

- The transfer-window alarm went off at a phase angle of about 110 degrees (ideal about 108). The owner confirms the alarm is right.
- At that window "Plan transfer" (with or without "wait for an in-plane window") refused to place the node and put it 35 to 38 days later. That later node gives an encounter, but the path cuts through the target's orbit instead of meeting it at the transfer orbit's periapsis, and matching periapsis from 105 or 102 km cost 2036 m/s.
- Reference (community delta-v chart, ten-year averages of good windows): from an 80 km orbit 930 m/s to escape plus 760 m/s for the transfer, about 1690 m/s to an encounter. Within 10 percent is a match (1860 m/s; plus about 25 m/s because the orbit is 100 km, not 80).
- Second owner case (same session): a craft in a star orbit of about 4 by 6 Gm, nearly the innermost planet's orbit and about 100 Mm outside it. "Plan transfer" refused: "The orbit reaches the target orbit radius; plan the transfer from a lower or higher circular orbit".

## Why (diagnosis)

`InterplanetaryAim` timed the escape at the Hohmann phase of two circular, coplanar orbits and walked the burn until the heliocentric path touched the target's sphere. With a 7 degree, 0.2 eccentric target the arrival point 180 degrees round is far out of the home plane at most windows, so the walk either gave up (then looked a synodic period on) or paid a normal burn. Nothing minimised the cost. The Hohmann aim for a moon (`TransferAim`) needs the target's radius outside or inside everything the craft's orbit reaches.

## Change

- `Lambert` (new, `sim/Orbit`): universal-variable solution of Lambert's problem (both velocities, prograde about a given normal).
- `CheapestTransfer` (new, `sim/Vessel`): the pork-chop search. For each departure time over +-0.3 synodic period round the window and each flight time (0.5 to 1.7 times the Hohmann time) the heliocentric Lambert conic from the home planet to the target's position at arrival gives the excess velocity; its cost is the cheapest single burn from the parking orbit that leaves along it (`EjectionBurn`, a closed form: the hyperbola plane holds the burn point and the asymptote; the burn point is searched round the orbit, so a plane change lands where it costs little). The cheapest local minima of the grid and the earliest row within 2 percent of the cheapest (the cost is flat near its lowest; a day's wait changes it by a few m/s) are polished by shooting: the burn is flown to the sphere's edge, a Lambert from that real state to the target's arrival position says how far the velocity is off, and the excess velocity is corrected (three rounds, to a miss under 0.3 of the target sphere). A burn point whose escape meets a moon's sphere first is skipped for the next best. Among the paths that reach the target the cheapest wins, the earliest of those within 2 percent on a tie. The first departure row is a parking period after the soonest one so every point of the parking orbit can be the burn point. The older aim is the fallback when no path reaches the target.
- **Shared window.** `TransferWindows.Next` (the alarm clock) now returns the phase-angle time refined to the departure and flight time near it that need the least excess speed (`RefineMinimumExcessSpeed`, the same Lambert). The planner's search is centred on `TransferWindows.Next`'s time (or on the previous window while the clock is inside its span), so the alarm and the planner name the same window. The alarm's phase-angle semantics and `LeadAngle` are unchanged.
- **ASAP.** `HohmannPlanner.TryPlanToBody(..., asap)` / `DemoFreePlaySession.TransferAsap`: the earliest burn in the window's span that costs at most 1.35 times the cheapest. A labelled checkbox in the Transfer window (the window's style is labelled checkboxes), shown for planet targets.
- **"Wait for an in-plane window" is merged, for planets.** The cheapest search already trades plane change against wait, so the option has no effect on a planet target and its checkbox is hidden there (replaced by ASAP); moons keep it (`TransferAim`).
- **Map read-out.** `TransferWindows.TryPhaseAngles` and `DemoFreePlaySession.TransferPhaseReadout`: with a planet targeted, the angle the target is ahead of the craft's current body as seen from the star, and the Hohmann angle beside it (the two numbers the alarm is found from). One row ("Transfer phase angle") of the rail's Overlays tool (`OverlayRegistry.Register`) switches the label at the top of the map (`MapView.TransferPhase.cs`).
- **Overlapping orbits.** `OrbitOverlapTransfer` (new): when `TransferAim` refuses (a craft orbit that overlaps the target's radius range), a Lambert search over the departure point on the craft's own orbit and the flight time, aimed at 0.1 of the target's sphere off its centre, minimising the burn (grid then pattern search); the node carries prograde, normal and radial components.
- Strings (seven languages): `#PERI_sim_asap_label/hint`, `#PERI_map_group_transfer`, `#PERI_map_phase_label`, `#PERI_map_phase_text`.

## Tests

`InnerPlanetTransferTests`: the owner's case on the stock bodies (100 km circular home orbit, clock at the alarm's window): the node within one orbit of the window, the cost within 10 percent of the chart, an encounter; two later windows (node within three days, under 2300 m/s); ASAP no later than the default; small-system default vs ASAP vs the merged option; the star-orbit case plans an encounter.

## Outcome

See the table in the task doc.
