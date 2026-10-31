# Backlog: comets, and what is left of asteroids

**Status:** asteroids are in (plan 688: saved and spawned, tracked in the station, drawn; [`../688-asteroid-vessels.md`](../688-asteroid-vessels.md), `docs/41` section 8). What is left, from `docs/41`:

**Grab and drill:** in (plan 697, [`../697-asteroid-grab-drill.md`](../697-asteroid-grab-drill.md), `docs/41` section 9). Left: drill heat, the drill rate `[H]`, and "undisturbed" for the contracts (a grabbed rock is tracked; which saved key records disturbance is unknown).

**Science and contracts:** in (plan 790, `docs/41` section 10). Left: ARM's solar ejection variant; Sentinel's inclination and eccentricity variants and its "passing near a body" filter (every rock is near the home body here); "undisturbed" beyond "not held at the accept"; a held rock sampled by a person who is not at a rock of their own craft's hold is covered, a sample of a comet is (plan 799) but a sample of a comet is not counted by any contract.

**Comets, first slice: in** (plan 799, [`../799-comets.md`](../799-comets.md), `docs/41` section 11): orbit types by `chanceWeight`, classes, spawn alongside asteroids with the install's chance and allowance, the saved form (a `COMET` child of the asteroid's vessel node, ours), tracking, the coma and tails from the `COMET_MANAGER` ratios with the file's fades, the four `cometSample_*` experiments. **Left:** geysers and near dust (`geyser*`, `nearDust*`), break-up into fragments (`fragment*`), grabbing and drilling a comet (refused now), comet contracts (`CometDetection`, `CometSample`), the `vesselRange*Override` load ranges, weighted ion tail colours, a comet captured into a body's sphere of influence (its tail is drawn away from the star only on its star orbit).

**Open design from plan 688 (all `[H]`, one file):** `SpaceObjectRules` (class radii, mass fill, the meaning of the `DISCOVERY.state` values, the spawn pass). `Q-ast-spawn` in `observations/QUEUE.md` replaces them with readings: the spawn rate and what tracking does to the state bits.

**Notes from 688:** a rock's orbit epoch is when it was last written, and is never a time the flight has reached, so loading ignores it for the clock; `OtherVesselNodes` skips asteroids and `AsteroidNodes` draws them; an asteroid's frame snapshot is a name and a position (`SimPresentationAdapter`).
