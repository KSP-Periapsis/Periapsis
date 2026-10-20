# 432-robotics-01-04-task.md - Robotics steps 1 to 4

Read `docs/plans/432-robotics-01-04.md` for the architecture, and `docs/39-robotic-parts.md` for the data. Implemented in one pass by the plan's author; this task doc records the blocks and what "done" meant.

## Blocks

| # | Files | Responsibility |
|---|---|---|
| 1 | `data/Robotics/RoboticSpecs.cs`, `RoboticReader.cs`, `RoboticJointGeometry.cs`; `data/Parts/PartDefinition.cs` (`Robotics`), `LiftingSurfaceData.cs` (blade fields) | Typed records for the servo, rotor, node-set, auto-shift and controller modules; unknown keys listed; joint geometry from the models |
| 2 | `sim/Robotics/ServoMotion.cs`, `ServoPose.cs`, `ServoRig.cs`, `ServoCatalogue.cs` | Motion law, pose function, which parts a servo carries, the posable catalogue |
| 3 | `sim/Robotics/RoboticSettings.cs`, `RoboticModuleCodec.cs`; `sim/Craft/PartLaunchSettings.cs`, the draft loader and writer; `sim/World/World.cs`, `sim/Save/FlightVesselSnapshot.cs`, `FlightSave.cs` | Settings, the module's saved form with kept unknowns, the `.sfs` node and its plumbing |
| 4 | `sim/Presentation/DemoFreePlaySession.Servos.cs`, `DemoFreePlaySession.cs`, `PartActions.cs`, `ActionCatalogue.cs`, `DragOcclusion.cs`, `ElectricalSystem.cs`, `SimPresentationAdapter.cs`, `RenderFrameSnapshot.cs`, `PartModelData.cs` | The step, the commit, EC, drag fractions, actions, the snapshot's joint pose |
| 5 | `sim/Robotics/EditorServoRules.cs`, `sim/Presentation/PartWindowModel.Servos.cs`, `.Editor.cs`, `PartWindowModel.cs`, `EditorAssemblyDraft.cs` (`SetEntryPoses`) | Editing rules, preview, the part window's rows |
| 6 | `godot/Scripts/ServoNodes.cs`, `PartPoseNodes.cs`, `VesselNodes.cs`, `Editor/EditorScene.Servos.cs`, `EditorScene.cs`, `VesselEditor.Servos.cs`, `VesselEditor.cs`, `Ui/PartWindow.cs`, `Ui/EditorPartWindows.cs`, `Editor/EditorCheck.Robotics.cs`, `Boot/BootFlow.cs` | The head: the servo's node, the editor scene, preview and sweep, slider rows, the `editor-robotics` scenario |
| 7 | `docs/39-robotic-parts.md`, `docs/plans/robotics/README.md`, `docs/00-project-plan.md`, `godot/README.md`, tests | Documentation and tests |

## Acceptance

- [x] The reader lists unknown keys and the install has none left.
- [x] A servo moves at its speed, holds when locked, motor off, unpowered or in a loop, and stops on the target.
- [x] The parts it carries, the mass properties, the drag cube and the head's nodes follow.
- [x] The craft file carries every setting and every unknown field it loaded with.
- [x] A craft with no servo reads, writes and flies as before (`StepServos` returns on a bool; no module is written).
- [x] Build `sim/` for net8.0 and netstandard2.1, `godot/`, all test projects; `dotnet test Periapsis.sln` prints two `Passed!` lines.

## Notes

Frames: `LocalPose` is the assembly (craft file) frame, the pivot and axis are the model's own Unity axes; the head conjugates a joint pose by the model import's reflection (`GodotFrames.ModelNodeTransform`). Never compare doubles with `==`. No `unity/` edit.
