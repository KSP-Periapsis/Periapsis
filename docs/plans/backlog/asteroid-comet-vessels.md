# Backlog: comets, and what is left of asteroids

**Status:** asteroids are in (plan 688: saved and spawned, tracked in the station, drawn; [`../688-asteroid-vessels.md`](../688-asteroid-vessels.md), `docs/41` section 8). What is left, from `docs/41`:

**Grab** (`ModuleGrappleNode`, `captureRange` 0.1 m, `captureMinFwdDot` 0.733, `captureMaxRvel` 1 m/s; plan 606 already latches two craft). An asteroid vessel is a point on fixed rails with no body to touch: it needs a collision shape (the `RockShape` mesh, scaled to the class radius, is the obvious one), unpacking into physics within range with its mass (`AsteroidState.MassTonnes`), and merging into the grabbing craft's vessel while keeping its own saved node (the captured `Hard-` asteroid stays a separate `SpaceObject` vessel in its save, so a release must give it back). A grabbed rock is no longer "undisturbed" (the contract text, docs/41 6.4; which saved key records it is unknown).

**Drill** (`ModuleAsteroidDrill`, `ImpactRange` 1.5 m and 5 m, no `ResourceName`: the rock's `ModuleAsteroidResource` says `Ore`): ore comes out at the harvester's `Efficiency` and the rock's mass falls toward `massThreshold` (`mass x (1 - displayAbundance)` [P], 3 of 4 saved rocks); the rate is not in the data (Q-ast-spawn part C). Plan 684's drills read a ground abundance; this one reads the rock's `abundance` and writes `currentMass` back.

**Science and contracts:** the `asteroidSample` experiment (60 base, 70 cap), the `ARM`, `Sentinel` and station-asteroid contracts, the infrared telescope's sentinel survey that finds untracked objects, a notification when one is found.

**Comets** (docs/41 sections 2.2 and 2.3; none is saved anywhere, so the saved form and every `ModuleComet*` key is ours to design): `COMET_ORBIT_TYPE` (short, intermediate, long, interstellar, by `chanceWeight`; periapsis and apoapsis as multiples of the home SMA; class E to I; radius 90 m for a class G seen once), the population curve and spawn chance, the coma and tails drawn from the `COMET_MANAGER` ratios, geysers, the fade near a body, break-up into fragments, the four `cometSample_*` experiments.

**Open design from plan 688 (all `[H]`, one file):** `SpaceObjectRules` (class radii, mass fill, the meaning of the `DISCOVERY.state` values, the spawn pass). `Q-ast-spawn` in `observations/QUEUE.md` replaces them with readings: the spawn rate and what tracking does to the state bits.

**Notes from 688:** a rock's orbit epoch is when it was last written, and is never a time the flight has reached, so loading ignores it for the clock; `OtherVesselNodes` skips asteroids and `AsteroidNodes` draws them; an asteroid's frame snapshot is a name and a position (`SimPresentationAdapter`).
