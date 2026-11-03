# Backlog: comets, and what is left of asteroids

**Status:** asteroids are in (plan 688: saved and spawned, tracked in the station, drawn; [`../688-asteroid-vessels.md`](../688-asteroid-vessels.md), `docs/41` section 8). What is left, from `docs/41`:

**Grab and drill:** in (plan 697, [`../697-asteroid-grab-drill.md`](../697-asteroid-grab-drill.md), `docs/41` section 9). Left: drill heat and the drill rate `[H]`.

**Science and contracts:** in (plan 790, `docs/41` section 10). Plan 1120 added ARM's solar ejection, Sentinel's inclination and eccentricity variants and the comet contracts. Plan 1456 added Sentinel's "passing near a body" filter and the comet sample contract naming its comet ([`../1456-comet-sentinel-contract.md`](../1456-comet-sentinel-contract.md)). Left: the telescope's own on/off toggle and per-body mapping (`#autoLOC_6002281`, `6002285`, `6002286`), and spawn groups around a telescope's body (`perSentinelSpawnGroupMaxLimit` only raises the home ceiling here).

**Comets, first slice: in** (plan 799, [`../799-comets.md`](../799-comets.md), `docs/41` section 11): orbit types by `chanceWeight`, classes, spawn alongside asteroids with the install's chance and allowance, the saved form (a `COMET` child of the asteroid's vessel node, ours), tracking, the coma and tails from the `COMET_MANAGER` ratios with the file's fades, the four `cometSample_*` experiments. **Left:** geysers and near dust (`geyser*`, `nearDust*`), the pack and unpack range overrides (no effect: a comet never unpacks). Weighted ion tail colours: in (plan 1453, [`../1453-comet-ion-colours.md`](../1453-comet-ion-colours.md)).

**Open design from plan 688 (all `[H]`, one file):** `SpaceObjectRules` (class radii, mass fill, the meaning of the `DISCOVERY.state` values, the spawn pass). `Q-ast-spawn` in `observations/QUEUE.md` replaces them with readings: the spawn rate and what tracking does to the state bits.

**Notes from 688:** a rock's orbit epoch is when it was last written, and is never a time the flight has reached, so loading ignores it for the clock; `OtherVesselNodes` skips asteroids and `AsteroidNodes` draws them; an asteroid's frame snapshot is a name and a position (`SimPresentationAdapter`).
