# Plan 1384: "undisturbed" space objects (owner design choice)

**Owner, 2026-11-02.** The original's "undisturbed" marker is buggy (its `DISCOVERY.state = -1` candidate stays `[H]` in `docs/41`, used only for reading its saves), so Periapsis uses its own rule. Recorded as an owner design choice, not the original's behaviour.

**Rule.** A space object (asteroid or comet) is undisturbed until a vessel grabs it, a drill takes ore from it, it is docked into a vessel, or its orbit is changed by anything other than rails propagation (it was under physics as part of a vessel that thrusted). Then it is disturbed for good.

**Change.**
- `AsteroidState.IsDisturbed` / `WithDisturbed()`: the pair `periapsisDisturbed = True` on the object's `VESSEL` node (round-trips with the rest of the node). No key (an old save) = undisturbed.
- Every one of the four events needs the rock held (a rock is only drilled, docked or put under physics as a part of a vessel), so a release (`HeldAsteroid.ToAsteroid`) hands back a disturbed asteroid. No change to the drill rate or heat code: a drilled rock is held and so already disturbed.
- `HeldRock.WasUndisturbed` (module pair `periapsisDisturbedAtGrab`): the rock was undisturbed when this grab took it. The contract observation (`HeldAsteroid.UndisturbedRockClasses`, `DemoFreePlaySession.Contracts.cs`) lists only those, so ARM and the station-asteroid contracts refuse a rock that was disturbed before the grab, in addition to the existing "not held at the accept" exclusion.
- Docs: `docs/41` sections 6.4 and 10; the backlog stub's undisturbed items removed.

**Tests.** `AsteroidDisturbedTests`.
