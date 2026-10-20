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
| blade parts with `displaceVelocity = True` | 9 | 9; **all 9 carry a `velocityOffset`** (`-2.0`, `-2.5`, `-3.0` on the small, medium and large heli blades, `-4.8` on the three propellers, `-5.8` on the three fans: along X), corrected by plan 458: this line said `smallPropeller` only because plan 432's test read that one part |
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

The install's 220 crafts hold no hinge, piston or rotation servo, so the field names those modules save are not in its bytes (the 6 crafts with rotors are the exception: section 5c lists what their rotor modules save, and a rotor now uses those names). Plan 432 writes, inside a `MODULE` named like the part config's module, only values that differ from the config:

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

## 5c. Rotors, rotor engines and blades `[H]` (plan 458, robotics step 6)

**What the install says.** 8 rotor parts (6 rotors, 2 rotor engines) and the 9 blades (`displaceVelocity = True`); 6 of the install's 220 crafts use them (two with `rotor_02s`, `rotor_01s` twice, four `rotor_03s`, a `rotor_02` with a `RotorEngine_03`, two `RotorEngine_02`: 18 rotors and 76 blades by the rotor rig), and every one of the 6 has the rotor its blades sit on (so no stock craft has blades and no rotor). The earlier line "0 of 220 crafts use a robotic part" holds for the servos, not for the rotors. In those crafts a blade's local Z (its `ModuleControlSurface` normal) is along the rotor's axis, its origin is on the hub (0.1 to 0.3 m out) and the blade's own `CoLOffset` (-0.1 to -1.2 m along its X) is where its lift acts. **Each blade also carries `velocityOffset`** (`-2.0, -2.5, -3.0` on the three heli blades, `-4.8` on the three propellers, `-5.8` on the three fans, along the blade's X: the 0.1 to 5.8 m of the 9 parts); with `displaceVelocity` it reads as the point at which the air the blade meets is evaluated `[H]` (the keys are the install's, the rule is ours): the blade's speed is `omega x` that radius, not `omega x` its lift point. Without it a blade would meet the air at its lift point (a hub 0.1 to 0.3 m out plus the 0.1 to 1.2 m of `CoLOffset`: 3 to 8 times slower, and thrust goes as the square), an order of magnitude less than the sizes of these parts (areas of 6 to 1600) suggest.

