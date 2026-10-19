# 368-jet-altitude-task.md — Task: jet readouts show actual thrust and intake air

Read `docs/plans/368-jet-altitude.md` for the measurements and the diagnosis (the physics was right; three readouts were not).

## Files to read

`sim/Resources/JetThrust.cs`, `sim/Resources/IntakeAir.cs`, `sim/Presentation/DemoFreePlaySession.PartInfo.cs` (`BuildEngineInfo`), `sim/Presentation/DemoFreePlaySession.cs` (`BuildFlightHudSnapshot` TWR, `EngineReadouts`, `IntakeReadouts`), `sim/Presentation/PartWindowModel.cs`, `tests/Periapsis.Sim.Tests/Plane355.cs`.

## Blocks

1. `PartEngineInfo` gains `JetScale` and `IsJet`; `BuildEngineInfo` computes the jet scale at the last step's air and multiplies a spooled engine's current thrust by it; flamed out below `JetFlameoutScale` (1 %) at a commanded throttle.
2. HUD thrust-to-weight reads the applied thrust for a vessel with jet engines.
3. `PartWindowModel`: "Air thrust: x % of rated" for a jet, "Intake: gathering x units/s, engines draw y" for an intake part.
4. `JetAltitude368Tests`.
5. Docs: plan, this file.

## Acceptance

- [x] At 42 km every readout of the two turbofans is under 1 kN (rated 260 kN); part window says flamed out; at 5 km it does not.
- [x] Engine rows, part window and HUD TWR agree with the applied thrust.
- [x] Intake gathering follows density x (speed + intakeSpeed).
- [x] Aerospike at 42 km: vertical acceleration matches thrust + drag + lift - gravity + centrifugal to 0.01 m/s2.
- [x] `dotnet test Periapsis.sln`: two `Passed!` lines.
