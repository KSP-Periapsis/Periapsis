# Plan 2062: the owner's craft tips over under FAR with SAS on (continues plan 2061)

**Status:** reproduced; **not fixed**. The tilt-over is reproduced with the owner's own craft file and the Godot launch harness,
and it does not come from a conversion error in the hosted load that I could find. Its cause is FAR's own load: the lateral lift on
the top of the stack puts the centre of pressure ahead of the centre of mass, and the craft has no control authority to answer it.
Acceptance (within 5 degrees to burnout with FAR) is **not met**. Whether FAR's lift on this craft is physically right is open (see Open).

## Problem (owner report)

Owner's craft `test.craft` (copied to `C:\tmp\p2062-craft\test.craft`, not committed): `mk1pod_v2`, `parachuteSingle`, `Decoupler_1`,
`fuelTankSmallFlat`, `restock-engine-125-valiant` (ReStock, `thrustPercentage = 40`). Launched straight up, SAS on, FAR loaded. At about
2 km it tilts over. Without FAR it stays straight.

## Reproduction (Godot launch harness, the owner's flow)

`-harness launch -craft test.craft -install KSP-modtest -mods <list>`, `PERIAPSIS_MODHOST_NATIVE=1`, `--max-fps 30`,
`--audio-driver Dummy`, `--log-file`, temporary `-saves`, `-content-settings`, `-game-settings`. Full throttle, one stage request at 1 s,
30 s run. Stability assist is on by default in this harness, which is the SAS the owner had.

Mod sets: **FAR** = `000_Harmony,000_KSPBurst,000_SerializationFix,ModuleManager.4.2.3.dll,ROUtils,ModularFlightIntegrator,FerramAerospaceResearch,KSPCommunityFixes,ReStock,ReStockPlus`.
**No FAR** = the same list without `FerramAerospaceResearch`. **Full standard list** = the list in `modhost/README.md` (plan 1966).

The Valiant is in **ReStockPlus**, not ReStock (`ReStockPlus/Parts/Engine/125/restock-engine-valiant.cfg`); with only ReStock the part is
dropped and the craft has four parts and never lifts. Both mod sets must include `ReStockPlus`.

### Before (no fix): tilt from vertical (degrees) at each 500 m, harness launch, 30 s

| Alt (m) | No FAR: t (s), tilt | FAR: t (s), tilt | FAR, no parachute: t (s), tilt |
|---|---|---|---|
| 500 | 14.0, 0.30 | 14.0, 2.00 | 13.0 (505 m), 0.20 |
| 1000 | 19.0, 0.40 | 19.0, 4.00 | 18.0, 0.00 |
| 1500 | 23.0, 0.60 | 22.5, 6.70 | 21.5, 0.80 |
| 2000 | 26.0, 0.70 | 26.0, 49.6 | 24.5, 9.50 |
| 2500 | 29.0, 0.80 | 29.5, 108 (tipped) | 27.0, 66.5 |
| Largest tilt to 30 s | 0.80 | 111.5 (tipped over, pitch -21.5 at 30 s) | 94.5 |

The full standard mod list gives the same FAR numbers to the 0.1 degree (`std` run: 1.8, 3.7, 6.7, 32.9, 108.4 at the same altitudes; the
other mods do not change it). The owner's 2 km tilt-over is reproduced.

### Per-part loads, FAR, 23 s (the host's per-part sums, kN, host world frame, `PERIAPSIS_PART_AERO_LOG=1`)

| Part | Force (kN) | Own torque (kN m) | Lever p (m) | Lateral force to the craft axis (kN) |
|---|---|---|---|---|
| mk1pod.v2 | (-0.096, 0.042, -0.149) | (-0.003, -0.033, -0.010) | (0, 0, 0) | 0.17 |
| parachuteSingle | (-0.321, -0.093, -0.571) | (0.117, -0.167, 0.056) | (-0.40, -0.03, 0.52) | 0.62 |
| Decoupler | ~0 | 0 | (0.28, 0.02, -0.36) | ~0 |
| fuelTankSmallFlat | ~0 | ~0 | (0.50, 0.04, -0.64) | ~0 |
| restock-engine-125-valiant | (-0.097, 0.046, -0.491) | (0.036, -0.399, 0.004) | (0.97, 0.08, -1.24) | 0.38 |

