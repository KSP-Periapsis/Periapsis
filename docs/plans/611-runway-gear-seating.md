# Plan 611: a plane spawned on the runway stands on its gear, not on its tail

**Fixes:** the known-bugs entry "Three stock planes tip back onto their tail on the runway" (plan 541's finding). The entry "Revert to launch once placed the craft high above the runway and dropped it" stays open, with what was tried (below).

## Diagnosis

Measured with the three planes on the runway (`RunwaySeating611Tests`, a 10 s run after spawn, `FlightSessionBootstrap` with `RequestRunway`):

| plane | pitch at rest before | nose wheel load | hull points |
|---|---|---|---|
| Ravenspear Mk1 | 14.0 deg | 0 | 1 (engine tail) |
| Ravenspear Mk3 | 2.5 deg | 156 kN on one main gear, nose gear light | 1 |
| Thunderbird | 11.3 deg | 0 | 1 |

The centre of mass and the masses are not the cause. The assembly's centre of mass (wet masses from the craft file, part `CoMOffset`) lies 8.8 cm ahead of the Thunderbird's main gear (Mk1: 0.9 cm, Mk3: 31 cm), not behind it; the "-4.69" in plan 541's note was not the live centre of mass.

The cause is the spawn. The craft is placed level, 0.5 m (the runway settling gap) above the strip plus its lowest part box, and falls. The gear of these planes does not reach to one height: the Thunderbird's nose gear hangs 14 cm lower than its main gear (the Mk3's is 20 cm higher). The lowest wheel hits the runway alone at about 1.3 m/s; the Thunderbird's nose gear took 75 kN for a few steps and gave the craft a pitch rate of 0.28 rad/s (16 deg/s) before the main gear touched. With the centre of mass only 9 cm ahead of the main gear line and 1.15 m above it, the craft tips back past 4.4 degrees (`0.088 / 1.15`) and the tail's hull point catches it: a second, stable rest with the centre of mass behind the main gear. Trace of the first 40 steps: `vUp` -1.8 m/s, nose load 75 kN at step 12, mains at step 17, `omega` -0.28 at step 12.

## Change

`GearSeating.Solve` (`sim/Physics/GearSeating.cs`): the pose a rigid craft rests in on level ground. Given the wheel contact points in a level frame about the centre of mass (along the strip, depth below), it finds the pair of wheels that spans the centre of mass with no third wheel lower, and the pitch that puts both at one depth (`tan(pitch) = (d1 - d2) / (s1 - s2)`, nose up positive), limited to 6 degrees.

`DemoFreePlaySession.SeatOnGear` runs at the end of a surface (runway) spawn, in `Create` and in `TrySpawnCraftOnSurface` (so a revert and a hub launch both get it): it builds the contact elements, takes each non-leg wheel's contact point at full extension (anchor plus travel plus radius along its axis), solves, pitches the craft about its centre of mass and sets its height so the lowest wheel is `GearSeatGapMetres` (5 mm) over the strip (the spawn point minus `RunwaySpawnClearanceMetres`, as `RunwayStripRules.SpawnOf` and `ResolveRunwayBodyFixedPosition` define it). A pair is refused when one wheel would carry more than 0.6 of the weight alone (the Albatross 3: two mains 8.25 m behind the centre of mass and one small wheel 2.2 m ahead, 79 % on that wheel; seated, the small gear broke under the first touch, `SurfaceExtent541Tests` caught it). A craft with fewer than two wheels, only legs, or wheels that do not span the centre of mass is left as the spawn made it (the pad is untouched).

Defaults follow the original: the stock planes sit on all their gear at spawn.

## Result

`RunwaySeating611Tests`, 10 s after spawn, worst pitch / final pitch / wheels carrying load / hull points: Ravenspear Mk1 0.54 / -0.01 / 3 of 3 / 0 (its centre of mass is 9 mm ahead of the mains: the nose wheel carries 0.8 kN of 220 kN, a plane on its tipping line); Ravenspear Mk3 1.68 / -1.48 / 3 of 3 / 0; Thunderbird 1.69 / 1.58 / 3 of 3 / 0; Aeris 4A, Mallard, Osprey unchanged in kind (0.3 to 0.7 deg, 0 hull points). The tests add the solver's own cases (nose lower, nose higher, all wheels ahead of the centre of mass, a pitch over the limit, a third wheel below the line).

## Revert to launch above the runway (not reproduced)

Tried in the sim (`Reverting_to_launch_from_any_state_puts_the_craft_where_a_fresh_launch_does`, Aeris 4A and Thunderbird): a revert (`TrySpawnCraftAtSite`, runway) straight after a fresh launch, after 40 s of flight at 5 km and 300 m/s, after 20 s rolling down the strip at 60 m/s, and a second revert straight after the first. Every one starts at the same radius as a fresh launch (to the millimetre), falls at the same 1.3 m/s and comes to rest at the same radius, because the spawn reads only the strip point and the craft, no state of the flight before it. Not tried (needs the head): a revert while wedged on the level-2 runway's edge in a live game (`RunwayMarkers`, the plan 510 relocation of the pad and the cached `ResolveSurfaceSite` all differ from the sim's fixed-strip path), and time warp (the surface hold on rails). The entry stays, with that.

## Files

| file | change |
|---|---|
| `sim/Physics/GearSeating.cs` | new: the resting pose on level ground |
| `sim/Presentation/DemoFreePlaySession.cs` | `SeatOnGear`, called after a surface spawn in `Create` and `TrySpawnCraftOnSurface` |
| `tests/Periapsis.Sim.Tests/RunwaySeating611Tests.cs` | new |
| `docs/plans/known-bugs.md` | tip-back entry deleted, revert entry updated |
