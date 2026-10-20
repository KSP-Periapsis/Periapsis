# 39 - Robotic parts: servos, rotors, the controller and how a servo is posed

**Status:** config census `[C]` (plan 432, robotics step 1); joint geometry `[C]` for the pivots and boxes read from the models, `[P]` for the axis of the three node-derived hinges and the piston's direction (each falsified against the part's own drag cubes and nodes, section 4), `[H]` for every saved field name and for what a setting does at run time (the install holds no craft or save with a robotic part).

**Provenance.** Every figure below was read from the install's bytes: the part configs under `SquadExpansion/Serenity/Parts/Robotics` and `Parts/Propellers`, and the `.mu` models they name (object tree, mesh boxes). No decompiled source was read or is needed. Run the numbers with `dotnet test --filter Robotics432` (`tests/Periapsis.Data.Tests/Robotics432Tests.cs`, `tests/Periapsis.Sim.Tests/ServoInstall432Tests.cs`) and `PERIAPSIS_KSP_INSTALL` set.

## 1. The census `[C]`

| Item | Count | Of |
|---|---|---|
| parts with a servo or rotor module | 21 | 22 parts of category `Robotics` (the other one is the controller) |
| `ModuleRoboticServoHinge` | 5 | `hinge_01`, `hinge_01_s`, `hinge_03`, `hinge_03_s`, `hinge_04` |
| `ModuleRoboticServoPiston` | 4 | `piston_01` to `piston_04` |
| `ModuleRoboticRotationServo` | 4 | `rotoServo_00`, `_02`, `_03`, `_04` |
| `ModuleRoboticServoRotor` | 8 | 6 rotors (`rotor_01`, `_02`, `_03` and their `s` twins) and 2 rotor engines (`RotorEngine_02`, `_03`) |
| posable by plan 432 (hinge, piston, rotation servo) | 13 | the roadmap said 12; the five hinges are `hinge_01`, `hinge_01_s`, `hinge_03`, `hinge_03_s`, `hinge_04` |
| `ModuleRoboticController` | 1 | `controller1000`, 0.1 EC/s, part-level `mapActionsToSymmetryParts = false` |
| `breakingForce` and `breakingTorque` | 200 and 200 | 21 of 21 |
| `ModuleResourceAutoShiftState` | 19 | 21: shut-off 0 %, start-up 5 % on all 19; **the two rotor engines have none** (fuel and air, not charge) |
| `ModuleDynamicNodes` | 8 | every rotor and rotor engine: Double, Triple, Quad, Hex, Octo (counts 2, 3, 4, 6, 8; placement symmetry 1, 2, 3, 5, 7), `autostrut = true` |
| rotor engines with an intake and a robotic-mode alternator | 2 | `RotorEngine_02` (0.4 EC/s), `RotorEngine_03` (0.48 EC/s) |
| blade parts with `displaceVelocity = True` | 9 | 9 (`velocityOffset = -4.8, 0, 0` on `smallPropeller` only) |
| keys the reader does not know | 0 | every module node of the 22 parts, after the fixes below |

Findings the roadmap census missed, each found by the reader's "list the keys it does not know" rule:

