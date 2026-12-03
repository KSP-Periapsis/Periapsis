# 1909: the stand-in's ManeuverNode.GetBurnVector returned the burn in the inertial frame, so the executor steered along swapped axes

Branch `1909-mechjeb-burn-vector`, from `1906-mechjeb-circularise-args` (8036ec46). Not pushed. Committed on the branch only when the owner asks.

## Goal

Plan 1906 made the circularisation node right (713 m/s, normal part 0), but in flight the remaining burn rose during the burn (753 m/s at UT 11945,
1058 at 11956), the executor never cut, and the orbit ran away (apoapsis 79,864 km, then NaN). The aim here: find why `GetBurnVector` and the node's
components disagree, fix it without making the burn run away (plan 1900's lesson), and confirm one full ascent closes at 80 to 120 km.

## Result

1. **The cause: `GetBurnVector` returned the burn with its Y and Z swapped.** `BurnFromComponents` built the node's basis from the inertial prograde
   and up (`getOrbitalVelocityAtUT(UT).xzy`, `getRelativePositionAtUT(UT).xzy`), and the function's result was taken back to world with a final `.xzy`
   on the difference. MechJeb's `DeltaVToManeuverNodeCoordinates` builds the node from the stand-in's world `Prograde` and `Up`, and its `NormalPlus`
   is `-GetOrbitNormal().xzy` (world). So the inverse was not the inverse of MechJeb's forward conversion: a node placed from world (100, 300, -500)
   read back as (100, -500, 300) (the test output before the fix). The circularisation is purely prograde, so the burn was steered along the swapped
   prograde; the remaining burn is then not what the vessel burns, and it grows.
2. **The fix (`modhost/Stubs/Assembly-CSharp/World.cs`, `ManeuverNode.GetBurnVector` and `BurnFromComponents`).** The burn's basis is MechJeb's: world
   prograde and up, radial as `Vector3d.Exclude(prograde, up)`, normal as `-GetOrbitNormal().xzy`. The result stays in world axes (no final `.xzy`).
3. **The comparison time is the original game's form: the node's time.** `GetBurnVector` is the planned post-burn velocity at the node's UT minus the
   current orbit's velocity at the node's UT. Plan 1872 to 1906 compared at the orbit's epoch. Both forms fall to zero in the simulated burn with the
   corrected integrator (see Tests), so the choice rests on the owner's specification and the ascent decides it (see Runs).
4. **The simulated-burn test had a bug of its own, found while writing it.** The first integrator advanced the velocity at `t` to the position at
   `t+dt` and lost g*dt per step, so the orbit sank and the remaining burn ran away (that run reads as a runaway in the stand-in). The integrator now
   uses the velocity at `t+dt`. A first version of the test that stopped at a fixed time read 16 m/s left; the executor's rule (thrust until under
   0.1 m/s) is what the test uses.

## Refuted and noted

- **The orbit normal (1906).** The normal is the one 1906 fixed; the round trip checks it through MechJeb's `NormalPlus` on an inclined orbit.
- **The node's dV magnitude.** Unchanged by the fix: `|components| = |world dV|` (591.6 both sides in the test).
- **A different time or planned orbit.** Not the cause: the frame alone reproduces the stalled burn.

## Tests

- `modhost/Tests/ManeuverNodeBurnVectorTests.cs` (new):
  - `Node_placed_by_mechjeb_reads_back_as_the_same_world_burn` (`ModCorpusFact`, needs `PERIAPSIS_MOD_CORPUS`): MechJeb's
    `DeltaVToManeuverNodeCoordinates` on an inclined orbit for an arbitrary world dV (100, 300, -500), then `GetBurnVector` returns it to 1e-6 m/s.
    Failed before the fix (returned (100, -500, 300)); passes after.
  - `A_burn_along_the_remaining_vector_brings_it_to_zero` (`Fact`): a 100 m/s prograde node on an 80 km circular orbit inclined 30 degrees, lit 10 s
    before the node at 5 m/s^2, thrust along the remaining burn each 0.1 s until it is under 0.1 m/s. Failed before the fix (the remaining grew
    toward the runaway); passes after, with the node-time comparison.
- `ManeuverNodeRemainingBurnTests` (6): pass before and after.
- Run per class, `PERIAPSIS_MOD_CORPUS=<corpus>`: `MechJebNodeLiveOrbitTests`, `MechJebAscentNodeCallsTests`,
  `MechJebCircularise1897Tests`, `StandInOrbit*`.

## Corpus writes (not fixed here: the test classes in one run still change the corpus)

The corpus guard (plan 1659) flags the MechJeb and KerbalEngineer tests' writes into `KSP-modtest/GameData` (`ModuleManager.ConfigCache`,
`ModuleManager.Physics`, the ToolbarControl settings, the ScanSat logs) when several of them run in one process. The round-trip test on its own
passes the guard; in a run with the other node tests, the guard failed the burn test (the first test that ran after the writes). The writes come
from the stand-in's `GameHooks.InstallRoot`, which `NativeWorld` sets to the corpus when its collection starts, after `CorpusCopy.Provider`
redirects only the provider's plugin root (plan 1906's note). The small fix would be for the NativeWorld fixture to leave `InstallRoot` on the copy;
not made here, since it touches every test class in the collection.

## Runs

| Run | Purpose | Ap | Pe | Notes |
|---|---|---|---|---|
| 1906 run 1 (before this fix) | full ascent, `-ascent-until 12100` | runaway: 80 km at UT 11958, 79,864 km at 12081, NaN from 12082 | runaway | the node was right; the burn read 753 to 1058 m/s, uncut |
| 1909 run 1 | full ascent, `-ascent-until 12100`, the frame fix and the node-time comparison | 80,115 m (steady from UT 12093 to 12101) | 79,447 m | The engines cut at the 80 km apoapsis (stage 3, throttle 0.00 from about UT 12090); no runaway, orbit closed. pe is 0.6 km under 80 km, within the 10 % rule. The circularisation burn was not reached: the run stopped at UT 12101. The harness scenario reported FAILED on its mod-exception check ("no mod exception: 46"), the check 1906 and 1870 logged, not the burn. Out `C:/tmp/p1909-run1`, log `godot.log` |

## Open

- The corpus writes above.
- The circularisation burn itself was not measured in this run (the ascent stopped at UT 12101, one apoapsis pass after the cut). Next: an `-ascent-until` past the circularisation (about UT 12400) to read the closed orbit after the burn.
- The harness's mod-exception check (46 exceptions, mostly FAR and mod-loader warnings) fails the scenario; not changed here.
