# 1737 task: a leaning rover's tyres sink into the ground

Plan: `1737-rover-lean-wheel-sink.md`. Branch `1737-tipped-wheel-in-ground`.

## Steps

- [x] Read the partial diff (drag-cube width, shifted contact point) and the scratch dump; replace both.
- [x] Tyre width from the part's support hull: `data/Parts/TyreFaces.cs` (rim points at or beyond 0.85 of the wheel radius from the spin axle),
  `PartExtentKey.TryGet` made generic over the table value, `DemoFreePlaySession.TyreFaceOf` (memoised per hull array).
- [x] Shoulder casts: `GroundContactDynamics.Step` casts the centre and both faces per tyred wheel, and the wheel rests on the deepest candidate.
- [x] `TyreShoulderContactTests` (in code, no save or install needed for the wheel geometry).
- [x] Negative control: the same test file on `origin/main` (fails: "Wheel 0 is not in contact, but its tyre reaches 0.0749 m into the ground").
- [x] Quick tier: `Periapsis.Data.Tests` 1346 passed, 0 failed; `Periapsis.Sim.Tests` 6189 passed, 0 failed, 1 skipped.
- [x] Install-backed checks (`PERIAPSIS_KSP_INSTALL` = the reference install, read only): 206 of 206 passed across ControlFacing1738, GroundContact*,
  GearBuildingContact544, GearControl091, LegLanding440, PlaneHandling355, Plane355, RearWheelSteer, RoverDriving, RoverRollInput, RoverSuspension341,
  RoverInvertedPendulum, RoverRadialDrive638, WheelSteering228, WheelSuspension, WheelSpeed333, PerWheelBrake*, WheelBrakeAbs, LandingAids386,
  LeftCraftWheels607, RoofWheels115, PickupWheel706, LeftPlane632. No test class is named for the Crater Crawler or Bug-E Buggy craft; those were
  not run as separate checks.
- [x] Quicksave dump (scratch, deleted): rest tilt 53.3 deg on `origin/main`, 0.37 to 0.42 deg on this branch.
- [x] Builds: `dotnet build Periapsis.sln --no-incremental` 0 warnings, 0 errors; `godot/Periapsis.Godot.csproj --no-incremental` 0 warnings, 0 errors.
- [ ] Harness frame cost (ms per frame, three shoulder casts per tyred wheel): not measured.
- [ ] The tyre-centre frame question (see the plan's open points): owner's decision.

## Checks in detail

Quicksave (the owner's copy, read only, scratch dump, not committed):

| | `origin/main` | This branch |
|---|---|---|
| Tilt at frame 0 / 185 / 295 (deg) | 30.3 / 53.3 / 53.3 | 30.3 / 0.37 (frame 65) / 0.40 |
| Wheel compressions at frame 295 (m) | 0.0023 (in), 0.0393 (in), 0.0216 (in), 3 wheels in air | 0.0293, 0.0318, 0.0231, 0.0257, 0.0175, 0.0200 (all in) |

Tyre faces read on the quicksave's wheels (spin axle, metres from the part origin): -1.745 and -0.498, a 1.25 m tyre; the drag cube of the same
wheel is 1.007 m wide in X, centred at -0.504. The two frames differ by the MODEL block offset (see the plan).

Fixture (`TyreShoulderContactTests`, four-wheel rover, 30 degree lean pivoting on wheel 0's anchor, 0.2 m tyre half width, 0.5 m radius):

- `origin/main`: wheel 0 centre penetration -0.038 m (not in contact), high shoulder +0.077 m, low shoulder -0.154 m. Fails.
- This branch: passes; the readout compression equals the deepest candidate within 1 cm.

## Hand-back

Commit, squash-merge and push: see the report.
