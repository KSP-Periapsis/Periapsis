# Robotics step 4: kinematic servo motion

**Status:** DONE (plan 432, 2026-10-20; the pose function, the rig and the step are in `sim/Robotics` and `DemoFreePlaySession.Servos.cs`; colliders follow because the collision shapes read the part list; check 5 counts 13 servo types; the moving link's own mass does not move, `servoCoMOffset` is read and unused). Roadmap: [`README.md`](README.md). The first physics step: a servo moves, the vessel stays one rigid body. Delivers model (b) of the roadmap.

## Goal

A hinge, piston or rotation servo, locked or slow, moves to its target at its speed limit (`traverseVelocityLimits`); the parts on its moving side move with it in the picture, in the vessel's mass, centre of mass and inertia, in its colliders and in its drag, at every physics step and on rails; EC is used while it moves. Nothing is simulated through the joint: no reaction, no sag (step 5).

## What changes in the sim (and the reader census that starts it)

**Block 0, census of readers.** Every place that reads a part's pose from `WorldVessel.AssemblyParts` / `CraftAssemblyPart.LocalPose`: `CraftAssembly.CentreOfMass`, `MomentOfInertia`, `World.RebaseParts`, the aero sampler and drag occlusion (`VesselAeroSampler`, `DragOcclusion`), part collision (`VesselPartCollision`, `VesselCollisionShape`, `OrientedBoxCollision`), engines and RCS thrust directions, wheel and leg ground probes, docking ports, the presentation snapshot, the camera's focus part, EVA ladders. Each gets listed with how it reads (once at launch, every step, cached by part-list lineage). The plan's file list is that census; the plan opens by writing it.

**Joint coordinate.** One scalar per servo (angle in radians, extension in metres) in a `ServoStates` record on the vessel (step 2's record). Update law, per step: the coordinate moves toward the target clamped to the soft limits by at most `rate * dt`, where `rate` is the part-window traverse speed clamped to `traverseVelocityLimits`; a locked servo does not move; a servo with an empty EC pool (auto-shift rule: shut off at 0 %, restart at 5 %, `ModuleResourceAutoShiftState` values) does not move. Closed form, exact at the limit: no overshoot, no oscillation, no sub-steps. `[H]` that the original ramps rather than steps the rate; owner observation 5 of the roadmap measures it.

**Pose.** A part below a servo's moving side is posed as `base pose * joint transform(coordinate) * local pose`: the joint transform is a rotation about `mainAxis` at the joint origin (`BottomJoint` to `TopJoint` offsets from the model's transforms, read in step 1 from the model data for each of the 12 servos) or a translation along it. A tree of servos composes. `ServoPose` is one pure function, used by the editor preview, the sim and the head.

**Mass properties.** `CentreOfMass` and the inertia of a vessel with moving links are recomputed from the posed parts: cached per vessel and invalidated when any coordinate changes by more than a pose tolerance (below 1e-4 rad or 1e-5 m, `[H]` named constant); between changes the cache is the old fast path. The CoM moving relative to the root changes the pivot (the presentation root must move, not children: a past bug class, see the plan 297 and vessel-pivot notes), so the vessel's frame stays at the CoM and the part poses shift instead. Hysteresis keeps a held servo from re-posing.

**Drag.** Plan 396's `ServoDragCubes.ForFraction` is fed the live coordinate fraction of `hardMinMaxLimits` (the hinge's `50` is the right-angle fold, the piston's `0|50|100` grows linearly): the cube becomes a per-step blend and joins the per-step cube overrides in `VesselAeroSampler.ResolveCube`. A moving link's own drag occlusion (the shadowed areas of parts behind it) is the plan 111 occlusion over the posed parts, recomputed with the pose cache. Blades and other aero surfaces below a servo get their pose in the lift model's frame (step 6).

**Colliders.** The vessel's collision shape follows the posed parts: rebuilt on pose change, not every step; a moving link that would pass through the rest of the craft is not stopped (kinematic rule) but the editor preview reports it.

**Rails.** On rails a servo goes to its rate-limited position at the rails entry time and to its target if the elapsed time suffices; poses are rebuilt once at rails exit. Time warp with physics (low warp) moves by `dt * warp`.

**Interaction with staging, docking, split.** A decoupler below a servo removes the link with its subtree and its coordinate record goes with the part (plan 336 and step 2). Docking ports on a moving link follow the pose (the docking alignment uses the posed port transform).

**Struts and loops (plan 336).** A strut across a servo's joint locks that joint (rule in the editor, step 3); the sim reads the lock as the editor wrote it and enforces it by the same flag.

**EC.** While moving: the part's consumption `baseResourceConsumptionRate` scaled by speed over `referenceConsumptionVelocity` and the module's `efficiency`, times the `RESOURCE` rate, into the existing electrical step (`25`); held: zero or the base rate `[H]` (observation 4). Constant draws appear in the part window like plan 394's.

## Checks

1. Stock crafts: identical output to every digit (Kerbal X launch and ascent as in plans 391 and 401); no servo, no new work per step.
2. Traverse: from 0 to 90 degrees at 30 deg/s takes 3.0 s to 1e-9; clamped at soft limits; a lock holds the coordinate; an empty pool holds it and a refilled pool above 5 % releases.
3. Mass properties: a one-hinge craft at fold 0 and 90 degrees: CoM and inertia equal an independent hand construction of the posed part list (test builds the posed list by brute force) within 1e-9.
4. Drag: `Aeris`-style test craft with a piston at 0, 50, 100 %: the drag cube is the blend of the `0|50|100` cubes (all 7 plan 396 parts keep their launch-position cube at the launch value).
5. Presentation: head part nodes follow `ServoPose` for 12 of 12 servo types (harness screenshots at the soft limits).
6. Determinism: the same command history on two runs, with and without a save/resume midway, gives bit-equal poses.
7. Performance: see step 8; a craft with 20 servos idle adds no per-step cost beyond the coordinate check.

## Risks

- The CoM-as-pivot rule: re-posing parts under a moving CoM shifts every attachment frame; mitigated by a single `PartPose` accessor and the pose cache.
- Inertia from a rotating link recomputes the vessel's inertia scalar the attitude code uses (plan 020 / 355 notes a scalar inertia; a tensor is a larger change: the plan decides whether to update the scalar only, with the error recorded).
- A moving link through terrain or the ground: kinematic rule has no contact; the ground probe uses the posed collider and so a leg-mounted hinge can lift a wheel, accepted.
