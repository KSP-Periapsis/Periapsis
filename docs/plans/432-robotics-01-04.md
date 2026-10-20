# 432-robotics-01-04.md - Robotics, the kinematic milestone: data, save format, editor, servos that move

**Status:** DONE (2026-10-20). Shared `data/` and `sim/` rules and the Godot head (Unity frozen, ADR-017). **Branch:** `432-robotics`. Roadmap: [`robotics/README.md`](robotics/README.md), steps [`01`](robotics/01-data-reader.md), [`02`](robotics/02-save-format.md), [`03`](robotics/03-editor.md), [`04`](robotics/04-kinematic-servos.md). Builds on plans 396 (servo drag cubes), 375 (action groups), 380 (variants, the row pattern), 410 (the Robotics category). One plan for the four steps: they share one set of types and one pose function, and none of them is useful without the next.

## Goal

A hinge, a piston or a rotation servo can be placed in the vessel editor, set in its part window (target, speed, soft limits, lock, motor, direction, drive multipliers), previewed through its range of motion, saved in the craft and launched; in flight it moves at its set speed when unlocked, powered and engaged, carries the parts on its moving side (their poses, mass, centre of mass, inertia, colliders and drag cube follow) and draws charge. Rotors and the KAL controller are read, saved and settable but do not move or run yet (steps 6 and 7). The craft stays one rigid body: no reaction, sag or breaking (step 5).

## Problem

The 21 servo and rotor parts and the controller were in the catalogue and placed like any part, but nothing read their modules (plan 396 read two keys of the hinge and the piston), nothing saved a setting, and a vessel's parts have fixed poses everywhere (`WorldVessel.AssemblyParts`, caches keyed on the list, the head's part nodes).

## Solution

**Data (step 1, `data/Robotics`, `docs/39`).** `RoboticReader` turns a part's modules into `RoboticPartData` (`PartDefinition.Robotics`, cached): one `RoboticServoSpec` for the four servo and rotor modules (limits, speeds, motor and charge figures, drive multipliers, the rotor fields, resource rows, `modelInitialAngle`, `servoCoMOffset`, `slaveTransformNames`), node sets, the auto-shift rule, the controller, the part's breaking limits, the rotor engine's intake and alternator. Every key it does not know is listed: the corpus test found five the roadmap census had missed. `RoboticJointGeometry` reads each servo's model (pivot, axis, the boxes of the moving and fixed meshes); `PartModelData` carries it with the ladders and hatches. The blades keep their reader and gain `displaceVelocity` and `velocityOffset`.

**One pose function (`sim/Robotics`).** The craft's part poses are posed at each servo's effective target (the editor poses the draft when a target changes, so the saved craft already is). `ServoPose.Carry` turns a pose about the joint or slides it; `ServoRig.Build` finds, for each servo of a part list, the parts it carries (the attach graph with the servo removed, stack neighbours by the servo node they are mated at, surface neighbours by the nearer mesh set, loops locked); `ServoRig.Repose` applies a change of coordinates servo by servo, the ones that carry most first, so nested servos compose, and returns a new list that keeps the lineage the pose-blind caches key on. The editor preview, the editor's re-pose, the flight session and the head's moving node all use these.

**Save format (step 2).** `PartLaunchSettings.Robotics` (`RoboticSettings`: every field an override over the config, so an untouched part has none and a craft written before the plan loads and saves unchanged). `RoboticModuleCodec` reads and writes the `MODULE` (field names in one table, all `[H]`) and keeps every unknown field and child node as config text. A flight save keeps `ServoStates` (settings, joint coordinate, posed coordinate, power latch) as `PERIAPSIS_ROBOTICS`, carried through snapshot, split, dock, rename and `KeepForParts` like the other per-part records.

**Editor (step 3).** The part window gets generic slider rows (`PartWindowSliderRow`, one range and unit each) built from the part's spec by `PartWindowModel.Servos`; `EditorServoRules.Change` writes the settings across the symmetry set and poses the carried parts in the draft; the preview slider and the sweep pose the view only (`EditorScene.ShowPreview`, ended by any change of the craft or the window closing). Servo actions (move to target, lock, motor, target up and down, reverse) join the action-group catalogue (plan 375).

