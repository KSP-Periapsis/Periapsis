# 1330 - Vessel transfer misses an eccentric target

**Problem (owner, 2026-11-01).** The Transfer tool, from a lander to a station in a close eccentric orbit (small moon, lander 24 x 34 km, station 43 x 52 km), made a node that left a separation at closest approach.

**Root cause.** `TransferAim.Error` aimed the transfer's far apsis at the target's semi-major axis. An eccentric target is up to a*e away from that radius at the arrival time, so the far apsis was above or below the target (0.5 to 1.9 km in the owner's case, tens of km for a stronger eccentricity). The Dv was solved for that wrong radius too. The same function serves the body transfer (`TryPlanToBody`) and the vessel transfer (`TryPlanToOrbit`).

**Fix.** `TransferAim.Error` iterates: solve the burn for a radius, find the arrival time, take the target's real in-plane radius at that time, repeat (converges). The aimed radius is the target's actual radius at arrival, for both paths. A plane difference still shows as `OutOfPlaneMetres` (the expected miss); no plane change is planned.

**Outcome.** Closest approach, coplanar owner orbits at five station phasings: before 456 to 1903 m, after 0 m. Highly eccentric target (e about 0.7): gap at arrival under 1 km. Tests: `VesselTransferMiss1330Tests`; `TransferInPlaneWindowTests` and `HohmannPlannerBodyTests` expectations relaxed from the circular Dv to within 1 to 3 percent.
