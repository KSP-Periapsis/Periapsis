# Robotics step 3: the editor (place, preview, settings)

**Status:** DONE except four items (plan 432, 2026-10-20). Not done: the rotor node-set switch and ring-node attach (a blade is surface-mounted on the rotor's mesh instead), the mirror inversion of a mirrored servo's angle (`[H]`, the editor's mirror twin is a rotation, what the original does is unknown), the swept-volume toggle with collision marking, the harness picture at 1280x720 beyond the one taken. Done: placement, the part window's rows (sliders for target, speed, both soft limits, spring, damper, increment, preview; toggles for lock, motor, direction; sweep; a rotor's rpm target, torque limit, brake), the draft posed at the effective target, the preview and sweep as views, loop warning, save and load. Roadmap: [`README.md`](README.md). Needs steps 1 and 2. Godot editor and `PartWindowModel`.

## Goal

In the vessel editor the player places a servo, sees its range of motion, sets how it will behave (target, speed, lock, motor, damping, invert, soft limits), builds a rotor ring with the right node set, and assigns servo actions to groups. Nothing moves in flight yet; the editor itself shows the motion.

## What exists

Part window (`PartWindowModel.BuildEditor`, plan 380's variant row and the launch-setting editing via `UpdateLaunchSettings`), the Action Groups mode (plan 375), symmetry placement (`EditorPlacement`), attach nodes bound to a variant (`WithVariant`), `EditorVariantRules.Select` moving nodes. Servos place like any part and expose only what generic parts expose.

## Solution

**Placement.**
- The servo's moving side (`TopJoint`, `servoAttachNodes` such as `top`) is a normal attach node; a part attached to it is a child that will move (the tree below a servo's top is "the link"). `servoSrfMeshNames` (e.g. `COL2`, `capTransform`, `Rotor`) tell which meshes belong to the moving side for surface attach: a part surface-attached to those meshes is a child of the moving side, not of the base. Rule `[P]` (names say so); test on every servo part that each name resolves to a mesh of the model.
- `ModuleMirrorPlacement` parts (`hinge_03*`, `hinge_04`): mirror symmetry is honoured, a mirrored servo gets the inverted angle so left and right arms move as mirror images `[H]`.
- Rotors: the `ModuleDynamicNodes` node set (Double to Octo) is a part-window choice; choosing a set enables that prefix's ring nodes and disables the others (`NODE_SET`'s `Symmetry` number is the placement symmetry it sets, 1 for double, 7 for octo). Children on the old set's nodes are moved to the new set where counts allow or stay on their node and are flagged.
- A loop (a part placed so that two sides of one servo are connected by another path, or a strut across the joint, plan 336) is detected when the draft changes: the joint is marked locked with a one-line warning; no placement is refused.

**Range-of-motion preview.**
- Part window row "Preview": a slider from soft min to soft max (angle or extension) posing the moving link in the editor by the same function the flight posing uses (step 4's `ServoPose`); the draft is unchanged, only the view; a button "Sweep" plays the hard range once; a toggle shows the swept volume (the link's bounds at the soft limits) and marks collisions with the rest of the craft in the colours the editor already uses for blocked placement.
- The pose is not saved; the saved launch position is the "target" setting below.

**Part-window settings.** One group per servo module, rows built by `PartWindowModel` from the spec (step 1) so no per-part UI:
- Target angle or extension (slider and text box, clamped to the soft limits), traverse speed (from `traverseVelocityLimits`), soft limits (two sliders inside the hard limits), Lock toggle (a locked servo cannot move and is rigid to the craft), Motor toggle (engage), Invert (reverses the sign of the target), Damper and Spring (multiples of the cfg's `driveDampingMutliplier` and `driveSpringMutliplier`; for pistons `position...`), Increment and Decrement steps `[H]`.
- Rotors: RPM target (to `rpmLimit`), Brake, Direction (invert), Torque limit `[H]` (a slider 0-100 % of `maxMotorOutput`); a blade ring's per-blade pitch is the blade's own control (step 6).
- Each row is a launch setting (writes the draft entry's record, applied to the whole symmetry set like plan 380) and, where it has an action, an assignable action in the Action Groups mode.
- Part cost and mass update (`motorizedCostPerDriveUnit`, `motorizedMassPerKN` `[H]` per roadmap observation 3).

**Labels.** Titles and descriptions come from the install's localisation (`#autoLOC_8320017` and the like), never retyped; the settings' labels are project-authored (no trademarks).

## Checks

1. All 21 servo, rotor and rotor-engine parts place in the editor, open a part window with the right rows (row count and names per module type, table in the test).
2. `servoSrfMeshNames` resolve: N of N names found as mesh names of their models.
3. Preview poses at soft min, 0, soft max, to 1e-6 against the posing function (step 4's), and the draft is byte-identical before and after.
4. Symmetry: a mirrored hinge pair at target T has angles `+T` and `-T` `[H]`; a radial set of 3 gets the same T.
5. Node-set switch: choosing Quad on a rotor with 2 children keeps both; the draft saves and reloads (round trip with step 2).
6. Harness screenshot at 1600x900 and 1280x720 of the window for a hinge, piston, rotation servo, rotor (like the plan 373 and 407 harnesses).

## Risks

- UI churn: rows live in the kit (UiKit + UiTheme), never ad hoc.
- Ambiguity of "which side a surface-attached part belongs to": uses the mesh names; fallback: the nearer joint half by the click's hit mesh.