Sum of the host's torques about the assembly origin: |tau| = 483 N m. The sim's torque about the origin (`torqueOrigin` = `torqueCoM` + com x F)
at the same step: |tau| = 480 N m. The conversion adds up.

### Checks on the hosted load (what I ruled in and out)

- **Dynamic pressure scale.** `qHost` (the host's `0.5 rho v^2`) equals `qSim` (our sim's air) to every printed digit on every step
  (7011.6 = 7011.6 at 18 s, 11849.9 at 23 s). The scale in `VesselAeroSampler.External` is 1.000. Not the cause.
- **Torque reference.** The host sums `t + p x f` with `p` the part's transform position under a floating origin whose active vessel
  is at 0, so the torque is about the assembly origin. `ExternalAeroLoadAbout` takes it to the centre of mass as `tau_O - com x F`. The
  sign and the mirror (`-AssemblyToBodyPosition`) are consistent with a reflection map. Changing the reference point only shifts the torque
  by `com x F`; it does not move the line of action of the force, which is the same from either reference. Not the cause (no evidence it is).
- **Line of action.** `cop = F x tau_CoM / |F|^2` at 23 s is (-0.44, 0.13, 0.79) m from the CoM, so the force acts about 1.0 m above the
  CoM at the axis (the per-part lateral centroid agrees: about 0.5 m above the CoM). Stable would need it below the CoM. Our own aero
  (no FAR) has its CoP on the axis at 0.01 m and almost no lateral force at any tilt.
- **Lift direction.** The lateral force is perpendicular to the air-relative velocity, and its component along the flow is the drag. The
  lift points away from the windward face, which is what an inclined body does. The sign is physically the destabilising one for a CoP
  ahead of the CoM.
- **Our aero against FAR's, same airspeed (23 s).** FAR: axial -635 N, lateral ~1030 N (lateral/axial 1.6). Ours (no FAR, 147 m/s at
  0.7 degrees): axial -2595 N, lateral 49 N. FAR's body lift is about 8 times our fitted body-lift slope and its axial drag is about a
  quarter of ours at this airspeed. These are the two real differences; they are FAR's model against ours.
- **Control authority (CORRECTED).** My earlier claim that the Valiant has no gimbal was wrong: a `head` cut off my grep of its part file.
  `restock-engine-valiant.cfg` line 375 has `ModuleGimbal` (`gimbalRange = 5`; the merged cache says 7.5). Our catalogue has it
  (`TryParseGimbal` gives 1 for `restock-engine-125-valiant`), and the Mk1 pod's `ModuleReactionWheel` (5 kN m per axis) is there too.
  The zeros I read earlier came from `DemoFreePlaySession.LastControlTorque`, which is not the physics step's result. The physics step
  (`FlightForDiagnostics`) shows both sources acting, see "Control sources in flight" below.
- **Parachute.** Removing the stowed parachute (`nochute.craft`, the same stack without it) still tips: 9.5 degrees at 2 km, 94.5 at 30 s.
  So the chute is a contributor (0.62 kN of the lateral force at 23 s) and not the whole cause.
- **Owned parts.** `ReplacedWithOwnedParts` adds our own sample for parts with a cube override (the parachute here: our -430 N axial at 23 s)
  on top of the host's load for those parts. That is a possible double count of drag on the chute, but it is axial and small, and the
  tilt does not depend on it.

## Control sources in flight (physics step, FAR, `-harness launch`)

Body frame, N m, from `FlightForDiagnostics` (the physics step). Gimbal angle is the pitch deflection in degrees.

