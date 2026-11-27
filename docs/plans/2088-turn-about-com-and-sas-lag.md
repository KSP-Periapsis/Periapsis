# Plan 2088: a turning craft turns about its centre of mass; SAS settles with the steering lag (continues 2083)

**Status:** item B (the SAS wobble after a steering release) is fixed in part: the ringing is gone, but the settle is still about 1.5 to 2 s slower than
before plan 2083, so the settle target is **not met**. Item A (the pivot) is **not reproduced**: sim and drawing both turn about the centre of mass in every
measurement made here. Quick tier green, 0 warnings for `Periapsis.sln` and `godot/Periapsis.Godot.csproj` with `--no-incremental`.

## Problem (owner report, the "moho lander" craft, 59 parts)

- **A.** While turning, the craft looks as if it turns about the root part (the command pod at the top): the bottom slides side to side.
- **B.** Since plan 2083's 0.15 s first-order actuator lag, SAS wobbles after a steering input (overshoot and oscillation after the release).

## A: where the pivot is (measured, no change needed)

Checks, all with the moho craft unless noted:

1. **Sim.** The physics state is the centre of mass. Spawn places it at the centre of mass (`AftClearance` is measured from it); a mass change
   shifts it by the rotated centre-of-mass change (`CommitFreshPrimaryParts`), and a split puts each piece at its own centre of mass
   (`ComputeSplitStates`). `MassOf(parts).Com` equals `CraftAssembly.ComputeCom(parts)` to 0.0000 m over an 8 s burn (probe, every 30 ticks).
   The rebased body-frame parts have a mass-weighted mean of zero (`PrimaryCentreOfMassBodyFrame`).
