# Plan 1090: grab and drill a comet

**Owner request, 2026-11-01** (the comet remainder of `backlog/asteroid-comet-vessels.md`; start without a separate go-ahead). Plans 697 (grab, drill) and 799 (comets) are the base; docs/41 sections 9 and 11.

**Goal.** A grabbing unit that touches a comet latches it as it does a rock; the held comet is drilled with the same drill; a release gives the comet back (type, class, seed, radius) on the orbit it was let go on.

**Design (all `[H]`, defaults follow the original: a comet is one more space object).**
1. `HeldRock` carries an optional `CometInfo`. The held part's `ModuleAsteroid` node holds our `COMET` child node (the same form the vessel node uses), `HeldAsteroid.Hold` copies it from the object, `TryRead` reads it, `ToAsteroid` passes it to `AsteroidGenerator.BuildNode`. `HeldRock.RadiusMetres` is the comet's own radius.
2. `NoteRockContact` and `TryGrabAsteroid` no longer refuse a comet; the event text says "grabbed a comet".
3. Drill rate and threshold: the rock's (the original's comet figures are unknown).

**Slice 1 (this plan):** the above. Test: `Asteroids697Tests.An_armed_claw_grabs_a_comet_and_a_release_gives_the_comet_back_with_its_type_and_radius`.

**Left (stub):** geysers and near dust, break-up into fragments, comet contracts (the contracts agent's), the `vesselRange*Override` load ranges, weighted ion tail colours, a comet captured into a sphere of influence, a held comet's coma (the effect is drawn for tracked comets on rails, not while held).
