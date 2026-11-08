# Plan 1578: rails warp on a star orbit keeps its frame rate

**Branch:** `1578-rails-warp-lag-solar-orbit`. Task doc: `1578-rails-warp-lag-solar-orbit-task.md`. Owner report 2026-11-08: "10k x timewarp in solar orbit is very laggy. I have probably 4 satellites for relays only." Pre-approved performance work (no fidelity loss), so no approval stop.

## Measured (harness `-harness physics-rate -rate-script star-warp`, Kerbal 1, 4 relay copies on circular orbits of the home body, network on, 10,000x, map open, low quality, 20 s, a machine shared with other agents)

New harness script `star-warp` (`PhysicsRateCheck.PlaceOnStarOrbitWithRelays`): the craft on the home body's orbit about the star, `-rate-relays` more craft on circular orbits of the home body, `CommNetEnabled`, the warp asked through the bar's own path (`RequestWarp`), the map open with `-rate-map 1`. The JSON now has `profileHitches`.

Cost per frame at 10,000x was the sum of several things that each run once per frame because every rails frame is 170 to 330 game seconds long:

| scope | before | after | cause |
|---|---|---|---|
| `landing.predict` (one look, every 36,000 game s = every 3.6 s at 10,000x) | 130 to 520 ms a look | one look per about 46 s | plan 1574 holds a no-landing look for a hundredth of the period, at most 36,000 s: on rails warp that came round every few real seconds, and a look on a star orbit walks the patched path (256 samples with sphere traces). This is the freeze every few seconds. |
| `sc.scan-ec` (unfocused craft's charge catch-up) | 1.1 to 1.4 ms (0.2 ms a craft) | about 0.1 ms | the 60 game-second interval is passed by every frame; each run builds an EC snapshot per craft |
| `tick.commnet` | 0.3 ms (0.04 ms a craft) | under 0.05 ms | one solve per frame (the jump is over the 1 s solve period) |
| `rails.soi-search` (plan 1558, per craft per frame) | 0.5 ms (0.05 ms a craft) | 0.13 ms | the exact searches ran for craft that cannot reach a child sphere |
| `map.linenodes` | 1.9 ms (every line's ribbon rebuilt each frame) | 0.9 ms | the focus moves 100s of km a frame, so every sample point of every line changed in the last bit and its ribbon was rebuilt |
| frame (process) mean / p95 | 8.8 and 11.7 / 13.1 and 20.7 | 5.4 and 6.8 / 10.9 and 12.6 | two runs each, alternately |
| frames over 50 ms in 20 s (profile hitches) | 8 and 5 | 0 and 2 (wall-clock noise, no scope of ours over 3 ms) | |

Flight view without the map was already cheap (3.2 ms process): the lag is mostly in the map and in the per-frame upkeep.

## Change

- `DemoFreePlaySession.PhysicsClock.cs`: `StepFrame` on rails warp adds the frame's real time to a real clock (`_railsRealClock`) and marks the session head-driven (`_railsFrameDriven`); `RailsUpkeepDue(last)` is true when it is not head-driven, or `RailsUpkeepRealSeconds` (0.1 s) of the real clock has passed. A `Step` called by hand (a test, the hub) clears the flag, so nothing is gated for it; `ResetPhysicsClock` and a frame at the physics rate clear it too.
- `CatchUpAllVesselsEc` (unfocused craft's charge), `RefreshCommNet` (the network solve): also gated by `RailsUpkeepDue`. The catch-up already integrates whatever time has passed in its own sub-steps, so ten runs a second give the same charge; the network is as current as a person can follow.
- `LandingAidsHoldSeconds`: while head-driven, a look that found no landing is kept a twentieth of the orbit's period (at most 10^6 s) instead of a hundredth (at most 36,000 s). The path it looks along covers a whole revolution, so a landing appears at least 95 % of a revolution before it happens.
- `World.EarliestSoiEntry`: a craft whose conic cannot reach any child's sphere (apoapsis with a 5 % margin short of the child's lowest distance less its sphere, from the ephemeris) skips the entry search, and one whose apoapsis is inside its own body's sphere skips the exit trace (`TryNextChange` only when it can enter or leave). Derived from the elements, not approximated.
- `OrbitLineNodes.Unchanged`: a ribbon is rebuilt when the camera, size, width, point count or closedness differ, or when one of the three sample points has moved 0.2 pixel or more as drawn from the camera (`StillPixels`). The comparison is against the last build, so the error never builds up past that.
- Profile scopes kept: `sc.scan-ec`, `sc.rails-advance`, `sc.electrical`, `tick.*`, `rails.soi-search`, `landing.predict`, `landing.nodes`, `lp.sample`, `map.sample`, `map.bodies`, `map.linenodes`, and `map.line-points-built` (points, not ms).

## Tests

`RailsWarpUpkeepTests`: the network is solved once per 0.1 s of real time on `StepFrame` rails frames and every step on a hand `Step`; a hand step or a frame at the physics rate ends the gating; the landing aids of a star orbit are kept across 40,000 game seconds on head frames and recomputed on a hand step (slow tier, it waits out the 0.4 s pause).

## Not done

- A landing look itself still costs 130 to 500 ms on a star orbit (`lp.sample`: `ForwardOrbitPath.Sample`, 256 samples with the sphere searches, uncached). It now happens about once a minute of real time at 10,000x. Moving it to a worker (the dictionaries it reads would be copied first, and the elevation sampler's thread safety checked) or reusing the map's cached path would remove it.
- `map.linenodes` still rebuilds the focused craft's own ribbon each frame (it really moves relative to the focus).
- Craft with many parts cost 0.15 to 0.2 ms each per frame in `sc.rails-advance` and `tick.space-objects`; not touched.