2. **Drawing.** The head's root node sits at the state (`GodotFrames.Position(vessel)`), and every part holder is at `Position(VesselBodyLocalPosition)`.
   Largest holder error against the snapshot: 0.00081 m over 121 frames of the launch harness (float32 snapshot, the holder's own pose).
   The root's nose and up against the snapshot's camera-local axes: 0.11 deg, one tick of rotation (the probe reads the snapshot after the step).
3. **Rotation in both.** The top part (`solarPanels2`, 15.5 m from the centre of mass) and the bottom engine (`LiquidEngineLV-TX87`, 7.6 m) move
   in opposite directions in Z and Y during the turn, with the ratio of their displacements equal to the ratio of their distances (about 2:1). That is
   a rotation about the centre of mass (between them), at omega 0.075 rad/s. The top moves more than the bottom, not less.

So the pivot is at the centre of mass in both sim and drawing for this craft and this steer. The owner's "pivot at the top" is not reproduced. The
likely places it would come from are not in this path: a root that is not the centre of mass after a split with a non-mass-point centre of mass (checked: the
two centre-of-mass definitions agree on the moho craft; the Kerbal X's `CoMOffset` makes them differ by 0.8 mm), or the owner's craft after a stage
(not reproduced: the harness stage at 1 s did not split the 59-part vessel). **Open:** a trace from the owner's own flight (after staging) would settle it.

Permanent checks added: `Pivot2088Tests.The_body_frame_origin_is_the_centre_of_mass` (install tier), and a harness trace
(`-harness launch` with `PERIAPSIS_LAUNCH_STEER=<start s>,<length s>,<rate rad/s>`, report `pivotTrace`: root origin, top and bottom part offsets, the
nose and up errors and the largest holder error; read by `Scripts/Harness/Flight/PivotCheck.cs`).

## B: the lag-aware loop

**Cause.** The rate loop and the attitude hold answer the rate the craft shows now. The torque they demand reaches the craft 0.15 s late, so the craft keeps
turning for the lag after each demand is reduced, and a loop with a delay in it rings. The ringing was measured with the 2083 code: 5 rate reversals after the
release on the moho craft, an attitude undershoot of 0.47 deg below its settled value, and the rate still above 5 mrad/s at 8 s (the run's end).

**Change** (`sim/Physics/FlightControls.cs`, `sim/Physics/ControlHandover.cs`):

- `ControlHandover.Delivered`: the lag's state, the torque on its way to the craft.
- The rate loop and the hold are answered at the rate the craft will have once that torque has acted: `omegaNow = ω + τ·T_on_its_way / I`, with the torque
  clamped to the per-axis capacity of the wheels, gimbal and RCS (the surfaces' share is not in it; see *Open*).
- The hold answers the attitude error the craft will have after the same lag: `axis = error − τ·ω` (the first-order prediction).
- Tried and rejected: the prediction only for craft with no surface authority (it left the Kerbal X ringing: its authority counts as surfaces), and the
  braking term without the inner lag (no change in any trace).

This is a Smith-type predictor for a first-order actuator: with the exact lag state, the predicted rate is the rate of the lag-free craft, so the loop
answers the same plant it would without the lag. The owner's lag stays (0.15 s, first order).

### Numbers (probe, `Probe2088Tests`, pad launch, 30 Hz, steer 0.5 rad/s for 0.5 s at 2.0 s, 8 s run)

| Craft | Build | Peak joint ratio | Rate reversals after release | Largest attitude undershoot after release | Settle (last time more than 0.05 deg from the end value) |
|---|---|---|---|---|---|
| Moho | before 2083 (`556d4197`) | 98.5 % (MK1Fuselage) | 1 | 0.005 deg | 3.13 s |
| Moho | 2083 (origin/main, `d91fd6d2`) | 61.4 % | 5 | 0.474 deg | 7.97 s |
| Moho | this plan | 61.1 % | 1 | 0.002 deg | 5.17 s |
| Kerbal X | before 2083 | 29.4 % | 1 | 0.004 deg | 3.10 s |
| Kerbal X | 2083 | 29.4 % | 13 | 0.095 deg | 7.73 s |
| Kerbal X | this plan | 30.1 % | 1 | 0.003 deg | 4.60 s |

Launch harness (`-harness launch`, moho craft, `PERIAPSIS_LAUNCH_STEER=2,0.5,0.5`, stage at 1 s, 30 s): peak joint 74.97 % (MK1Fuselage) on the 2083
build, 60.9 % on this plan, no breaks. The FL-T tank joints (`Size1p5_Tank`, `restock-fuel-tank`): 2.0 % (probe, both builds). The harness's
`pivotTrace` for this run: largest holder error 0.00081 m, nose and up 0.1 deg (one tick).

Post-release rate-reversal peak (`oppositePeakRate` in the trace): 0.081 rad/s on the 2083 build, 0.064 now (the restoring swing). It is not an attitude
overshoot: the attitude's undershoot below its settled value is 0.002 deg.

### Not met: settle

Settle is still slower than before 2083 (5.2 s against 3.1 s on the moho craft; 4.6 s against 3.1 s on the Kerbal X). The cause: the 2083 lag lets the
craft turn further during the steer (the attitude peaks at 3.0 to 3.5 deg, against 1.7 to 1.9 deg before 2083), so the return is longer. A lower damping
ratio or a higher hold stiffness did not change the tail (the hold saturates its capacity on this craft: the damping ratio 0.7 to 1.0 gave identical traces),
and the braking term's inner lag did not either. **Open:** the return is capacity-limited on this craft; the next probe should measure the hold's torque
against its capacity during the return.

### Test changes

- The 2062 and 2083 tests pass unchanged. Targeted run (flight, attitude, gimbal, SAS, rover, plane, jet classes, Install tier included): 1158 passed,
  3 failed, all three failing on the untouched origin/main too (`PlaneHandling355Tests` sideslip and pulse, `JetAltitude368Tests` capped climb); origin/main
  also fails four more of the same classes (cruise and weathervane) that pass here.
- New: `Pivot2088Tests` (two install-tier tests: the centre-of-mass origin, and a steering release with no attitude undershoot and at most one rate reversal).

## Open

- **A:** not reproduced. Needs a trace from the owner's flight after staging (the harness stage did not split the vessel).
- **B, settle:** still about 1.5 to 2 s slower than before 2083 (capacity-limited return).
- **B, surface craft:** the predictor applies to every craft, including craft with aerodynamic surfaces; on the plane tests it is neutral (the three failures are on
  origin/main too). Whether the surface axes need their own prediction (aero damping is not in it) is not measured.
- **B, integral:** the owner asked for a small slow clamped integral for steady offsets; not added (the hold has no integral term; the steady offset of the moho
  craft is 0.6 deg after the return, unchanged by this plan).
