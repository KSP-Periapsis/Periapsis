# Plan 1587: an encounter some turns after the node is found and drawn

**Branch:** `1587-multi-lap-encounter-drawn`. Owner rule 2026-11-08: "If the node is in the future, the encounter should be in the future and should be shown." No approval stop.

## Problem

Plan 1584's star-orbit transfers arrive at the target planet one to five turns of the post-burn orbit after the burn (measured 4.8 to 4.9 turns in the small system, arrival 120 to 131 d, period 25 d). `ForwardOrbitPath.Sample` walked one revolution, so a closed orbit that meets a sphere on a later turn showed no encounter patch, no Encounter/Pe/Ap markers, no SOI-crossing alarm, and `PathEntersTargetBody` said no.

## Change

- `ForwardOrbitPath.Sample(..., revolutions)` (default `DefaultRevolutions` = 8: flights of up to four whole turns plus the part turn, with margin). After a closed orbit's first revolution finds nothing, `TryFindLaterEntry` searches the following turns for the first sphere of a child body it enters. Method: each child whose orbit's radial range overlaps the conic's is followed by *safe advancement* (the two cannot close faster than the sum of their periapsis speeds, so the next time they can touch is (distance - sphere) / that speed away; steps never shorter than 5 % of the sphere's crossing time). Far from a meeting the steps are long: tens to a few hundred evaluations per revolution, two Kepler solutions each. The crossing is bisected 40 times, the patch chain is built from it as for a first-turn crossing.
- Result: `Current` stays one revolution (the orbit drawn once, closed), `Next`/`Patches`/`NextBodyId` hold the encounter chain, `Crossing` is the entry point on the conic (the patch begins there: `OrbitLines.PatchCentre(centre, result)`), `ValidUntilUt` is the crossing (or one turn on when nothing was met, because the window slides): `PathStillValid` asks again after it. Ghost (planned) segments are Keplerian from the node and cached by plan hash, so they need no expiry.
- `AlarmEvents.SoiCrossings` takes the crossing time from `Crossing`, not the end of the drawn turn.
- Not searched (revolutions = 1): the transfer planner's aim check (`HohmannPlanner` line of the departure sweep keeps its first-turn meaning; `PredictedPeriapsis` after a plan does search), the landing aids (plan 1574's cost on a star orbit), and the vessel's own path while it burns (20 Hz rebuilds of a path that is a moving target; the cache key holds the revolution count so the full search runs once the burn ends).
- Harness: `PERIAPSIS_MAP_ENCOUNTER=star` (craft 100 Mm outside the innermost planet's orbit, 3 rad behind it, the planner's phasing transfer) in `-harness map -site orbit`; `-rate-phasing 1` for `physics-rate -rate-script star-node`.
- Harness "patch starts 102,9 m from the end of the vessel line" (map scenario, transfer to the moon): predates plan 1581 (same value at `bc7ff4f5`, before 1581, and at `origin/main`). The sampler's own numbers agree to 2e-6 m (`simPatchStartToVesselLineEndMetres`); the 102.9 m is the mesh: a ribbon is not rebuilt while its end points have moved less than `OrbitLineNodes.StillPixels` (0.2 px, plan 1578) from the last build, so the two lines' ends can sit that far apart (a stale vessel ribbon, invisible). The check now allows twice that many pixels where it is drawn (100 m at least), and fails when the sampler's own gap exceeds 1 m.

## Tests

`MultiLapEncounterTests` (small system, quick tier): four phasing plans of plan 1584's fixture find the encounter patch (3 of 4 at 4.8 to 4.9 turns, none seen by a one-turn search; the fourth met within the first turn and keeps the old shape); the crossing is on the conic at the sphere's edge, equals the first patch's entry, the alarm's crossing time is it, `PathStillValid` expires after it; a closed orbit meeting nothing is asked again after a turn; the search costs a few ms.

## Outcome

Harness `-harness map -site orbit` with `PERIAPSIS_MAP_ENCOUNTER=star` (stock bodies): node at +368 d, encounter patch about the innermost planet 116 d after the node (4.4 turns of the 26 d orbit), Encounter / Pe / Ap markers on screen, the segment drawn once as a closed ring (`encounter-planet-vessel-focus.png`, `encounter-planet-target-focus.png` in the run folder). Per-frame cost (`physics-rate -rate-script star-node -rate-phasing 1`, map open, `PERIAPSIS_FRAME_PROF=1`, 20 s, before / after): process frame 4.40 / 4.53 ms, `map.sample` 0.44 / 0.53 ms, `map.manoeuvres` 0.010 / 0.009 ms, `map.landing` 0.007 / 0.008 ms, chain cache hits/misses 1627/585 vs 1662/576. A rebuild of a path with nothing to meet costs about 7 ms more (first-time sample, 1024 points: 8.4 to 15 ms) and happens when the plan or orbit changes, not per frame.

## Not done

A path whose first meeting is the home planet again (the phasing turns pass its sphere) shows that first; the chain after it walks one turn of the star's orbit, not several. The encounter's patch about the target is correct only to the patched-conic model (planner: a 963 km miss distance is a 248 km impact after the planet's pull).
