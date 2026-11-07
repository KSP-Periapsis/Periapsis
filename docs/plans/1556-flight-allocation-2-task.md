# Task 1556: allocation leftovers of the launch as played

Implemented with its plan (owner pre-approved, no approval stop).

1. `sim/Bodies/BodyPropagator.cs`: `ComputeAllInto`. `sim/Orbit/ForwardOrbitPath.cs`: `PositionsAt` into reused dictionaries in `Sample` and `TryBuildPatch`. `sim/Bodies/SphereOfInfluence.cs`: no `byId` dictionary or enumerators.
2. `sim/Aero/VesselAeroSampler.cs` (indexed part loop), `sim/Physics/PoweredPhysics.cs` (`AnyGroupHasPropellant`), `sim/Craft/ActiveEngines.cs` (`LiveGroups` returns its input when all are live),
   `sim/Presentation/DemoFreePlaySession.DebrisBurn.cs` (live ids kept per live-group list), `DemoFreePlaySession.cs` (`StepParachutes`, `FindBody`), `SimPresentationAdapter.cs` (`FindBody`, `CameraLocalSunDirection`).
3. `godot/Scripts/BodyNodes.cs` (`UpdateEclipses`), `OtherVesselNodes.cs` (`Update`, vessel keys per part list), `Boot.cs` (module-scalar hook reads once).
4. Test: `BodyPropagatorTests`.

Done when: quick tier + the targeted install-backed classes pass, CPU Test 600 launch (stage every 2 s) ends at 2525.2172 m and Kerbal X at 3887.1957 m, `PERIAPSIS_FRAME_PROF=alloc` shows the KiB a frame per scope before and after,
`dotnet build` of the solution and `godot/` has 0 warnings.