| t (s) | Alt (m) | Tilt (deg) | Aero torque about CoM, Y | Gimbal torque, Y | Gimbal pitch (deg) | Wheel torque, Y (roll Z) |
|---|---|---|---|---|---|---|
| 7.5 | 133 | 0.2 | -42 | 40 | -0.05 | 0 |
| 15.5 | 666 | 2.0 | -234 | 244 | -0.39 | 0 (Z -1.1) |
| 19.5 | 1106 | 3.4 | -415 | 431 | -0.69 | 0 (Z -5.2) |
| 23.5 | 1671 | 8.0 | -1383 | 1297 | -2.06 | 0 (Z -27) |
| 25.5 | 2001 | 31 | -7006 | 4732 | -7.5 (limit) | 1583 (Z -145) |
| 27.5 | 2317 | 97 | -5089 | 4744 | -7.5 (limit) | 1748 (Z -370) |

The gimbal holds the aero moment with a small deflection until about 23 s. From about 2 degrees of deflection on, the gimbal's torque is
set by its deflection against the ~36 kN m of thrust lever (the Valiant at 40 %), so 7.5 degrees is about 4.7 kN m. The aero moment reaches
7 kN m at 25.5 s, the gimbal saturates, and the pod's wheel gives only 1.6 to 1.7 kN m of its 5 kN m on pitch/yaw in the steps that
follow. Its roll wheel acts on Z as expected.

So SAS is acting. What it cannot do is hold the tilt once the aero moment passes the gimbal's ~4.7 kN m. Open questions, not answered
here: why the gimbal's deflection lags the demand between 19 and 23 s (demand ~2.8 kN m at 23.5 s, gimbal torque 1.3 kN m at 2 degrees),
and why the wheel's pitch/yaw share after saturation is well under its 5 kN m. The first is in the allocation between gimbal and wheel
(`ControlTorque`, "GIMBAL FIRST"); the second in the same allocation or the hold's rate law (`AttitudeHoldTimeConstantSeconds` 1.0,
`AttitudeHoldCivilityCeilingRadPerSec` 0.785, `DefaultResponseTimeSeconds` 0.25).

## Findings

1. The owner's tilt-over reproduces: FAR, the owner's craft, the launch harness with SAS on: 49.6 degrees at 2 km, tipped by 30 s.
   No FAR: 0.7 degrees at 2 km. The same happens with the full standard mod list.
2. The aero moment is the destabilising term (lateral lift on the top of the stack). The craft is not uncontrolled: the gimbal and the pod's wheel act (see Control sources in flight). The tilt-over happens when the aero moment passes the gimbal's ~4.7 kN m at full deflection, with the wheels adding little on pitch/yaw. Whether the SAS gain or the allocation should have held it earlier is open.
3. The torque reference point, the dynamic pressure scale and the frame conversion check out (above). They are not the fault I was asked
   to find.
4. Plan 2061's "10 to 12 times" torque ratio is consistent with FAR's body lift against our fitted body-lift model (this plan measures
   the lateral-to-axial load about 8 times ours at 23 s). It looks like a model difference, not a unit or reference error, but the
   2061 craft was not re-measured here.

## Outcome

Acceptance is **not met**. The craft stays within 2.5 degrees to 28.5 s, then tips at about burnout (the vertical speed peaks at
30.5 s, so burnout is about 30.5 s). The FAR moment outruns the gimbal and the wheel together from about 30 s on (numbers below).

Changes in this plan (both are generic, both change behaviour for every craft with a gimbal or wheels):
1. `AttitudeHoldTimeConstantSeconds` 1.0 s -> 0.5 s. The hold's restoring stiffness is `I / (T_hold x response)`: 4 I at 1.0 s and 8 I
   at 0.5 s. FAR's moment slope here is about 10 kN m/rad (~5.8 I), which 4 I cannot hold. The cascade (0.5 s outer, 0.25 s inner)
   still settles (the limit-cycle and settle tests pass).
2. The gimbal and the wheels share the demand per axis in proportion to their capacities (`SharedWithWheels`), instead of gimbal first
   and wheels on the remainder. RCS still comes before the wheels, so with RCS present the wheels idle (as before).

