# 806: a rock on the runway after launch and revert (owner, 2026-10-31)

**Status:** fixed (see Outcome).

## Problem

The owner launched a plane at the runway and a large grey rock (about three plane widths, no coma, no tail) sat on the runway a few tens of metres ahead, at rest. A revert to launch brought it back every time.

## Measured (no space object reaches the site)

`SpaceObjectNearLaunchTests` (install tier), a game that spawns, steps 3,000 x 3,000 s (104 days) per seed:

| seed | objects | comets | nearest to the launch site |
|---|---|---|---|
| 1 | 107 | 7 | 887,749 km |
| 424242 | 93 | 4 | 3,265,089 km |
| 20261031 | 105 | 5 | 1,555,193 km |

Every orbit is finite and about the star; `DominantBodyId` is the star for all. After a launch record, 600 steps and `RestoreLaunchClock`, every kept object is 13.6 to 23.9 million km from the home body.
Spawned rocks never change dominant body (`World` rails step keeps a `SpaceObject`'s clock only), so `ResolveRockContacts` (which needs `DominantBodyId == body`) and `AsteroidNodes` (draws only inside 100 km) cannot meet one at the site. The owner's saves hold no `PotatoRoid` or space-object vessel at all. Plans 799, 790, 794 and 697 do not place a rock at the site by any path found.

## Done

- `SpaceObjectScenario.IsSafeToSpawn`: a spawned object must have a finite orbit about the star, nonzero semi-major axis and a periapsis of at least 2 % of the home distance, else it is dropped (`RunSpaceObjectPass`).
- Tests: every one of 5,000 generated asteroids and comets is safe; the revert and long-game checks above.

## Outcome

**Cause (reproduced):** a revert to the hangar (or to launch) calls `PutBackLaunchOthers`, which leaves only the kept vessels, so index 0 (`PrimaryVesselIndex`) is now a kept vessel, here an asteroid. The session still held the flown craft's `_flight`, and the next step's `CommitFlightToWorld` did `World.ReplaceVessel(0, rails)`: the craft's state was written over the rock's entry, which keeps `Kind = SpaceObject`, its asteroid state and the `PotatoRoid` part. The result was a rock with the plane's name and orbit about the home body, at the plane's place. The new launch kept it (plan 794), `RecordLaunch` snapshotted it into `_launchOthers`, `ResolveRockContacts` made it a solid sphere (dominant body == home body), and every revert to launch put it back. Test dump before the fix: vessel 0 "Aeris 4A", kind SpaceObject, body 5 (home), part PotatoRoid, 0 m from the craft.

**Fix:** `PutBackLaunchOthers` clears the stale `_flight`; `CommitFlightToWorld` refuses to write over a SpaceObject, Flag or GroundFixture entry at the primary index. Test: `Owner_sequence_runway_flight_revert_to_editor_runway_again_leaves_nothing_but_the_craft_at_the_site` (every rock keeps its star orbit and its own name). Plus the spawn guard above (not the cause, kept as a cheap invariant).
