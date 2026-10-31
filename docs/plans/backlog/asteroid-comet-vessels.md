# Backlog: comets, and what is left of asteroids

**Status:** asteroids are in (plan 688: saved and spawned, tracked in the station, drawn; [`../688-asteroid-vessels.md`](../688-asteroid-vessels.md), `docs/41` section 8). What is left, from `docs/41`:

**Grab and drill:** in (plan 697, [`../697-asteroid-grab-drill.md`](../697-asteroid-grab-drill.md), `docs/41` section 9). Left: drill heat, the drill rate `[H]`, and "undisturbed" for the contracts (a grabbed rock is tracked; which saved key records disturbance is unknown).

**Science and contracts:** in (plan 790, `docs/41` section 10). Left: ARM's solar ejection variant; Sentinel's inclination and eccentricity variants and its "passing near a body" filter (every rock is near the home body here); "undisturbed" beyond "not held at the accept"; a held rock sampled by a person who is not at a rock of their own craft's hold is covered, a sample of a comet is not (comets).

**Comets** (docs/41 sections 2.2 and 2.3; none is saved anywhere, so the saved form and every `ModuleComet*` key is ours to design): `COMET_ORBIT_TYPE` (short, intermediate, long, interstellar, by `chanceWeight`; periapsis and apoapsis as multiples of the home SMA; class E to I; radius 90 m for a class G seen once), the population curve and spawn chance, the coma and tails drawn from the `COMET_MANAGER` ratios, geysers, the fade near a body, break-up into fragments, the four `cometSample_*` experiments.

**Open design from plan 688 (all `[H]`, one file):** `SpaceObjectRules` (class radii, mass fill, the meaning of the `DISCOVERY.state` values, the spawn pass). `Q-ast-spawn` in `observations/QUEUE.md` replaces them with readings: the spawn rate and what tracking does to the state bits.

**Notes from 688:** a rock's orbit epoch is when it was last written, and is never a time the flight has reached, so loading ignores it for the clock; `OtherVesselNodes` skips asteroids and `AsteroidNodes` draws them; an asteroid's frame snapshot is a name and a position (`SimPresentationAdapter`).
