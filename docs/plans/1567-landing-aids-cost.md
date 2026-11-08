# Plan 1567: the landing prediction on a star orbit costs next to nothing

**Branch:** `1567-landing-aids-cost`. Task doc: `1567-landing-aids-cost-task.md`.
**Fixes:** the known-bugs entry "Landing aids cost about 25 ms every 0.4 s while a plan is on a star orbit" (deleted from `known-bugs.md`).

## Problem (measured)

Plan 1562 attributed the 22 to 28 ms of a `LandingAids` recompute on a 1.6e10 m star orbit to `LandingPrediction.Predict`'s 256-sample `ForwardOrbitPath.Sample`. Timed alone, that walk is **about 1 ms** (six bodies). The cost is the next line: `FindImpact` walks the conic for a ground contact in steps of at most 300 s (`span / 20` capped at 300) while the craft is over the ground ceiling, and a star orbit's period is 1.17e7 s, so one call is about 39000 `StateFromElements` evaluations, about 20 ms; it is called for the present path and for every node's path.

## Change

`sim/Orbit/LandingPrediction.cs`, `FindImpact`: a conic whose periapsis radius (`a(1 - e)`, valid for ellipses and hyperbolas) is over the walk's own ground ceiling (`radius + max(12000, 0.04 radius)`, above which the walk never looks up terrain and never reports a contact) cannot meet the ground, so it returns null before walking. The result is the one the walk gave for such a conic (it could only ever return null); a conic that dips under the ceiling is walked as before.

Tried and dropped: skipping `ForwardOrbitPath.Sample` when no body's sphere can be reached (a distance-range proof against every body's orbit). It was correct against the walk (576 of 720 swept orbits proved clear, none had a patch) but saved only the 1 ms, so it was not worth the code.

## Tests

`LandingPredictionEncounterSkipTests`: a prediction on a 1.6e10 m star orbit with six bodies' worth of catalogue takes under 5 ms and finds nothing; a conic with periapsis under the sphere lands on it at the contact radius; one just under the ceiling is walked and one just over returns null. `LandingPrediction386Tests`, `LandingAids386Tests` and `NodesOnLaterPatchesTests` still pass (31 tests).

## Outcome

`Predict` on the star orbit fixture: 20 ms a call before, under 0.1 ms after (the test prints it). Not verified: the harness with `PERIAPSIS_FRAME_PROF=1` on a star-orbit save (no screenshot asked).
