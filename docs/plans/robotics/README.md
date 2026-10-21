# Robotics roadmap: servos, rotors, propellers and the KAL controller

**Status:** steps 1 to 4 (the kinematic milestone) DONE in plan 432 (2026-10-20, [`../432-robotics-01-04.md`](../432-robotics-01-04.md), data in [`docs/39`](../../39-robotic-parts.md)); step 5 (articulated dynamics) DONE in plan 449 (2026-10-20, [`../449-robotics-05-articulated-dynamics.md`](../449-robotics-05-articulated-dynamics.md), rules in `docs/39` section 5b); step 6 (rotors, rotor engines, propellers and blades) DONE in plan 458 (2026-10-21, [`../458-robotics-06-rotors-propellers.md`](../458-robotics-06-rotors-propellers.md), rules in `docs/39` section 5c); step 7 (the KAL controller) DONE in plan 459 (2026-10-21, [`../459-robotics-07-kal-controller.md`](../459-robotics-07-kal-controller.md), saved form and rules in `docs/39` section 5d); step 8 (performance, determinism and the verification matrix) DONE in plan 469 (2026-10-21, [`../469-robotics-08-performance-verification.md`](../469-robotics-08-performance-verification.md), the measured matrix in [`08-performance-and-verification.md`](08-performance-and-verification.md)): the roadmap is complete, what it left open is in `../known-bugs.md` and the owner observations of section 7. Godot head only (Unity frozen, ADR-017); shared rules in `sim/` and `data/`.

**Corrections from the census of plan 432** (details in `docs/39`): 13 posable servos, not 12 (5 hinges, 4 pistons, 4 rotation servos); the two rotor engines have no `ModuleResourceAutoShiftState` (19 of 21 do); the hinge models are drawn at `modelInitialAngle` (90 on `hinge_03`, `hinge_03_s`, `hinge_04`) and `servoCoMOffset`, `useMultipleDragCubes` and a piston's `slaveTransformNames` are keys of the modules; `hinge_03*`/`hinge_04` give no `mainAxis` (the axis follows from their nodes); four rotation servos name a `COL1` their model lacks. Steps 5 and 6 should read `servoCoMOffset` for the link's own mass.
**Clean-room:** every number marked `[C]` or `[P]` is read from the install's part configs (Serenity expansion, `Parts/Robotics`, `Parts/Propellers`) and `Physics.cfg`. Where the files do not say how a module behaves, the behaviour is marked `[H]` and listed as an owner observation to collect (section 7). No decompiled source is used or needed.

## 1. Goal

Build a craft with hinges, pistons, rotation servos, rotors, rotor engines and blades; move the joints from the part window, from action groups and from a programmable controller; fly it: a rotor plane that lifts, a helicopter that turns, an arm that swings with its mass and drag, a joint that overloads. Today the parts exist in the catalogue and place like any part; nothing moves (plan 396 only picks a launch-position drag cube).

## 2. What the install holds (census: 21 servo, rotor and rotor-engine parts, 1 controller, 9 blades)

