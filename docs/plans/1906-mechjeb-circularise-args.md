# 1906: MechJeb's circularisation node was 931 m/s where the live orbit needs 713.5 m/s; the stand-in's GetOrbitNormal was in the wrong frame

Branch `1906-mechjeb-circularise-args`, from `1902-mechjeb-ignition-lead` (49c857e8). Not pushed, not committed until the owner's go-ahead
for commit (see the report).

## Goal

Plan 1902 found the circularisation node asked for 931 m/s where the live orbit needs 713.5 m/s, and left the call not reproduced. The aim here:
decode `DriveCircularizationBurn` at the IL level, reproduce its call chain on the live state, find the fault in the stand-in, and confirm with a
full ascent that apoapsis and periapsis land in 80 to 120 km.

## Result

1. **The node is `PlaceManeuverNode(vessel, orbit, inc + circ, UT)`; the sum is right, the placement is not.** The IL of
   `DriveCircularizationBurn` (`MechJebAscentNodeCallsTests.Drive_circularisation_burn_il_with_operands`) is:
   `inc = DeltaVToChangeInclination(orbit, UT, DesiredInclination)`; `circ = DeltaVToCircularize(PerturbedOrbit(orbit, UT, inc), UT)`; then
   `PlaceManeuverNode(vessel, orbit, inc + circ, UT)`. The orbit is `ComputerModule.Orbit`, the UT is `NextApoapsisTime(Orbit, VesselState.time)`,
   and there is no second node. Plan 1902's candidates about the orbit object, the UT and the sum are all refuted: the chain on the live state
   (`MechJebNodeLiveOrbitTests.Drive_circularisation_chain_on_the_live_state`) gives `inc` 0.52 m/s, `circ` on the perturbed orbit 713.29 m/s,
   and their sum 713.29 m/s.
2. **The fault is in `PlaceManeuverNode`'s conversion, through the stand-in's orbit normal.** `VesselExtensions.PlaceManeuverNode` stores
   `node.DeltaV = OrbitExtensions.DeltaVToManeuverNodeCoordinates(orbit, UT, dV)`, which is
   `(RadialPlus·dV, -NormalPlus·dV, Prograde·dV)`. `RadialPlus` and `Prograde` are the stand-in's `Orbit.Prograde`/`Up` in world axes, which
   give a correct prograde (dot 713.29 = |dV|). `NormalPlus` is `OrbitExtensions.OrbitNormal(o) = -GetOrbitNormal().xzy`, so it expects
   `GetOrbitNormal()` in the inertial frame. The stand-in returned the world-frame normal, so `NormalPlus` was (0, 0, -1) where the orbit's
   normal is (0, -1, 0): dot with the prograde was 0.84. The node's components came out (0.28, -598.55, 713.29), magnitude 931.15, and that
   magnitude is what the node's DeltaV and the stand-in's `GetBurnVector` both read (the burn was asked for 931 m/s).
   The 597 m/s "inclination term" of plan 1902 is the same error seen from the other side: sqrt(931² − 713²) = 598 is the normal projection, not
   a real inclination change (the inclination change on this orbit is 0.52 m/s).
