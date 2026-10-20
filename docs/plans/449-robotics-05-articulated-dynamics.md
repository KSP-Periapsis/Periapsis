# 449-robotics-05-articulated-dynamics.md - Robotics step 5: forces go through the joints

**Status:** DONE (2026-10-20). Shared `data/` and `sim/` rules and the Godot head (Unity frozen, ADR-017). **Branch:** `449-robotics-05`. Roadmap: [`robotics/README.md`](robotics/README.md), step doc [`robotics/05-articulated-dynamics.md`](robotics/05-articulated-dynamics.md). Builds on plan 432 (steps 1 to 4: data, save format, editor, kinematic servos), plans 020 and 355 (attitude), 391 and 401 (large-craft budgets). The data and the rules are in [`docs/39`](../39-robotic-parts.md) section 5b.

## Goal

Swinging a heavy arm turns the craft the other way; a motor too weak for its load sags or stalls; a servo respects its drive's spring and damper; a load past a joint's limit is reported as an overload and the joint holds. A craft with a flexible joint can wobble. All of it in one frame at O(joints) cost, and a craft with locked joints, or no servo at all, flies as before to every digit.

## Problem

Step 4 posed the parts a servo carries and moved the coordinate at the set speed, with no force involved: no reaction on the base, no sag under a held load, no motor limit, no joint load. Step 6 (rotors) needs a joint with a state of its own.

## Solution

The roadmap's decision (reduced coordinates, one body, never maximal coordinates) as the step doc states it. With `DemoFreePlaySession.ArticulatedServos` a servo in a physics step is a joint:

