# 503-parts-breaking.md - An overloaded servo joint comes apart

**Status:** DONE (2026-10-22). Shared `sim/` rule and the Godot head through the session (Unity frozen, ADR-017). **Branch:** `503-parts-breaking`. Builds on plan 449 (the joint load, `JointLoadEvent`, the overload latch) and plan 433 (part breakage messages). Task doc: [`503-parts-breaking-task.md`](503-parts-breaking-task.md). Replaces the backlog stub `parts-breaking`.

## Goal

A servo joint that carries more than its limit (the part's `breakingForce` and `breakingTorque` times the physics factors) breaks: the link it carried separates from the vessel as its own vessel (debris), as a person flying it would expect after a hard landing or a swung load.

## Problem

Plan 449 computes the load and latches the joint, which then holds and says it is overloaded. Nothing comes apart.

## Solution

- `DemoFreePlaySession.JointsBreak` (default off; `Create` turns it on with `ArticulatedServos`, so the game breaks and every fixture that injects geometry keeps plan 449's holding overload).
- When a joint's overload is raised (`ServoDynamicsResult.NewOverload`, the load over 1.0 of the limit: the original's joint breaks the instant its limit is exceeded, so no hold time) the step collects the cut: every tree edge between a part of the servo's moving link and a part that is not (the child end of the edge travels with its subtree, which is the piece without the root; this works whichever side of the servo the vessel's root is on). After the step's re-pose and base reaction, one `SplitAtParts(..., withEjection: false)` separates every broken joint of the step together. The servo's state goes with the piece that holds it.
- A message "`<part> broke off`" (warning) with the load, `JointOverloadCount` and the new `JointBreakCount` increase. If the cut finds nothing to separate the joint holds and posts the plan 449 "overloaded" warning instead.
- A link that has left carries no load: no second break.

## Decisions

- Servo joints only. A rigid attach link has no load computation (one rigid body): the stub's `rigidJointBreakForceFactor` rule needs the specific force times the mass below every link and is left (`[H]`, owner observation needed).
- Threshold is the first step over the limit, with no averaging. `[H]` until the owner observes the first load that breaks a joint (roadmap section 7, item 6).
- The debris starts with the vessel's velocity and the split's own attitude handling (no extra angular velocity from the swing); no separation impulse.

## Verification

| Check | Result |
|---|---|
| Overloaded hinge (limit 0.01 x 50 kN m, 5 g field) | `Plan503_an_overloaded_joint_comes_apart...`: one more vessel, the tank on it, the hinge stays, one message, count 1, still 1 after 50 more steps |
| Under the limit, or breaking off | `Plan503_a_joint_under_its_limit...`: no split with the stock limit; with `JointsBreak` false the plan 449 hold, count 1, no split |
| Regression | the 23 existing `ServoDynamics449Tests` pass unchanged |

## Not done

Rigid-joint breaking (decouplers' and plain attach links' limits), the debris' angular velocity from the swing, an owner observation of the first load that breaks a joint.
