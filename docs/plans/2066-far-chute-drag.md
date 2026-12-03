# Plan 2066: a parachute's drag under the hosted aerodynamics mod is counted once

**Status:** done on branch `2066-far-chute-drag`, measured with the modhost fixture (not the Godot harness). Continues plan 2058 (the chute
under FAR) and closes the two open items of plan 2062: the packed canopy's extra drag and the possible double count of about -430 N.

## Problem

Under FAR (`ExternalModules.ReplaceAerodynamics` on), `VesselAeroSampler.ReplacedWithOwnedParts` (plan 2058) adds our own sample of every part whose
drag cube the sim overrides to the mod's load. Two faults followed from that:

1. **A packed canopy was counted twice.** Its override is the packed cube, and FAR already gives the stand-in's drawn mesh its drag. Our packed sample
   was added on top: about -113 N to -485 N of axial drag on the owner's craft during the ascent (plan 2062's -430 N).
2. **A deployed canopy was counted twice.** FAR still sees the packed mesh of the canopy (its stand-in is not synced to the sim's deploy state), so FAR's
   load on the canopy part stayed in, and our deployed sample came on top of it.

## Fix

Three parts, each small:

- `VesselDragOcclusion.PackedOverrideParts` (sim, set by `DemoFreePlaySession` each step under FAR): the parts whose override is their closed cube (a
  chute with no open fraction, i.e. stowed, armed or cut; a deployable in phase Retracted). `ReplacedWithOwnedParts` gives those no sample of ours. The mod's
  load of them stays as it is.
- The provider reports the mod's load on each part the sim overrides (`ExternalAeroForces.PartLoads`, `ExternalPartLoad`, assembly frame, about the
  assembly origin like the totals). The native host collects them in `NativeModuleProvider.CollectAeroForces` for the part ids in
  `ExternalModules.AeroPartIdsWanted` (set by the session when FAR is on; the host maps each `Part` to its part id through `_flightParts`). The vessel's
  totals are the same with or without it.
- `ExternalAeroLoad.PartLoads` (sim, converted in `ExternalAeroLoadAbout` into the CoM-relative body frame, the same map and CoM shift as the total).
  For an open part, `ReplacedWithOwnedParts` takes the mod's share out (scaled by the dynamic pressure as the total is) and puts our sample in. An open
  part whose share the provider did not report keeps the mod's load and gets ours, as before (no change where nothing is known).

Without FAR the session sets `AeroPartIdsWanted` to null and nothing else is read: the no-FAR path is the same code as before.

Helpers: `VesselAeroSampler.External` now calls `FromBody`/`ExternalScale`, the same arithmetic as before, shared with the per-part share.

## Measurements

Owner's craft `test.craft` (`C:\tmp\p2062-craft\test.craft`, not committed): `mk1pod_v2`, `parachuteSingle`, `Decoupler_1`,
`fuelTankSmallFlat`, `restock-engine-125-valiant`. Fixture: `modhost/Tests/FarChuteAndLaunchTests.cs`, FAR aero, stability assist on, full throttle,
stage at 1 s, straight up from the pad. PartDatabase.cfg from the reference install (by path, `PERIAPSIS_PART_DATABASE`), mod corpus `KSP-modtest`
(read only).

### Ascent, chute packed (`Far_packed_chute_ascent_axial_drag`): sim's axial aero force vs FAR's own load (body Z, N)

The sim's axial force is drag plus lift (`LastDragForceBodyFrame + LastLiftForceBodyFrame`); FAR's is `LastExternalAero.ForceBody`.

| Alt (m) | Before: FAR axial | Before: sim axial | Before: sim - FAR (rel.) | After: FAR axial | After: sim axial | After: sim - FAR (rel.) |
|---|---|---|---|---|---|---|
| 500 | -175.5 | -288.7 | -113.2 (64.5 %) | -176.4 | -176.4 | 0.0 (0.00 %) |
| 1000 | -377.4 | -615.3 | -237.9 (63.0 %) | -380.7 | -380.7 | 0.0 (0.00 %) |
| 1500 | -568.7 | -904.5 | -335.9 (59.1 %) | -575.6 | -575.6 | 0.0 (0.00 %) |
| 2000 | -746.6 | -1163.5 | -416.8 (55.8 %) | -757.9 | -757.9 | 0.0 (0.00 %) |
| 2500 | -1930.8 | -2416.2 | -485.4 (25.1 %) | -2095.9 | -2095.9 | 0.0 (0.00 %) |

Acceptance (within 1 % of FAR's load): before, fails (largest 64.5 %); after, 0.00 % at every sample. The FAR column moves a little after the fix
because the craft's trajectory moves too (no canopy drag on the ascent any more).

### Descent under a deployed chute (`Far_aero_chute_descent`): descent 0.5 to 3.5 s after the canopy is Deployed

| Configuration | Canopy Deployed at | Descent (m/s) | Limit |
|---|---|---|---|
| No native host (plan 2058, not re-run) | 10.3 s | 34.66 | |
| FAR aero, before this plan (re-run here) | 10.3 s | 34.76 | 38.1 |
| FAR aero, after this plan | 10.3 s | 34.77 | 38.1 |

Within 10 % of the no-FAR run: yes. The canopy's share of FAR's load during the open phase (`PartLoads`, axial, 581 steps after Deployed) has a
mean of 6.9 N: at 20 m/s the stand-in's packed mesh gives almost no drag, so the deployed descent barely moves, as expected.

### Unit (`ExternalAeroPartShareTests`, quick tier, no install)

- Packed override under FAR: net force equals the mod's load exactly (before: our packed sample added on top).
- Open override with the mod's share on it: net force equals the pod's share of the mod plus our canopy alone (counted once).
- Open override with no share reported: our canopy is added to the mod's load, as before.

## Not done / open

- The ascent with the canopy **deployed** under FAR is not measured in a flight (the ascent test has the chute packed). The unit test covers the
  arithmetic; a flight measurement needs a canopy opened at height on the way up.
- The share is the host's per-part load on the stand-in's packed mesh. Syncing the stand-in's deploy state so FAR sees the open canopy itself (plan
  2058's "not done") remains out of scope; this plan takes FAR's share out instead.
- Debris is not affected: the mod's load is applied to the controlled vessel only (`DemoFreePlaySession` sets `ExternalAero` on the primary path),
  so a debris canopy is sampled by us alone and is not counted twice. `AeroPartIdsWanted` is therefore set for the primary vessel only, on purpose.