- `modelInitialAngle = 90` on `hinge_03`, `hinge_03_s`, `hinge_04`: the model is drawn at 90 degrees (the config's `targetAngle` is 90 too). The other hinges and all pistons and rotation servos are drawn at 0.
- `servoCoMOffset` (hinge_03, hinge_03_s, hinge_04: `-0.937497, -0.1, 0` and the like): where the moving link's own mass sits. Read and kept; whether a part's mass moves with its link is `[H]` (section 6).
- `useMultipleDragCubes = true` in the hinge module of those three: the part flies the drag cube of its position (plan 396).
- `slaveTransformNames = Sleave0, Sleave1` (`piston_03`, `piston_04`): the telescoping sleeves.
- `servoSrfMeshNames` names 41 objects; all are objects of their models except `COL1` on the four rotation servos (their model holds `COL2` only, under the fixed base).
- `RotorEngine_02` has a stray line `==` inside its first `RESOURCE` node (a typo in the file; the config reader keeps it as a pair with an empty key, and the robotic reader ignores it).
- Config keys are spelt `...Mutliplier` (`driveSpringMutliplier`, `driveDampingMutliplier`, `positionSpringMutliplier`, `positionDampingMutliplier`) in the data; they are byte-matched literals.

## 2. What a field means

| Field | Unit | State |
|---|---|---|
| `hardMinMaxLimits`, `softMinMaxAngles` / `softMinMaxExtension`, `targetAngle` / `targetExtension` | degrees; metres for a piston | `[C]` values; the target is where the part launches (`[C]` for the three hinges: it equals `modelInitialAngle`) |
| `traverseVelocityLimits` | deg/s, m/s; rpm for a rotor | `[C]` values; "the player sets a speed between them" `[P]` |
| `maxMotorOutput`, `motorizedMassPerKN` | kN or kN m | `[H]` unit and whether the mass term adds to `mass` (the table over the 21 parts shows it is a different share of each part's mass, so no rule can be assumed) |
| `RESOURCE ElectricCharge`, `baseResourceConsumptionRate`, `referenceConsumptionVelocity`, `efficiency` | EC/s | `[C]` values; rate while moving = (speed / reference speed x rate / efficiency) + base rate, zero while held `[H]` |
| `ModuleResourceAutoShiftState` | percent of the pool | `[P]` a servo stops when the pool reaches the shut-off level (0 %) and starts again at the start-up level (5 %) |
| `mainAxis` | part axis | `[C]` text; read as an axis of the part's own frame (it does not agree with the `TopJoint` object's rotated frame on the pistons) `[P]`; absent on `hinge_03*` and `hinge_04` |
| `servoAttachNodes`, `servoSrfMeshNames` | node names, object names | `[C]` text; they name the moving side: a stack part mated at one of those nodes, or a surface part nearer the moving meshes than the fixed ones, is carried `[P]` |

## 3. The saved form `[H]`

The install's 220 crafts hold no robotic part, so the field names a servo module saves are not in its bytes. Plan 432 writes, inside a `MODULE` named like the part config's module, only values that differ from the config:

`targetAngle` / `targetExtension` / `targetRpm`, `traverseVelocity`, `softMinMaxAngles` / `softMinMaxExtension` (`min, max`), `servoIsLocked`, `servoMotorIsEngaged`, `servoIsInverted`, `driveSpringMutliplier` / `positionSpringMutliplier`, `driveDampingMutliplier` / `positionDampingMutliplier`, `incrementStep`, `torqueLimit`. The config's own names are used where the config has the key (the likeliest guess); the rest are ours. All are in one table (`sim/Robotics/RoboticSettings.cs`, `RoboticFieldNames`). Anything else in a saved module, and its child nodes other than `ACTIONS`, is kept as config text and written back as read. A flight save keeps the whole state in a Periapsis-only node `PERIAPSIS_ROBOTICS { version = 1 ... }`.

The craft's part poses are those of the servos at their effective targets (the editor poses the parts a servo carries when its target changes); that choice is `[H]` too.

## 4. How a servo is posed `[P]`

Each servo has a **pivot** (the world position of its servo transform, `TopJoint`, in the part's frame: the origin on every hinge and piston, the stack axis on the rotation servos and rotors), an **axis**, and boxes of the meshes under its servo transform (the moving side) and under its base transform (the fixed side). The model is drawn at `modelInitialAngle` (else 0); at coordinate `q` the moving side is turned by `q - authored` about the axis through the pivot (right-handed), or slid along the axis by `q - authored` metres.

- **Hinges with `mainAxis` (`hinge_01`, `hinge_01_s`):** the axis is the config's (X); the sign of a positive angle is `[H]`.
- **`hinge_03`, `hinge_03_s`, `hinge_04` (no `mainAxis`):** the axis is the normal of the two stack nodes' directions (bottom `+X`, top `-Y`: `-Z`). Falsification `[P]`: turning the top node's direction by `0 - 90` degrees about that axis equals the bottom node's direction (the straight pose, whose drag cube `0` is a 3.75 m bar), and by `180 - 90` equals its opposite (folded, cube `100`, 2.03 m); the turned node lands on the base node's x. 3 of 3.
- **Pistons:** the axis is `+Y`; the drag cube's Y extent grows from cube `0` to cube `100` by exactly the hard travel (`piston_01`: 1.6 m; checked on `piston_01`, `piston_02`), so +Y is the extension.
- **Rotation servos and rotors:** the stack axis `Y`, sign `[H]`; rotors are not posed in flight (their spin is robotics step 6).

The parts a servo carries are found on the attach graph (parent, attach links, rigid struts) with the servo taken out: a stack neighbour is on the moving side when the servo node it is mated at is one of `servoAttachNodes` (positions compared as they stand now, moving nodes carried by the joint), otherwise by distance to the moving or fixed meshes; the component of the remaining graph that hangs on each side is what moves or stays. A component reached from both sides (a strut across the joint, or two servos each carrying the other) is a loop: the joint is held and the editor says so. Surface-attached parts to a rotor's or rotation servo's moving mesh (`Rotor`) are carried.

## 5. Behaviour, from owner observation (none yet)

Everything the config cannot say is a named constant in `sim/Robotics/ServoMotion.cs`, to be swapped by an observation (roadmap section 7): the default speed (half the largest), the increment step (one twelfth of the soft travel), "invert" as the mirror of the target inside the soft travel, "a held servo draws nothing", the pose tolerance (1e-4 rad, 1e-5 m), a craft with no charge storage is not judged for power.

## 5b. Joint dynamics `[H]` (plan 449, robotics step 5)

With `DemoFreePlaySession.ArticulatedServos` (on in a game with the install's servo models, off in a fixture that injects its own geometry) a hinge, piston or rotation servo in a physics step is one joint in reduced coordinates: the vessel stays one body, each joint adds a coordinate and a rate. Everything the install states is read at run time (`maxMotorOutput`, the spring and damper multipliers, `breakingForce`, `breakingTorque`, `jointBreakForceFactor`, `jointBreakTorqueFactor`, the traverse speeds, the hard limits); what a number *means* is `[H]` and lives in `sim/Robotics/JointDynamics.cs` (`JointConstants`), one place for an owner observation (roadmap section 7, items 2 and 6) to change.

| Rule | Value | Label |
|---|---|---|
| `maxMotorOutput` unit | kN (piston) or kN m (hinge, rotation servo): times 1000 | `[H]` |
| Drive spring | multiplier x 1e5 N m/rad (N/m); the install's 100 gives 1e7 (175 kN m per degree) | `[H]` |
| Drive damper | multiplier x 2e4 N m s/rad (N s/m); the install's 20 gives 4e5, critical for a 4000 kg m^2 link | `[H]` |
| Fixture multipliers | 100 and 20 when a config gives none | `[H]` (the install's hinges and pistons give exactly these) |
| `breakingForce`, `breakingTorque` | kN and kN m: times 1000, times the joint factor (50, read from `Physics.cfg`) | `[H]` unit; `[C]` values |
| Which factor | the joint factors for every servo, locked or not (the rigid factors are named for rigid joints) | `[H]` |
| Load warning, overload release | from 70 % of the limit a joint is reported; an overload is released under 90 % | `[H]` |

**The joint equation.** The command follows the target at the set speed (the law of step 4); the joint follows the command through the drive: `J q'' = k (command - q) - c q' + load`, the drive force limited to the motor's output (the player's torque limit times `maxMotorOutput`), advanced by its exact solution (under-, critically and over-damped; stable at any stiffness and step, no sub-steps; the motor limit is two phases per step, exact up to the instant it saturates, then constant force) and a rate clamp at the hardest traverse speed. A hard limit is an inelastic stop (position clamped, rate zero, the impulse `J q'` goes to the base). A joint under a load sags by load over spring (a 2 t link 1.5 m out under 1 g on a 175 kN m per degree drive: 0.17 degrees; the pad harness reads 0.17 degrees on `hinge_03`); a motor below the load stalls and the joint drifts at `(load - output) / J`.

**Loads.** The link below a servo (the parts `ServoRig` says it carries) is point masses at their mass points about the pivot (the convention of the vessel's own inertia, plan 020: no part's own spin inertia). The vessel's specific force (the ground's push while it stands, else the last step's thrust and aerodynamic acceleration; gravity needs no term: it accelerates link and base alike) loads the link with `-M f` at its centre of mass; the joint carries `M (f + q'' a x d + q'^2 a x (a x d))` as force and `M d x f + q'' T a + q'^2 (S a) x a` as torque about the pivot (`d` the centre of mass from the pivot, `S` the second moment, `T` the inertia tensor). The ratio is the larger of force over `breakingForce` times the factor and torque over `breakingTorque` times the factor. The aerodynamic and thrust loads are the whole-vessel specific force acting through the link's mass; a link's own engines and wings are not yet loaded at their own points `[H]`.

**Reaction on the base.** With a free base (not landed, not on the pad or clamped) the vessel's angular momentum `I w + sum B_j q'_j` is conserved by the swing: `B_j` is the link's angular momentum about the vessel's centre of mass per unit rate (closed form from the link's mass, centre of mass and second moment, checked against brute-force sums), `I` the vessel's scalar inertia (plan 020), and the new angular velocity solves `I' w' + H' = dq(w')^-1 (I w + H)` through the attitude integrator's own rotation (fixed point, six iterations): the inertial angular momentum is conserved to rounding (a tumbling craft with a swinging hinge, 600 steps: 1e-9 relative; without the rotation term the same test drifts 68 %). The joint's effective inertia against a free base is the reduced `J - |B|^2 / I`. A landed vessel's base is held: the joint carries the weight, nothing turns the craft. The tensor is not carried: a swinging link changes the inertia isotropically in this model (the scalar error is the plan 020 one, and the same for a craft with no servo).

**Overload.** A load over the limit latches the joint (`ServoState.Overloaded`): it holds where it is, posts one warning to the message log ("<part> overloaded"), counts once (`JointOverloadCount`), and is released when the load falls under 90 % of the limit (the same condition then raises it again). `LastJointLoadEvents` lists every joint over 70 % in the last step (`JointLoadEvent(partId, force, torque, ratio)`). No separation: that is the parts-breaking backlog stub (`plans/backlog/parts-breaking.md`), which reads the event.

**Wobble.** Flexibility is the drive spring: a servo's spring and damper set its natural frequency `sqrt(k / J)` and damping ratio `c / (2 sqrt(k J))`, so a long arm on a soft drive rings and settles at those. The closed form is stable at any stiffness; a joint whose frequency is above the physics rate's Nyquist (the energy test runs `omega0` 447 rad/s at a 50 Hz step) is sampled, not integrated, so its oscillation cannot be seen at that rate (the sampled state only ever loses energy). Wobble above about a third of the physics rate is therefore filtered out, never aliased into growth. A chain of joints reads each other's state of the last step (one step of lag, no iteration); three hinges swinging together stay bounded.

**Held joints.** A locked servo, a motor that is off, a cut power supply (the auto-shift latch) and an overloaded joint hold the coordinate like a brake `[H]` (zero rate, the load still reported); a loop-locked joint likewise.

**Rails.** In rails warp the joints settle kinematically at the set speed (step 4's law); the rate and the command are cleared, no load is reported.

**Saved.** `PERIAPSIS_ROBOTICS` gains `rate`, `command` (the drive's command) and `overloaded` per servo (absent in an older save: at rest, the command restarts from the coordinate).

## 6. Not done, on purpose

- The moving link's own mass does not move with it (`servoCoMOffset` unused) and a servo's mass is its config `mass`. Step 5 does not run a link's own engines or wings through its joint (see 5b), and the relative velocity of a moving link is not yet in the aerodynamic flow rule.
- Ring nodes (`N2_1` and the like) are not attach points in the editor and the node-set switch is not offered; a blade is surface-mounted on the rotor's mesh.
- The bars of the `hinge_03*`/`hinge_04` linkage (a look-at constraint in the original) stay with their plates.
- Mirror placement does not invert a mirrored servo's angle: the editor's mirror twin is a rotation of the part, and what the original does is unknown.