- **`sim/Robotics/JointDynamics.cs`** (pure): `JointConstants` (every `[H]` number, one place), `JointDrive` (the multipliers times the documented bases, the motor limit, the rate limit, SI units) and the joint step. The unsaturated equation `J q'' = k (command - q) - c q' + load` is advanced by its exact solution (under-, critically and over-damped, a free-spring branch); the motor limit is two phases (exact up to the instant the drive reaches it by bisection, then constant force); a rate clamp; hard limits as an inelastic stop with the impulse reported.
- **`sim/Robotics/LinkMass.cs`** (pure): the link below a servo as mass, centre of mass and second moment about the pivot; the inertia about the axis, the angular momentum of its motion about the vessel's centre of mass per unit rate (`MomentumBasis`), the load a field puts on the coordinate, the force and torque the joint carries. Closed forms, checked against brute-force sums over random links.
- **`sim/Robotics/ServoDynamicsStep.cs`** (pure): one servo's step: the command follows the target at the set speed (step 4's law), the joint follows it through the drive, a locked servo, a motor that is off, a cut supply and an overloaded joint hold, the load is judged against the limit and the overload latches (raised once, released under 90 %). No state outside its arguments: same input, same bits.
- **`ServoState`** gains `Rate`, `Command` and `Overloaded`; `PERIAPSIS_ROBOTICS` saves them (an older save loads at rest).
- **`DemoFreePlaySession.ServoDynamics.cs`**: runs the joints in a fixed order (the rig's, smallest links first, each reading the others' state of the last step: one step of lag, no iteration), gathers the vessel's specific force (the ground's push while landed, else the last thrust and aerodynamic acceleration, plus `ServoLoadFieldAssembly` for a harness or a test), applies the **base reaction** (the vessel's inertial angular momentum is conserved through the attitude integrator's own rotation, solved by fixed point), posts the overload warning, lists the joints over 70 % (`LastJointLoadEvents`), feeds `ServoInfo` (rate, load ratio, overloaded) and the part window's servo line.
- **`PhysicsConfig`** reads `jointBreakForceFactor` and `jointBreakTorqueFactor` (the install's 50 and 50).
- **Rails** (`!TimeWarp.AllowsPhysics`) and `ArticulatedServos` off keep step 4's kinematic law; the rate and the command are cleared there.
- `DemoFreePlaySession.Create` turns `ArticulatedServos` on when the install's joint geometry is wired, so the game has it and a fixture that injects geometry keeps the kinematic servos of step 4 (every plan 432 test is unchanged).

Breaking is not done: the stub `plans/backlog/parts-breaking.md` reads `JointLoadEvent` and decides what separates; without it an overload holds the joint and says so.

## Decisions (each `[H]` until an owner observation, `docs/39` 5b)

- The drive spring and damper bases (1e5 and 2e4 per unit of multiplier) are tuned so a stock hinge holds a 2 t link 1.5 m out within 0.2 degrees and critically damps a 4000 kg m^2 link; the motor limit is `maxMotorOutput` in kN or kN m.
- Motor off, no power and an overload hold like a brake (a falling arm on a power cut would surprise; nothing in the install says either way).
- Both break factors (50) apply to every servo, locked or not.
- **Scalar inertia, no tensor** (the step doc's open choice): a swinging link changes the vessel's inertia isotropically in the model the whole attitude path already uses (plans 020 and 355); measured case: the momentum is conserved to 1e-9 with it, and the tensor would change every craft's attitude, not just the robotic ones. The documented error is plan 020's.
- A joint reads the other joints' state of the last step (the step doc's chain rule).
- The joint equation leaves out the vessel's own angular velocity in the link's acceleration (Coriolis and centrifugal of the base's turn) `[H]`; the reaction on the base is exact.

## Verification

| Check (step doc) | Result |
|---|---|
| 1. Momentum: a hinge swinging by its motor in a closed system conserves the inertial angular momentum | `ServoDynamics449Tests`: 600 steps, from rest and tumbling (0.15, 0.1, 0.2 rad/s), the vessel's `I w + H` rebuilt in the test from the parts and the joint rate alone: under 1e-9 relative; falsification: without the attitude-rotation term the tumbling run drifts 68 % |
| 2. Static load m g r | 250 kg at 1.5 m under 1 g: torque and force reported equal `m g r` and `m g` to 1e-9; a powered servo settles on the sag load / spring to 1e-9 |
| 3. Drive response | damping ratio 1: no overshoot (1e-12); 0.1, 0.2, 0.5: the overshoot equals `exp(-pi z / sqrt(1 - z^2))` to 1e-5; one 0.5 s step equals 500 steps of 1 ms to 1e-9 at ratios 0.3, 1, 4 |
| 4. Stall | output 500 against a load of 1000: the rate changes by the analytic 5 rad/s per second to 1e-6; output 5000: settles at load / spring |
| 5. Limits | the stop clamps and zeroes the rate, the impulse is `-J q'` to 1e-9; backing away is free; the vessel's conservation (check 1) carries it to the base |
| 6. Locked equals rigid | a locked servo's state is unchanged bit for bit; a session with the dynamics on and off, joint locked, 200 steps: part poses, position, attitude and angular velocity equal |
| 7. Overload | over the limit: `NewOverload` once, the joint holds for 200 more steps, no second event; released under 90 % and raised again by the same condition; the session posts one "overloaded" warning, counts once, `ServoInfo.Overloaded`, the servo line reads OVERLOADED |
| 8. Determinism | 300 steps straight against 150, a text round trip through `PERIAPSIS_ROBOTICS`, 150 more: the states are equal (`Equals`, bit for bit) |
| Energy and chain | a damped joint never gains energy over 2000 steps of 1 ms, 20 ms and 0.4 s with `omega0` over the physics Nyquist; three hinges swinging together for 20 s stay finite, inside their limits, with the base's rate under 10 rad/s |
| Stock invariant | no servo state: `StepServos` returns on one dictionary check (no cost, no allocation); the 59 plan 432 and install-backed servo tests pass unchanged |
| Harness | `editor-robotics` (plan 432's scenario) passes with the dynamics on in a launched game: the hinge on the pad sags 0.17 degrees under its load (tolerance of the scenario widened from 1e-6 to 0.5 degrees and 1 cm for exactly this) |

## Not done

The moving link's velocity in the aerodynamic flow rule and a link's own engines and wings loaded at their own points (the whole-vessel specific force acts through the link's mass for now): backlog stub `robotics-aero-on-links`. Breaking (`parts-breaking`). A tensor for craft with moving links. Rotors (step 6): a rotor's `IsPositionServo` is false, so it has no joint here.

## Outcome

See the merge report. Constants to swap when the owner supplies observations (roadmap section 7, items 2, 5 and 6): `JointConstants`.
