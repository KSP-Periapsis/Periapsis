# 333 - Water physics, throttle wheels, wheel speed and grip, parachute along the airflow, camera collision

**Status:** DONE (2026-10-17). Branch `333-water-wheels-chute-cam`. Godot head and shared `sim/` (Unity frozen).

## 1. Water

**Problem.** The sea was a rigid plane at sea level (`SurfaceQuery.ContactRadius`) that the ground paths held a craft on; a craft could not float, sink or splash.

**Fix.** `WaterBuoyancy` (pure, `sim/Physics`) and `DemoFreePlaySession.Water.cs`. Over water at least 2 m deep (`DeepWaterMetres`) the session handles a physics step itself instead of the ground paths (rails and warp holds keep the old sea-level rest):
- every part is its drag-cube box; volume is 0.75 of the box (`FillFactor`, [H]); the submerged share is where the box's vertical extent meets the water plane; each part pushes up with the weight of the water it displaces, at the centroid of the submerged slab, so a craft floats, heels and rights itself;
- water drag per part: quadratic (Cd 1.0 on the area it presents to its own motion) plus a linear viscous term (2000 N s/m per m2), clamped so one part never reverses its own share of the craft in a step; angular damping follows from the point velocities;
- splashdown: when the lowest part box first reaches the water the same impact cascade as a ground touchdown runs at the arrival speed (parts break above their `crashTolerance`; a total verdict crashes the craft);
- integrated in 10 ms substeps on top of the step the ordinary integrator took; a seabed floor under a sunk craft; no rails handoff while in water.

**Numbers** (`Water333Tests`, install-backed, Kerbin open sea east of the pad): Mk1 pod + chute dropped from 3 m at 3 m/s (7.5 m/s at the water, nothing broke): lowest CoM 0.71 m under, settles at 0.23 m under with 0.89 m3 displaced (8,700 N, the pod's weight), fastest rise 0.92 m/s. At 21 m/s the pod and chute are destroyed (tolerance 9). Kerbal X (73 parts) dropped from 2 m: floats, displaces 123 m3, fastest rise 0.73 m/s, no jump.

## 2. Throttle drives powered wheels

`driveThrottle = clamp(PitchRate + Throttle, -1, 1)` in the ground-contact step and in the EC demand. W/S and the throttle keys both accelerate; the brake stays B.

## 3. Wheel speed, hill climbing, slopes

Measured (`WheelSpeed333Tests`): four RoveMax M1 on flat ground, full drive.
- Limiter found: the motor force was `torqueCurve(speed) x taper(speed / wheelSpeedMax)`; the curve already runs to zero at 34 m/s, so the extra linear taper (to 42 m/s) cut the force a second time. The wheel model on its own topped out at 33.7 m/s; with the install's drag cubes and the real rover body, 23 m/s, and 18 m/s with the 4 EC wheels draining a small battery. Drive grip was 0.3 x load (`frictionAdherent`), so a 500 kg rover could not climb 20 degrees (needs 0.36).
- Fix: no taper when the part has a torque curve; the drive friction is the part's `frictionPeak` (1.5 for the M1; new `WheelSpec.FrictionPeak`), `frictionAdherent` as the fallback.
- After: real parts (roverBody_v2 + four roverWheel1, install drag cubes, unlimited EC): 27 m/s at 3.2 s, 31.05 m/s top (the owner's 31). The aero-free rig reaches 27 m/s at 4.8 s and tops at 34.0.
- Climb from standstill (light rover, 500 kg): 20 degrees: 101 m in 6 s; 30: 79 m; 45: 39 m (speed 11.5 m/s, traction-limited); 300 kg at 45: 53 m. No tilt off the slope.
- 3b (speed lost on a small slope): rolling at 17 m/s onto 5 and 10 degree slopes loses 2.08 and 3.77 m/s in 2 s, against g sin(theta) + Crr g cos(theta) = 2.10 and 3.79. The wheel model does not brake on a slope change. The reported 17 to 10 m/s drop is not from the wheels.
- Terraces: the shared sampler (bicubic, `BodyElevationSampler`) along three 400 m lines through the space centre (west and north of the pad, 3 km west) changes by at most 0.002 m per metre (0.1 degree); no steps. Terraces seen on screen are not in the collision surface; the mesh LOD is the next suspect (not touched).

## 4. Parachute along the airflow

Cause found (corrects plan 329): the wobble was **body lift**, not the cube's side-face drag. A chute part has a drag cube and no lifting-surface entry, so plan 120's body lift gave its 72 m2 side faces 50 kN m of torque at 30 m/s. Measured with `CaptureDragBreakdown`: the chute's `CubeTorque` 9 to 19 N m, its `SurfaceTorque` 50,000 N m.
Fix: `VesselDragOcclusion.FlowAlignedParts` (the primary's canopies that are semi-deploying, semi-deployed, deploying or deployed). The sampler gives such a part (a) no body lift and (b) its larger axial cube face as drag straight against the air at its part position, no side-face force and torque; the air at the part includes the point's own turning speed.
Before (plan 329) / after, same drops (`ChuteWobble329Tests`): broadside peaks of 7.8 to 9.3 rad/s ringing 3 to 9 s become 0.45 (pod on its side), 0.26 (60 m/s across) and 1.84 (45 degrees, 80 m/s across, 150 m/s down; under 0.5 after 0.6 s); aligned 25 degrees 1.85 to 0.74, 10 degrees 0.59 to 0.29. The tests now assert the broadside peaks (at most 3.5 rad/s) and settling (under 0.5 rad/s within 6 s).

## 5. Camera collision

`CameraClearance` (`sim/Presentation`, shared) and `godot/Scripts/CameraCollision.cs`: the line of sight from the target to the camera is cast against the space centre's collision world (the building BVH) and the elevation sampler (48 samples at most); a blocker pulls the camera in to 0.5 m in front of it (never nearer than 1.5 m); the end point is lifted to 1 m above the terrain (the sea counts as ground). Applied in flight and in the hub by `OrbitCamera.Constrain`.
Harness `camera` (hub): pitch -25 degrees puts the orbit under the ground; the camera ends at 1.00 m above the terrain (moved 625 m), screenshot `camera-hub-low.png`; the plan 279 checks (bearing 225.0, flag centred, right-drag deltas) still pass. Unit tests in `CameraClearance333Tests`.

## Verification

See the task doc for the test list. Not done: Unity (frozen); a harness splashdown screenshot (the water head has no visual change); other-body oceans (home body only).