| Family | Parts | Module | Key fields (values `[C]`; meaning `[P]` or `[H]` as marked) |
|---|---|---|---|
| Hinge | `hinge_01`, `hinge_01_s`, `hinge_03`, `hinge_03_s`, `hinge_04` (5) | `ModuleRoboticServoHinge` | `servoTransformName = TopJoint`, `baseTransformName = BottomJoint`, `servoAttachNodes`, `servoSrfMeshNames`, `traverseVelocityLimits = 1, 180` (deg/s min, max `[P]`), `hardMinMaxLimits` (-90..90 on the two `hinge_01*`, 0..180 on the three others), `softMinMaxAngles`, `targetAngle`, `maxMotorOutput` 50..1200, `driveSpringMutliplier = 100`, `driveDampingMutliplier = 20` (spelled so in the data), `connectedMassScale = 1`, `mainAxis = X` on `hinge_01*` |
| Piston | `piston_01..04` (4) | `ModuleRoboticServoPiston` | `traverseVelocityLimits` 0.01..10 m/s, `hardMinMaxLimits` 0..0.8, 1.6, 2.4, 4.8 m, `softMinMaxExtension`, `servoMass = 0.25`, `positionSpringMutliplier = 100`, `positionDampingMutliplier = 20`, `mainAxis = Y`, `maxMotorOutput` 100..800 |
| Rotation servo | `rotoServo_00/02/03/04` (4) | `ModuleRoboticRotationServo` | like the hinge: `hardMinMaxLimits = -177, 177`, `traverseVelocityLimits = 1, 180`, `maxMotorOutput` 50..1000, `mainAxis = Y`, a ring of `servoAttachNodes` (`top`, `N1..N4`) |
| Rotor | `rotor_01/02/03` and their `_s` twins (6) | `ModuleRoboticServoRotor` | `rpmLimit = 460`, `traverseVelocityLimits = 0, 460`, `maxMotorOutput` 20, 70, 400, `brakeTorque` 60, 210, 1200, `rotorSpoolTime = 150`, `rotationMatch = 0.009`, `angularPositionSpring = 1e-10`, `angularPositionDamper = 1000`, `rotorTorqueCurve = 1` on the `_s` twins (a flag, not a curve `[H]`), up to 24 ring `servoAttachNodes`; a `ModuleDynamicNodes` node set (Double, Triple, Quad, Hex, Octo: prefixes `N2_` to `N8_`, `autostrut = true`) |
| Rotor engine | `RotorEngine_02`, `RotorEngine_03` (2) | the rotor module plus `ModuleResourceIntake` (`IntakeAir`, area 0.005, `machCurve`) plus `ModuleAlternator` (`roboticRotorMode = true`, 0.4 EC/s) | `maxMotorOutput` 150 / 550, `efficiency = 0.4`, `RESOURCE LiquidFuel 0.01` (stage-stack balance), `RESOURCE IntakeAir 0.5`; no `ModuleEngines` (docs/18) |
| Controller | `controller1000` (KAL-1000) | `ModuleRoboticController` | `RESOURCE ElectricCharge 0.1`, `mapActionsToSymmetryParts = false`, 0.01 t, 1000 funds, `TechRequired = advElectrics`. The cfg holds no program: a KAL's timeline is vessel data (step 7). **Corrected by plan 459:** 5 of the 220 crafts hold a KAL, 8 modules with 24 axes (`docs/39` 5d) |
| Blades | `small/medium/large` `FanBlade`, `HeliBlade`, `Propeller` (9) | `ModuleControlSurface` with inline `liftCurve`, `liftMachCurve`, `dragCurve`, `dragMachCurve` (`liftingSurfaceCurve = Custom`, plan 215 parses them) | `deflectionLiftCoeff` 0.00625..1.6, `ctrlSurfaceRange` 60 (fan, propeller) or 15 (heli), `actuatorSpeed`, `displaceVelocity = true`, `velocityOffset = -4.8, 0, 0` on `smallPropeller`, pitch/yaw/roll all ignored |

