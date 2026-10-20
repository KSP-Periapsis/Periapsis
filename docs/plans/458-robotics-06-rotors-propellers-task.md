# 458-robotics-06-rotors-propellers-task.md - Robotics step 6

Read `docs/plans/458-robotics-06-rotors-propellers.md` for the model and `docs/39-robotic-parts.md` section 5c for the rules. Implemented in one pass by the plan's author; this task doc records the blocks and what "done" meant.

## Blocks

| # | Files | Responsibility |
|---|---|---|
| 1 | `sim/Robotics/RotorDynamics.cs` | `RotorConstants`, `RotorDrive`, the rate equation, the rails step, the EC rate, the engine rows, `RotorReaction` |
| 2 | `sim/Aero/RotorAero.cs`, `VesselAeroSampler.cs`, `DragOcclusion.cs`, `Physics/PhysicsIntegrator.cs`, `PoweredPhysics.cs`, `FlightSession.cs` | `LinkMotion` in the lifting-surface flow rule, the azimuth-averaged blade sample, the rotors on the occlusion record, the airflow gates at no airspeed, the blades out of the control-surface list |
| 3 | `sim/Robotics/ServoCatalogue.cs`, `ServoRig.cs`, `ServoMotion.cs` (`ServoState`), `RoboticSettings.cs`, `RoboticModuleCodec.cs` | The rotors in the catalogue and the rig, the spin state and the pitch setting and their save forms |
| 4 | `sim/Presentation/DemoFreePlaySession.Rotors.cs`, `.Servos.cs`, `.cs`, `.ActionGroups.cs`, `PartWindowModel*.cs`, `SimPresentationAdapter.cs`, `sim/Craft/ActionCatalogue.cs` | The step, the info and actions, the window rows, the spun parts and hub pose for the heads |
| 5 | `godot/Scripts/ServoNodes.cs` | A rotor's hub spins |
| 6 | `docs/39-robotic-parts.md`, `docs/plans/robotics/*`, `docs/plans/backlog/robotics-aero-on-links.md`, tests | Documentation and `Rotor458Tests`, `RotorFlight458Tests`, `RotorInstall458Tests` |

## Acceptance

- [x] The seven checks of the step doc (plan 458, Verification).
- [x] A craft with no rotor, and a craft with blades and no rotor, flies as before; the plan 432 and 449 tests pass unchanged.
- [x] No `==` on doubles; install values read at run time, every other number `[H]` in `RotorConstants`.
- [x] Build `sim/` for net8.0 and netstandard2.1, `godot/`, all test projects; `dotnet test Periapsis.sln` prints two `Passed!` lines.

## Notes

Frames: the spin axis is an axial vector (`AssemblyAxialToBody`), the push direction a polar one (`AssemblyToBodyPosition` of the part's +Y); the blade's own axes go through the same map as every part. No `unity/` edit.
