# Robotics step 5: articulated dynamics (reduced coordinates)

**Status:** DONE in plan 449 ([`../449-robotics-05-articulated-dynamics.md`](../449-robotics-05-articulated-dynamics.md); the rules are in `docs/39` section 5b; not done: the link's velocity in the aerodynamic flow rule and per-link aero and thrust loads, backlog `robotics-aero-on-links`, and breaking, backlog `parts-breaking`). Roadmap: [`README.md`](README.md). Builds on step 4's coordinate and pose. Optional for kinematic play, required by step 6's rotors.

## Goal

Forces go through the joints. Swinging a heavy arm turns the craft the other way; a motor too weak for its load sags or stalls; a servo respects its drive's damping and spring; a hard push or a heavy load past the part's limit is reported as an overload (and, with the breaking plan, separates the part). A craft with a flexible joint can wobble. All of it in one frame at O(joints) cost.

## Model (the decision from the roadmap, section 3)

The vessel remains one body (position, attitude, velocity, angular velocity about the CoM, plans 020 and 355) with an extended state: one coordinate `q` and rate `qdot` per servo. Equations per step:

- **Joint equation.** For servo `j`: the generalised force on `q_j` is motor force (bounded by `maxMotorOutput`, unit `[H]`: newtons or newton-metres scaled by a documented constant, roadmap observation 2) + drive spring `k (q_target - q)` + drive damper `-c qdot` (from `driveSpringMutliplier` and `driveDampingMutliplier`, and for pistons the `position...` pair; the multipliers' base value `[H]`) + the external load (gravity, aero, thrust on the link and its subtree projected on the joint axis) + the reaction of the rest of the tree.
- **Base reaction.** The joint's force and torque act on the base side with the opposite sign: swinging a link changes the base's angular momentum (conservation of the vessel's total angular momentum is the test).
- **Mass properties.** Each link is the subtree below a servo: its mass, CoM and inertia about its joint come from step 4's posed parts; the composite is built bottom-up each step (cached while no coordinate moves).
- **Integration.** The joint equation is linear in `qdot` for the spring-damper, so integrate it in closed form (critically-damped or the exact exponential of the damped system), with a rate clamp at the speed limit. No sub-steps; deterministic order (children before parents by part order).
- **Limits.** Hard limits are a perfectly inelastic stop; soft limits clamp the command (step 4).
- **Lock.** A locked joint is a rigid link: zero joint coordinates, no equation, load is still reported.

## Loads and the limits of structure

The joint's reaction (force and torque) is computed every step it is nonzero. Overload test against the part's `breakingForce` and `breakingTorque` (both 200 on all 21 parts) times the factor in `Physics.cfg` (`jointBreakForceFactor`, `jointBreakTorqueFactor`, both 50; the rigid factors are 1) `[H]` on which factor applies to a motorised and which to a locked servo (the rigid-joint factors are named for rigid joints; a locked servo may be one). The plan names the constants and the observation that fixes them (roadmap observation 6).

- Output: `JointLoadEvent(partId, force, torque, ratio)` on every step where the ratio exceeds a warning level, and `JointOverload` above 1. No event, no cost.
- Breaking is a separate plan (backlog: parts breaking). This step opens that backlog stub if absent and delivers the event interface; with no breaking plan, overload clamps the servo to hold (no further motion) and shows a HUD note.

## Wobble

Flexibility is the drive spring: a servo's spring (finite) and damper set the natural frequency and damping; a craft with a long chain wobbles at those. Frequencies above the physics rate's Nyquist cannot be seen; the closed-form integrator is stable at any stiffness, so wobble above about a third of the physics rate is filtered, not aliased (documented). Rotor `angularPositionSpring = 1e-10` and `angularPositionDamper = 1000` show a rotor is a free spin with a very weak position spring (step 6).

## Interaction with other systems

- **Attitude (plans 020, 355).** The base's inertia is the composite at the current coordinates; its torque includes the joint reaction; the stability assist and reaction wheels act on the whole.
- **Aero (plans 168, 355).** A moving link's parts meet `v + omega x r` plus their own link velocity (`qdot` times the axis lever) at their force points; the flow rule of plan 355 gains one term.
- **Thrust.** Engines on a link push the link; the joint transmits.
- **Rails.** Joint dynamics are not integrated on rails: coordinates settle to their targets (documented), loads are not reported.
- **Docking, split.** The tree structure follows the part graph; a split removes a subtree and its coordinates.

## Checks

1. Momentum: a closed system (no external force) with a hinge swinging by a motor: total angular momentum constant to 1e-9 relative over 600 steps (the test is the sim's own definition of angular momentum, built independently in the test).
2. Static load: a held link of mass m at arm r under gravity needs torque `m g r`; the reported torque equals it to 1e-9.
3. Drive response: a step command with damping ratio 1 settles with no overshoot; with a low damper multiplier overshoots by the analytic amount (test compares to the closed form).
4. Stall: a motor output below the load torque cannot hold; coordinate drifts at the analytic rate.
5. Limits: hard stop absorbs motion; the base is pushed by the stop impulse.
6. A craft with locked joints equals step 4 / the old rigid craft to every digit (the stock-craft invariant).
7. Overload: a load ratio above 1 raises `JointOverload` once and not on later steps in the same condition; the HUD note appears.
8. Determinism: save/resume mid-swing matches the uninterrupted run bit for bit.

## Risks

- Unit of `maxMotorOutput` and the spring and damper base: `[H]`; a fixed table in one place; step 2's observations list them.
- Inertia tensor vs scalar (plans 020, 355): a swinging link changes the inertia anisotropically; the step either carries the tensor for craft with moving links or accepts the documented scalar error, decided at plan time against a measured case.
- Closed-form integration of coupled joints (a chain): solved per link from the leaves up with the parent's state of the last step (one step of lag, documented); the plan measures the energy drift on a 3-link chain.
- Tree-only: loops lock the joint (step 3 warns).