**Flight (step 4).** `StepServos` runs after the live-mass refresh, with the step times the warp rate: the coordinate follows the target at the set speed in closed form (`ServoMotion.Step`: no overshoot, locked, motor-off and power-cut servos hold, the power latch is the auto-shift rule at 0 % and 5 % of the pool); a joint that moved by more than the pose tolerance, or came to rest, re-poses what it carries; the new list replaces the old through the live-mass path (the vessel is shifted by the centre-of-mass move so the fixed side stays put; the caches that read poses are dropped, the ground clearance is measured again). The drag occlusion takes the servo's travel fraction (plan 396's `0|50|100` blend, the launch value unchanged); the electrical step adds the moving servos' draw. The head sets the servo's own node (`ServoNodes`: `TopJoint` and the sleeves) from the snapshot's `ServoJoint`.

## File Changes Summary

See the task doc's block table. New: `data/Robotics/*` (4), `sim/Robotics/*` (8), `sim/Presentation/DemoFreePlaySession.Servos.cs`, `PartWindowModel.Servos.cs`, `godot/Scripts/ServoNodes.cs`, `Editor/EditorScene.Servos.cs`, `VesselEditor.Servos.cs`, `EditorCheck.Robotics.cs`, `docs/39-robotic-parts.md`, tests. Changed: `PartDefinition`, `LiftingSurfaceData`, `PartLaunchSettings`, the draft, its loader and writer, `ActionCatalogue`, `World`, `FlightVesselSnapshot`, `FlightSave`, the session, `PartActions`, `DragOcclusion`, `ElectricalSystem`, the snapshot adapter, the part window and its editor host.

## Implementation Order

1. Reader, geometry, census tests (install-backed). 2. Motion law, pose, rig (pure) with hand-built tests. 3. Settings, codec, draft, loader, writer, `.sfs` plumbing. 4. Session: states, step, commit, EC, drag fractions, actions. 5. Editor rules and part window rows. 6. Godot: node posing, editor scene, windows, editor host, `editor-robotics` harness. 7. Docs, full suite, merge.

## Verification

| Check | Result |
|---|---|
| Corpus: 21 of 21 servo and rotor parts and 1 controller read, 0 unknown keys | `Robotics432Tests` |
| Limits ordered, soft inside hard, target inside soft, attach node names resolve | 21 of 21 |
| Joint geometry from the models for 21 of 21; the node-derived hinge axis straightens at 0 and folds at 180 (falsification); the piston slides +Y by the drag cube's extent | 3 of 3; 2 of 2 |
| Pose of a child subtree after a hinge turns 90 degrees equals the hand construction; centre of mass and inertia equal a brute-force construction | `ServoKinematics432Tests` |
| 90 degrees at 30 deg/s takes 3.0 s to 1e-9, clamped at soft limits, lock, motor and power cut hold, restart at 5 % | same |
| Save and load of every field, kept unknown fields and child nodes, nothing written for an untouched servo | `RoboticEditorSave432Tests` |
| Flight: swing at speed, centre of mass moves and the fixed side stays, EC drawn at the config rate, lock holds, empty pool stops it, save and split carry the record | `ServoFlight432Tests` |
| Real parts: `hinge_03` straight at 0, folded at 180, `piston_01` slides 1.2 m; plan 396's seven parts keep their launch cube | `ServoInstall432Tests` |
| Harness `editor-robotics`: the window, the sliders, the straightened hinge, the preview and sweep leaving the draft alone, the piston, save and load, launch, an action moving the hinge at 60 deg/s, EC spent, the node turned by (coordinate - 90) degrees, lock, the piston retracting | pictures `editor-robotics-*.png` |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Field names, defaults and meanings are `[H]` (no sample in the install) | Medium | One table and a few named constants; owner items in the roadmap section 7 |
| Re-posing rebuilds the part list and the pose-reading caches while a servo moves | Low | Only while moving; a held servo costs a coordinate check; budgets are step 8 |
| A landed craft raising an arm shifts its centre of mass relative to the ground contact | Medium | Ground clearance is measured again after each re-pose; the pad harness shows the craft tipping as the weight moves |
| Kinematic: a moving link passes through the craft | Low | Rule of the milestone; the preview does not warn yet (open item) |

## Not done

Ring nodes and the node-set switch of the rotors, mirror inversion of a mirrored servo's angle, the swept-volume collision highlight of the preview, the linkage bars of `hinge_03*`/`hinge_04`, the moving link's mass (`servoCoMOffset`), rotor spin and blades (step 6), the KAL program (step 7), per-part serialisation of rotors' spin, performance budgets (step 8).

## Outcome

See the merge report: tests, counts, the harness run and the owner items. The corrections to the roadmap are in `docs/39-robotic-parts.md` section 1 (13 posable servos, no auto-shift on the rotor engines, `modelInitialAngle`).