3. **The fix (`modhost/Stubs/Assembly-CSharp/World.cs`, `IvaAndFlightInfo.cs`).** `Orbit.GetOrbitNormal()` returns the inertial normal (the
   elements' own vector, unswapped), as MechJeb's `OrbitNormal` expects. The stand-in's world-space users keep their old values through a private
   `GetOrbitNormalWorld()` (the inertial normal through `PeriapsisInertialToWorld`, as before): `getRelativePositionFromTrueAnomaly`,
   `TrueAnomalyFromVector`, `RelativeInclination` and `AscendingNodeTrueAnomaly`. `ManeuverNode.BurnFromComponents`' normal is
   `-GetOrbitNormal().normalized` (was `-GetOrbitNormal().xzy.normalized` of the world vector, the same value). The node's DeltaV is now the world
   dV: |components| = 713.29 and the normal part is 0. The fix changes only the value the mod reads for the orbit normal and the stand-in's
   internal values where they are unchanged by construction.
4. **Ascent.** See the Runs table below.

## Refuted hypotheses (plan 1902's list, and this plan's)

- **A different orbit or UT in the call.** The IL passes `ComputerModule.Orbit` and `NextApoapsisTime(Orbit, VesselState.time)`; on the live state
  the chain gives 713.29 m/s (test above).
- **The inclination term.** `DeltaVToChangeInclination` to the desired 0 is 0.52 m/s on the live state; its sum with the circularisation is
  712 to 714 m/s in every reading. The normal projection, not the inclination change, makes the 931.
- **A frame difference between `DeltaVToCircularize` and the node.** The circularisation vector is along the stand-in's `Prograde` (dot = |dV|).
  The fault is confined to the normal axis.
- **`PerturbedOrbit`.** The perturbed orbit's circularisation (713.29) differs from the live one (713.73) by 0.4 m/s: it is not the cause.

## Tests

- `modhost/Tests/MechJebNodeLiveOrbitTests.cs`: `Drive_circularisation_chain_on_the_live_state` reproduces the IL chain and asserts the node's
  DeltaV magnitude equals the world dV (713.29) within 0.5 m/s, its normal component is 0, and `GetBurnVector` agrees. It failed before the fix
  (the node read 931.15) and passes after it.
- `modhost/Tests/MechJebAscentNodeCallsTests.cs`: `Drive_circularisation_burn_il_with_operands` decodes the IL of the node chain
  (`DriveCircularizationBurn`, `PlaceManeuverNode`, `DeltaVToManeuverNodeCoordinates`, `PerturbedOrbit`, `NormalPlus`, `OrbitNormal`, ...).
- Passing after the fix, run per class (`PERIAPSIS_MOD_CORPUS=<corpus>`): `MechJebNodeLiveOrbitTests` (3),
  `StandInOrbit*` (8), `MechJebCircularise1897Tests` and `MechJebAscentNodeCallsTests` (4), `ManeuverNodeRemainingBurnTests` (6).
- A run that mixes these classes fails with the corpus guard (plan 1659): other classes write their mods' settings and logs into the shared
  corpus (see "Corpus writes" below). The guard names the files; it is not a failing assertion.

## Corpus writes (a finding, not fixed here)

The mods' settings and logs are written under `<corpus>/GameData` during MechJeb and KerbalEngineer test runs
(`MechJeb2/Plugins/PluginData/MechJeb2/mechjeb_settings_*.cfg`, `KerbalEngineer/KerbalEngineer.log`, `KerbalEngineer/Settings/*.xml`,
`SCANsat/PluginData/Settings.cfg`, `TriggerTech/KerbalAlarmClock/...`, `ModuleManager.ConfigCache`). Those files were overwritten during this
plan's runs, so the corpus is not byte-identical to the install it was copied from. The mods regenerate them. The place they go is the
stand-in's `KSPUtil.ApplicationRootPath` (`GameHooks.InstallRoot`), which `CorpusCopy.Provider` does not redirect; a fix belongs in the test
harness, not in the stand-in.

## Runs

| Run | Purpose | Ap | Pe | Notes |
|---|---|---|---|---|
| (1902 run 1, before the fix) | node trace to UT 12000 | 176.4 km | 79.9 km | node 931 m/s |
| 1906 run 1 | full ascent with the fix, `-ascent-until 12100` | runaway: 80 km at UT 11958, 79,864 km at UT 12081, NaN from 12082 | runaway (pe -476 after the NaN) | the node is right (remaining 697 to 712 m/s on the coast, was 931); the burn is not cut (see Open). Out `C:/tmp/p1906-run1`, not kept |

## Open

- **The ascent still fails (goal not met).** With the node at 713 m/s the burn starts at UT 11934, and the remaining burn reads 753 m/s at
  UT 11945 and 1058 m/s at UT 11956: it grows while the engine is thrusting, so MechJeb's node executor never ends the burn. The apoapsis
  went 80 km (11958) to 94 km (11956) to 79,864 km (12081). `ManeuverNode.GetBurnVector` (plan 1872's planned-versus-current comparison,
  taken at the node's first reading and compared at the orbit's epoch) is the next suspect. Not investigated here.
- The corpus writes above.
- Whether the node's DeltaV also reads right in the sim's HUD (the sim is not implicated; its apsides agreed with the stand-in in plan 1902).