Common to the servo and rotor parts: `breakingForce = 200` and `breakingTorque = 200` (all 21 files read in this census), `ModuleResourceAutoShiftState` on EC (`resourceShutOffPercent = 0`, `resourceStartUpPercent = 5`: a servo stops with an empty pool and restarts at 5 %), `ModuleCargoPart`, `ModulePartVariants` (colour; the piston's stripes object). `Physics.cfg`: `jointBreakForceFactor = 50`, `jointBreakTorqueFactor = 50`, `rigidJointBreakForceFactor = 1`, `rigidJointBreakTorqueFactor = 1`, `showRigidJointTweakable = Editor`.

**No stock craft in the install uses a hinge, piston or rotation servo (0 of 220 `.craft`)**, so the saved form of a servo's settings is not in the install's bytes; step 2 takes it from owner observation and marks it `[H]`. **Corrected by plan 458:** 6 of the 220 crafts use rotors, rotor engines and blades (18 rotors, 76 blades; `docs/39` section 5c), and the 9 blades all carry a `velocityOffset` (2.0 to 5.8 m), not `smallPropeller` alone.

## 3. The central decision: one rigid body today

The sim treats a vessel as one rigid body: `WorldVessel.AssemblyParts` carries fixed per-part poses, `MomentOfInertia` and `AttitudeState` give the vessel's inertia and one angular velocity, aero sums per-part forces about the CoM (plans 020, 297, 355), and a split makes a new vessel. Moving joints need either of:

**(a) Articulated multi-body dynamics inside a vessel.** Each link is a body with its own state; joints carry limits, motors, damping, locks; forces pass through joints.
- For: the right physics (reaction torque on the base when an arm swings, gyroscopic rotors, a joint that sags under load, wobble, breaking).
- Against: a general constraint solver (maximal coordinates) is a second physics engine. Stiff drives (`driveSpring` 100 times the multipliers) need sub-stepping; determinism across platforms needs a fixed solver order; every consumer of "the vessel's pose" (collision, drag occlusion, camera, docking, staging, wheels, legs, the plan 401 caches) assumes one frame. Large cost for a feature most players use as a hinge that opens once or a static arm.

**(b) Kinematic posing with rigid sub-bodies.** The vessel stays one body; a servo's moving link is posed by a joint coordinate that follows its command at the speed limit; mass, CoM, inertia, drag, colliders and attachment poses are recomputed from the posed parts.
- For: every downstream contract is kept; determinism is a pure function of joint state and time; cheap; ships visible, useful things early (opening arms, gear-like linkages, cranes, posed craft).
- Against: no reaction torque, no sag, no wobble, no breaking from load; a fast rotor cannot be posed (aliasing, and its angular momentum matters).

### Recommendation: (b) first, extended to a reduced-coordinate model, never maximal-coordinate (a)

1. **Steps 4 and 5 ship (b)** as the model of record: posed parts, recomputed mass properties, live drag cubes (plan 396's `0|50|100` blend driven by the joint coordinate), colliders following.
2. **Step 5 extends it to a variable-geometry single body with internal torques** (reduced coordinates): the vessel stays one frame; each joint adds one scalar coordinate (angle or extension) and its rate to the state; the equations are the vessel's rigid-body equations plus one equation per joint (motor force, drive spring and damper, limits, load). Reaction on the base, momentum exchange with a swinging link and joint loads (for breaking) come out at O(joints) cost, deterministically, and the coordinate is what the posing already uses. Tree-shaped crafts only; a loop (two servos in a ring, a strut across a joint) locks the joint with an editor warning.
3. **Step 6 gives a rotor a real spin state** (spool, brake, RPM) with blade forces averaged over azimuth each step instead of posed per blade, plus gyroscopic momentum.
4. **Rejected for now:** a free maximal-coordinate rigid-body engine. Revisit only if the owner wants physical wobble of long chains, loops or collisions between a moving link and its own craft.

## 4. Roadmap

| Step | Doc | Delivers | Depends on |
|---|---|---|---|
| 1 | [`01-data-reader.md`](01-data-reader.md) | `data/Robotics`: readers for the six modules, node sets, auto-shift, KAL cfg; census with denominators | plan 396's reader for the hinge and piston labels |
| 2 | [`02-save-format.md`](02-save-format.md) | Per-module cfg fields in `.craft` and `.sfs`, round trip, the KAL program node | step 1; owner sample of a saved servo |
| 3 | [`03-editor.md`](03-editor.md) | Place, preview range of motion, part-window settings (target, speed, lock, motor, damping, invert), node-set choice | steps 1 and 2; plans 380 (row pattern), 375 (assigning servo actions) |
| 4 | [`04-kinematic-servos.md`](04-kinematic-servos.md) | Locked and slow servos move: pose, mass properties, colliders, per-position drag cubes, EC use | step 3; plans 015, 020, 396 |
| 5 | [`05-articulated-dynamics.md`](05-articulated-dynamics.md) | **DONE (plan 449).** Reduced-coordinate dynamics: reaction, motor limits, damping, joint loads, wobble, overload event (breaking: backlog [`parts-breaking`](../backlog/parts-breaking.md)) | step 4 |
| 6 | [`06-rotors-propellers.md`](06-rotors-propellers.md) | **DONE (plan 458).** Rotor spool, brake, RPM; blade aero through the lift model (azimuth-averaged, the link's velocity in the flow rule); torque and gyroscopic reaction; EC and fuel; rotor engines | steps 4 and 5; plans 168, 215, 355 |
| 7 | [`07-kal-controller.md`](07-kal-controller.md) | **DONE (plan 459).** KAL timelines of key frames (Hermite curves in the original's saved form), playback modes, the 12 action ids, the KAL window and the part window's rows | steps 2 to 4; plan 375 |
| 8 | [`08-performance-and-verification.md`](08-performance-and-verification.md) | **DONE (plan 469).** Budgets measured (idle servos, a moving servo, rotor blade aero), a joint that creeps under load no longer re-poses the craft, the cross-step test matrix filled in with results | all |

Steps 1 to 4 are a complete, shippable kinematic milestone. Step 6 needs the spin coordinate of step 5, so 5 precedes 6. Steps 3 and 7 can overlap step 5 once 4 lands.

## 5. Cross-cutting dependencies

- **Action groups (plan 375, done).** A servo's actions (move to target, toggle lock, toggle motor, increment, decrement, reverse) become assignable actions keyed by module ordinal, module name and action name; the names are `[H]` until a sample exists (step 2). A KAL's play and stop are actions too.
- **Variants (plan 380, done).** Servos carry `ModulePartVariants` (colour, the piston's stripes); the variant row exists. The blades' clockwise and counter-clockwise variants (`blade` / `bladeFlipped` objects, `EXTRA_INFO reverseDeployDirection`) set the blade's turn direction (step 6).
- **Multipart vessels and attitude (plans 015, 020).** Part poses are fixed at launch today; step 4 makes the pose of every part below a servo time-varying, so `World.RebaseParts`, split and merge, `CraftAssembly.CentreOfMass` and `MomentOfInertia` read it per step.
- **Struts (plan 336).** A strut is "satisfied already" in a rigid body. Across a servo it must lock that joint: step 4 disables motion for a strut bridging a servo's two sides and warns in the editor. The only place struts change.
- **Plan 396 drag cubes.** `ServoDragCubes.ForFraction` already blends by fraction; step 4 feeds it the live coordinate instead of the launch value.
- **Parts breaking (backlog stub [`parts-breaking`](../backlog/parts-breaking.md), opened by plan 449).** Without breaking, "structural limits" clamp a servo (it holds) and report overload. Step 5 produces a joint-load value and the overload event; the breaking plan decides what separates.
- **Electric charge (plans 394, `25` section 10).** Servos and rotors consume EC with the auto-shift rule; rotor-engine alternators produce it.

## 6. Save format (summary; detail in step 2)

A servo's `MODULE` keeps the player-set values under field names that are `[H]` until sampled (the cfg has no tweakable list). The controller keeps its program as child nodes of its module. Step 2 makes "keep unknown module fields" explicit so a craft round-trips whatever the loader does not yet understand.

## 7. Owner observations needed (clean-room gaps, all `[H]` until supplied)

1. A saved `.craft` and `.sfs` fragment with a hinge, piston, rotation servo, rotor and a KAL with a two-step program, plus the part-window values written down: gives the module field names and the KAL node layout. (plan 458: the rotor's module field names are now known from the install's own 6 rotor crafts, `docs/39` 5c; the hinge's, piston's and rotation servo's are still wanted. Plan 459: **the KAL's module layout is known too**, from the 8 KAL modules in 5 of the install's crafts, `docs/39` 5d: the sequence fields, the `CONTROLLEDAXES` and their curve keys are `[C]`; still wanted: how a key frame on an action (a switch) is saved, what the window looks like and how the play head behaves at the ends, in the shipped game.)
2. The part window of each servo type: tweakable labels, ranges, units (is `maxMotorOutput` a force or torque, in kN or kN.m?), the lock, motor, invert and engage toggles.
3. The real mass of a hinge in the editor (does `motorizedMassPerKN` add to the cfg mass?).
4. EC use of a moving servo and of a held one; a rotor's EC at full RPM and during spool-up.
5. A rotor spin-up: time to full RPM (`rotorSpoolTime`), torque on the body at brake release, thrust of a `smallPropeller` ring at 300 rpm, 100 m/s, sea level, with its stated pitch.
6. A servo's sag under a held load and the first load that breaks a joint (`breakingForce = 200` against the factors above).
7. Blade pitch control: which input moves `ctrlSurfaceRange` (the rotor, a part-window slider, the pitch axis).
8. (Added by plan 432.) The sign of a positive angle on `hinge_01`, the rotation servos and a rotation about the stack axis, and whether "Target" in the shipped window is the hinge's angle from straight (0 straight, 90 the L, as here) for `hinge_03`; the default traverse speed a fresh part has; what "Invert" does to a target that is not symmetric about zero; the increment step.
9. (Added by plan 432.) Whether a part's mass moves with its link (`servoCoMOffset`: the link's own centre), and whether craft files store the moving parts posed at the servo's current angle (this plan stores them posed at the target).
10. (Added by plan 432.) What the original does for a mirrored servo (the angle inverted, a reflected model) and what a mirror placement of `hinge_03*`/`hinge_04` looks like.

**Left open after plan 432:** ring nodes and the node-set switch of rotors (blades are surface-mounted on the rotor's mesh); mirror inversion; the swept-volume collision highlight of the editor preview; the look-at linkage bars of `hinge_03*`/`hinge_04`; the link's own mass; the KAL program container in the saved module (step 7).

## 8. Risks

| Risk | Mitigation |
|---|---|
| A moving link breaks the "parts have fixed poses" assumption (collision, drag occlusion, camera, staging, docking) | Step 4 adds one `PartPose(partId)` accessor, removes direct `LocalPose` reads, and starts with a census of readers; static crafts compared bit for bit |
| Rotor azimuth aliasing and stiff drives need sub-stepping | Azimuth-averaged blade forces; a closed-form drive (critically damped target following) instead of a stiff spring integrator; no sub-steps |
| Determinism (headless vs head, rails vs physics) | Joint state is a pure function of the command history and time; on rails a servo takes its rate-limited position and a rotor its steady RPM, documented per step |
| Large crafts with many servos (24-node rotor rings of blades) | Cache keyed by joint coordinate; a moving link re-poses its subtree only; budgets in step 8 |
| Behaviours are `[H]` | Section 7; each `[H]` rule is a named constant in one place so an observation swaps it |
| Docking, splitting, decoupling vessels with servos | Servo state is a sparse per-part record carried like the plan 375 dictionaries; a split takes the coordinate with the part |
| Loops and symmetry (servos in a ring, `ModuleMirrorPlacement` on `hinge_03*` and `hinge_04`, autostrut rotor nodes) | Tree-only rule with an editor warning; mirror placement honoured in the editor |
| Landing gear and robotics both "move" parts | Gear stays a deployment animation (plan 340); robotics does not replace it |

## 9. Verification, whole roadmap

Each step's doc lists its own checks. Across steps: a stock craft with no robotic part reads identical to every digit before and after each step (Kerbal X launch 3896.5029 m, as in plans 391 and 401; the ascent figure is 84180.3885 m on `origin/main` since the plans after 401, checked identical by plan 469); install-backed numbers carry denominators; harness runs use a temp saves root, never the owner's saves; `PERIAPSIS_KSP_INSTALL` set in worktrees so install-backed tests actually run.