| Rule | Value | Label |
|---|---|---|
| `maxMotorOutput` and `brakeTorque` unit | kN m: times 1000 (as the servos') | `[H]` |
| `rotorSpoolTime = 150` | the largest rate the commanded speed may rise at, rpm per second: 460 rpm in 3.07 s | `[H]` (a time of 150 s is not credible) |
| Motor | a speed servo: the speed closes the gap to the target with a first-order lag (0.1 s), at most the spool rate, with the torque that does it plus the blades' drag (feed-forward), clamped to `maxMotorOutput` times the player's torque share | `[H]` |
| `rotationMatch = 0.009` | within this share of the rpm limit of the target the rotor takes it exactly (no creeping) | `[H]` |
| `rotorTorqueCurve = 1` (the `_s` twins) | a flag: the motor torque stays flat to the limit | `[H]` |
| Brake | the lock: dry friction of `brakeTorque` that stops the rotor and never reverses it; a held brake holds it at rest | `[H]` |
| Direction | the rotor spins the other way (the reverse action); the blades push the same way | `[H]` |
| Motor off, no power, brake off | the rotor coasts under the blades' drag; a rotor in a loop (a strut across it) is braked | `[H]` |
| EC | the servos' formula at the rpm (`baseResourceConsumptionRate`, `referenceConsumptionVelocity`, `efficiency`, the `ElectricCharge` row), between half of it at no load and all of it at full torque (load term) | `[H]`; auto-shift as for the servos |
| Rotor engine | no charge row: it burns `LiquidFuel` and `IntakeAir` at their `RESOURCE` rates times its output (torque over `maxMotorOutput`) per second from the vessel's tanks, takes the scarcer one's share of its torque limit (no air: no spin) and runs the alternator at its rate while it spins above 5 % of the limit; on rails it spins down (nothing is burnt there) | `[H]` |
| Blade pitch | the rotor's setting (`bladePitch` in the saved module, -1 to 1 of each blade's `ctrlSurfaceRange`, default 0.5; the player's slider, the pitch up and down actions); the blades follow it with their `actuatorSpeed` as a lag; a positive pitch pushes along the rotor's top (+Y of the part) whichever way a blade faces | `[H]` (the step doc puts the pitch on each blade) |
| The heli blades' steering response (`ignorePitch/Yaw/Roll = False`) | not modelled: a blade on a rotor is pitched by the rotor's setting only | `[H]` |

**The spin and the blades.** Each rotor has a spin `omega` (rad/s, signed, saved), an angle (saved; the head draws the hub and everything on the moving side turned by it) and a blade pitch. The blades of a rotor are the parts with `displaceVelocity` on its moving side (`ServoRig.BuildRotors`: a stack neighbour by the node it is mated at, a surface part or an unmatched one by which side of the pivot it stands on, the rotor model having no fixed meshes to measure against); the rest of the moving side adds its inertia. The inertia is the moving side's about the axis (`LinkMass`) plus the hub `1/2 m (0.25 m)^2` of the part's mass. The air a blade meets is the vessel's velocity relative to the air plus the vessel's turning speed at the blade (plan 355) plus the blade's own speed (`LinkMotion`: the link's angular velocity about the pivot, read at the blade's displaced point), at the pitch the rotor commands; lift and drag come from the module's curves (plans 168, 215) through the same `SampleLiftingSurface` a wing uses. No blade is posed per step: the force is the mean over 8 evenly spaced azimuths of one revolution (4, 8 and 16 agree within 1 % in forward flight), each sample the blade turned rigidly about the axis, applied at the blade's own lift point. The mean over a revolution has no side force for any blade set (the average of one blade is already symmetric); the cyclic ripple of one or two blades is not simulated. A stopped rotor samples its blades where they stand. The blades of a rotor are left out of the ordinary lifting-surface and drag-cube path (and of the control-surface authority); a blade with no rotor is the plain lifting surface it always was.

**The base.** The motor's torque, the brake's and the blades' resisting torque change the rotor's angular momentum `H = I_r omega a` (`a` the axis, an axial vector through the assembly-to-body map); the vessel's `I w + H` is what the external torque makes it (the blades' torque about the centre of mass is the external one, applied by the aero sample): a closed-system rotor gives the base exactly the opposite torque (`-tau_motor`, 1e-9). The rotor's inertia is the moving side's point masses about the axis (the convention of the vessel's own inertia: a blade is its mass at its mass point, 0.1 to 1.5 m out) plus the hub. **The gyroscopic effect is off.** The step doc includes it above 10 % on the stock rotor parts; the measurement `H T / I` (the rotor's angular momentum times the control law's response time over its craft's inertia, at 460 rpm) on the 18 stock rotors of the 6 crafts runs from 0.0000 to 0.0014 (moving inertia 0.1 to 14.3 kg m^2 against craft inertias of 198 to 124,000 kg m^2). The equation is kept and tested (`DemoFreePlaySession.RotorGyroscopic`, `RotorReaction.Apply(..., gyroscopic: true)`: the new angular velocity solves `I w' + H' = dq(w')^-1 (I w + H)`, the servos' method, and the inertial angular momentum is conserved to 1e-9 over 400 steps with the base already turning, **precessing**), for a craft whose rotors are heavier or an owner reading that says the blades weigh more than their mass points. A landed vessel's base is held (as for the servos).

**Thrust, from the data.** The 6 stock crafts at the rpm they saved (`rpmLimit = 460` on every rotor), the default pitch (0.5 of the blades' range), 1 km up, in still air, with the install's own physics config and no owner reading to compare with: the craft with a `rotor_02` and a `RotorEngine_03` 146 kN of 118 kN weight (it lifts), the four-`rotor_03s` craft 163 of 140 kN, the four-`rotor_01s` craft 7.0 of 8.3 kN (0.84), the two-`rotor_02s` craft 13.6 of 33 kN (the propellers' pull), the two-`RotorEngine_02` craft 22 of 82 kN (0.26), the two-`rotor_01s` rover 5.4 of 22.6 kN (0.24). Tip Mach at 460 rpm for the nine blades, at their displaced radius: 0.23 or less. **None of these has an owner observation behind it** (roadmap section 7, item 5): the thrust of a `mediumHeliBlade` ring at 300 rpm, the spool time and the torque on the body at brake release are the three readings to collect.

**Saved `[C]` for the rotor's own fields.** The install's 6 rotor crafts hold 18 saved `ModuleRoboticServoRotor` modules (15 on rotors, 3 on rotor engines), the one place the install shows a servo module's saved form (section 3 says "no robotic part" of the hinges, pistons and rotation servos, which no craft uses). Keys on all 18: `name`, `servoIsLocked` (False), `servoMotorIsEngaged` (True on the 15 rotors, False on two rotor engines), `rpmLimit` (460: the rpm the player set, `[C]` the key, `[P]` that it is the target), `servoMotorLimit` (100 on the rotors, **10** on two rotor engines: the torque share in percent `[P]`), `rotateCounterClockwise` (False 9, True 9: the direction), `inverted` (False), `brakePercentage` (100 on 13 rotors, 1 or 2 on 5), `servoMotorSize` (4 to 56: the part-window "motor size" `[H]`), `servoIsMotorized`, `ratcheted` (0), `lockPartOnPowerLoss`, `launchPosition` (460), `isEnabled`, `stagingEnabled`, `useMultipleDragCubes`, `jointParentRotation`, `servoTransformPosition`, `servoTransformRotation`, and child nodes `ACTIONS`, `AXISGROUPS` (the rotor's rpm and torque as axis bindings), `EVENTS`, `UPGRADESAPPLIED` (`persistentId` on 8). plan 458 reads and writes `rpmLimit`, `servoMotorLimit` (percent) and `rotateCounterClockwise` for a rotor (the earlier names `targetRpm`, `torqueLimit`, `servoIsInverted` still read), keeps the rest as extras, and uses `servoIsLocked` and `servoMotorIsEngaged` as the brake and the motor, which section 3's guessed names already were. `brakePercentage`, `servoMotorSize`, `ratcheted` and `lockPartOnPowerLoss` are not modelled (the brake takes its full `brakeTorque`). **`PERIAPSIS_ROBOTICS` gains** `omega`, `angle`, `pitch` (the setting) and `pitchNow` per rotor (absent in an older save: at rest, at the commanded pitch). `bladePitch` is a module field of a craft (ours: the install's crafts have none).

**Rails.** The rotor goes to its target (or to rest: motor off, no power, brake, or a rotor engine) at the spool rate; no air is sampled, no fuel burnt.

## 6. Not done, on purpose

- The moving link's own mass does not move with it (`servoCoMOffset` unused) and a servo's mass is its config `mass`. Step 5 does not run a link's own engines or wings through its joint (see 5b), and the relative velocity of a moving hinge or piston link is not yet in the aerodynamic flow rule (a rotor's blades are, 5c).
- Ring nodes (`N2_1` and the like) are not attach points in the editor and the node-set switch is not offered; a blade is surface-mounted on the rotor's mesh.
- A rotor's blades that are not blades (a wing on a rotor) fly as static wings: only the parts with `displaceVelocity` take the rotor's air. Constant-speed governing, a tail rotor's control, blade flapping, ground resonance and retreating-blade stall are not modelled.
- The bars of the `hinge_03*`/`hinge_04` linkage (a look-at constraint in the original) stay with their plates.
- Mirror placement does not invert a mirrored servo's angle: the editor's mirror twin is a rotation of the part, and what the original does is unknown.
