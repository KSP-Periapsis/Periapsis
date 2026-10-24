# 587 - A waypoint that asks for an altitude is not drawn on the ground

**Reports (owner, 2026-10-24):** "If a mission specifies an altitude, the mission marker should not be on the ground." and "I took a mission because it said approx 4 km from the KSC, but it was at 70 km altitude."

## Plan

- `WaypointAltitude` (sim/Presentation/ContractTargets.cs): a high-band waypoint is drawn at its threshold above sea level, a low-band (flying, below the threshold) one at half of it (never below the ground), a ground one on the ground.
- `DemoFreePlaySession.ContractWaypointMarkerRadius` gives the radius; the flight marker, the target point (relative position/distance) and the map use it. The flight marker's text adds "at N altitude"; the map lifts the dot above the globe by the same height.
- The contract text: `SurveyPlaceText` (Mission Control's offer and the contract list) appends "flying above 70,000 m altitude" / "flying below 1,000 m altitude" next to the distance from the space centre.

## Outcome

- Sim test `WaypointAltitude587Tests` (marker altitude, radius, words); related contract tests still pass (29/29 targeted).
- sim builds for net8.0 and netstandard2.1, godot builds. Not run: the harness photograph of a flight marker (no harness scenario change made); the half-height for the low band is a design choice, [H].