Tests changed to the new policy: `GimbalAuthorityTests.BlendOrder_GimbalAndWheelsShare_ThenRcs` (was gimbal-first); `AssistTrim355Tests`
proportional-only error now 14.3 degrees (was 0.5 rad at 1 s). Targeted: GimbalAuthority, AssistTrim355, ControlAuthority,
GimbalThrustRotation, ControlSurfaces112M2, Attitude* all pass (151 tests). Quick tier (below) passes.

| Measure (owner's craft, FAR, harness launch, SAS on) | Before (1.0 s hold, gimbal first) | After (0.5 s hold, shared) |
|---|---|---|
| Tilt at 1.5 km | 6.7 deg (22.5 s) | 2.6 deg (22.5 s) |
| Tilt at 2 km | 49.6 deg (26 s) | 3.0 deg (26 s) |
| Tilt at 28.5 s | 2.5 deg, rising | 4.3 deg |
| Tilt at 30 s | 13.3 deg | 16.0 deg |
| Tilt at burnout (~30.5 s) | ~24 deg | ~28 deg |
| Largest tilt to 45 s | 111.5 deg (30 s run) | 100 deg (tipped) |
| Within 5 deg to burnout | no | no (5 deg crossed at 28.8 s) |

Before, 0.5 s hold only (gimbal first, 150 s run): tilt 2.1 at 25 s, 7.1 at 29.5 s, 13.3 at 30 s, tipped by 31 s. With the shared allocation
the wheels act from about 28 s instead of being idle until the nozzle stops.

Moments about the CoM, Y axis, body frame, N m (after shared allocation, 150 s run):

| t (s) | Aero moment | Gimbal (cap ~4.77k at 7.5 deg) | Wheel (cap 5k) | Delivered sum | Short by |
|---|---|---|---|---|---|
| 28 | -938 | 428 | 451 | 879 | 59 |
| 29 | -1,930 | 833 | 876 | 1,709 | 221 |
| 30 | -5,365 | 2,338 | 2,456 | 4,794 | 571 |
| 30.5 | -8,585 | 3,611 | 3,790 | 7,401 | 1,184 |
| 31 | -12,924 | 4,766 | 5,000 | 9,766 | 3,158 |

At 31 s the FAR moment (12.9 kN m) exceeds the gimbal plus wheel combined (9.8 kN m) by about 3.2 kN m, so it cannot be held with this
craft's authority. Before 30 s the shortfall is ~0.2 to 0.6 kN m: the hold's stiffness, not authority, sets the lag there.

## Diagnostics added (kept, diagnostic only)

- `godot/Scripts/Harness/Harness.cs` (launch scenario trace): `com`, `demand`, `airspeed`, `qSim`, and when a hosted load exists `qHost`,
  `force`, `torqueCoM`, `torqueOrigin`, `cop`; our own `ourForce`, `ourTorque`, `ourCop` from the flight session.
- `modhost/Runtime/NativeModuleProvider.cs`: `LastPartAeroLog`, the active vessel's per-part loads, only when `PERIAPSIS_PART_AERO_LOG=1`
  (off by default: a string per part per step is not free).

## Tests and checks run

See the report for the build and test lines (`dotnet build --no-incremental`, quick tier).

## Open

- Is FAR's lift on the top of this stack right? The numbers say FAR's body lift is about 8 times our fitted model and its drag about a
  quarter of ours at this speed. Settling that needs a reference of real FAR behaviour for this craft (the owner's game, or a FAR number
  for the stowed parachute and the pod), not a change to the sim.
- The engine's own torque (-0.40 kN m at 23 s, the largest single term) is a pure couple from FAR on a part whose lateral force is small.
  Its source is not established.
- The gimbal/wheel allocation and the hold gain (see Control sources in flight): a generic fix there is the candidate, not yet made.
- Harness runs stop at 30 s. Burnout is later; the 5 degree check to burnout is not measured here.
