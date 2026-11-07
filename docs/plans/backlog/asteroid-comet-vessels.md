# Backlog: what is left of asteroids and comets

**Status:** asteroids are in (plan 688: saved and spawned, tracked in the station, drawn; [`../688-asteroid-vessels.md`](../688-asteroid-vessels.md), `docs/41` section 8). Grab and drill are in (plan 697, `docs/41` section 9), and the drill is the surface drill's step with its heat and rate (plan 1385, [`../1385-one-drill-path.md`](../1385-one-drill-path.md)); the constants stay `[H]` until a reading of a running drill exists (`Q-25-coreheat`). Science, contracts, the telescope's own switch and its per-body spawn groups are in (plans 790, 1120, 1456, 1465). Comets are in: plan 799 (orbit types, classes, spawn, saved form, coma and tails, samples), 1090 to 1093 (grab, break-up, captured, load range), 1453 (ion colours), 1535 (geysers and near dust, [`../1535-comet-geysers-near-dust.md`](../1535-comet-geysers-near-dust.md)). What is left:

**Pack and unpack range overrides** (`vesselRangeOrbitPackOverride` 1100 m, `…UnpackOverride` 1000 m of `COMET_MANAGER`): no effect, a comet is on rails always and never unpacks. Becomes real only if a comet ever gets physics of its own.

**Break-up of a comet that is not held** (none is ever in air): nothing to do until a comet can be in an atmosphere.

**Open design from plan 688 (all `[H]`, one file):** `SpaceObjectRules` (class radii, mass fill, the meaning of the `DISCOVERY.state` values, the spawn pass). `Q-ast-spawn` in `observations/QUEUE.md` replaces them with readings: the spawn rate and what tracking does to the state bits. Needs the owner's readings, not code.

**Notes from 688:** a rock's orbit epoch is when it was last written, and is never a time the flight has reached, so loading ignores it for the clock; `OtherVesselNodes` skips asteroids and `AsteroidNodes` draws them; an asteroid's frame snapshot is a name and a position (`SimPresentationAdapter`).
