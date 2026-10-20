# 449-robotics-05-articulated-dynamics-task.md - Robotics step 5

Read `docs/plans/449-robotics-05-articulated-dynamics.md` for the model and `docs/39-robotic-parts.md` section 5b for the rules. Implemented in one pass by the plan's author; this task doc records the blocks and what "done" meant.

## Blocks

| # | Files | Responsibility |
|---|---|---|
| 1 | `sim/Robotics/JointDynamics.cs` | Constants, drive, closed-form joint step with motor limit and hard stops, load ratio, `JointLoadEvent` |
| 2 | `sim/Robotics/LinkMass.cs` | The link's mass properties about the pivot; momentum basis, inertia, load, reaction |
| 3 | `sim/Robotics/ServoDynamicsStep.cs` | One servo's dynamic step (hold cases, command ramp, drive, load, overload latch) |
| 4 | `sim/Robotics/ServoMotion.cs` (`ServoState`), `RoboticModuleCodec.cs`; `data/Physics/PhysicsConfig.cs` | `Rate`, `Command`, `Overloaded` in the state and its save; the joint break factors |
| 5 | `sim/Presentation/DemoFreePlaySession.ServoDynamics.cs`, `.Servos.cs`, `DemoFreePlaySession.cs` | The fixed-order step, the specific force, the base reaction, events and the message, `ServoInfo`, the window line, `ArticulatedServos` |
| 6 | `godot/Scripts/Editor/EditorCheck.Robotics.cs` | The `editor-robotics` scenario's tolerances and the dynamics figures in its JSON |
| 7 | `docs/39-robotic-parts.md`, `docs/plans/robotics/README.md`, `docs/plans/backlog/*`, tests | Documentation and `ServoDynamics449Tests` |

## Acceptance

- [x] The eight checks of the step doc (plan 449, Verification).
- [x] A craft with no servo, and one with locked joints, flies as before; the plan 432 tests pass unchanged.
- [x] No `==` on doubles; install values read at run time, every other number `[H]` in `JointConstants`.
- [x] Build `sim/` for net8.0 and netstandard2.1, `godot/`, all test projects; `dotnet test Periapsis.sln` prints two `Passed!` lines.

## Notes

Frames: `LinkMass` and the joint step work in the assembly frame (positions and polar vectors); the angular momentum is an axial vector and goes to the body frame through `CraftAssembly.AssemblyAxialToBody`. The base's angular velocity is body frame (`AttitudeState`). No `unity/` edit.
