# Plan 1574: a coasting vessel on the star's orbit with a transfer node keeps its frame rate

**Branch:** `1574-star-orbit-node-fps`. Task doc: `1574-star-orbit-node-fps-task.md`. Owner report 2026-11-08: after plans 1562, 1567 and 1570, a vessel just past the home body's sphere on the star's orbit, with a transfer node planned to the innermost planet or the next one in, coasting, runs at about 30 fps against his normal rate without a node.

## Measured (harness `-harness physics-rate -rate-script star-node`, stock bodies, Kerbal X, map open, `PERIAPSIS_FRAME_PROF=1`)

The craft is put on the home body's own orbit about the star (a little wider, 1.2 sphere radii behind it), and the transfer tool plans the node (`-rate-target 0` the innermost planet; `1` the next, where the tool finds no window within one orbit and a retrograde node is used). Mean ms per frame (worst frame in brackets), 20 s of real time:

| scope | before | after |
|---|---|---|
| frame (process) | 9.8 (p95 20.0) | 2.7 (p95 6.3) |
| `pose-nodes` | 6.36 (139) | 2.00 (59, the globe relief bakes) |
| `pn.map` | 5.14 (138) | 0.85 (12) |
| `map.landing` (landing aids, every 0.4 s) | 4.29 (138) | under 0.01 |
| `hud-update` | 3.00 (103) | 0.55 (13) |
| `hud.build-snapshot` | 2.54 (103) | 0.10 (11) |
| `hud.hold-target` (the node's burn direction, twice a frame) | 1.15 (6.6) | under 0.01 |
| `hud.navball` | 1.15 (3.4) | under 0.01 |

Causes (sim fixture, same set-up, per call): the fold of the plan (`GetChainedStates`, a sphere-change walk to the node 37,000 s ahead) 6 ms, asked by the navball twice a frame (through `GetNodeBasisAtEpoch`, which folds on each call), the node panel (6 ms every frame), the landing aids and the target's approaches; the landing aids 220 ms a look, twice a second, though the path has no landing and nothing about it changes while the vessel coasts; the first rebuild of the planned path 170 ms (once, not recurring: 0.7 ms a frame after).

## Change (call sites in the session only; nothing in `ForwardOrbitPath`, `ManoeuvrePlan` or `PatchedPropagation`, which plan 1573 changes)

- `ChainedStateCache` (new, `sim/Presentation`): the plan's chained states and the nodes' bases kept while the plan's content (`OrbitLines.ComputePlanHash`), the pinned burn state, the dominant body, the vessel's orbit shape (`SameOrbit`: elements within 1e-9 relative, the epoch and mean anomaly are where the vessel is, not which orbit) and "vessel before the first node" are unchanged. Index 0 of the list is always the caller's vessel. Used by `ManoeuvreNodeOrbitPeriod`, `NodeBurnDirection` (bases), the landing aids and `MapTargetApproaches`.
- `LandingAids`: after the 0.4 s pause, a result with no landing on the present path (`Current` not on this body: no burn cue whose thrust or mass could change without the orbit changing) is served again while the orbit is the same conic about the same body and less than a hundredth of its period of game time (30 s to 10 h) has passed. A changed plan, orbit or body, a landing on the path, or the clock looks again, as before.
- Harness: the `star-node` script of `physics-rate` (`-rate-target`) and `starNode.chainHits/chainMisses/landingAidsComputes` in its JSON.

## Tests

`StarOrbitNodeCacheTests` (small system, no install): a repeated ask is a hit and equals a fresh fold at the later nodes; an edited plan, a changed orbit, a pinned state, a vessel past the node each fold again; the bases are kept and equal the fresh ones; `SameOrbit` accepts rebuild noise and rejects a 1e-6 change; the landing aids are worked out once while coasting and again for a plan edit, an orbit change and 40,000 s of game time. `StarOrbitNodeCostTests` (install tier): the cost of each ask on the stock system, and a snapshot under 2 ms.

## Not done

The first rebuild of the planned path (170 ms) and the first landing-aids look (up to 240 ms in the sim fixture, 10 to 13 ms in the harness frame) remain one-off costs at the moment a node is made or edited; moving them to a worker needs the elevation sampler and the world's dictionaries to be read off the main thread. Not verified: a play session on the owner's machine.
