# Task 734 - overhead walkway lift

Read `docs/plans/734-overhead-walkway-lift.md`. Done in one pass by the planning agent (owner treats known-bugs fixes as approved). Changes: `sim/Collision/FacilityContactProbe.cs` (`QueryHullSurfaces` overhang check), `godot/Scripts/SiteCheck.cs` and `godot/Scripts/Boot/FacilitiesCheck.cs` (collider against drawn mesh), `tests/Periapsis.Sim.Tests/OverheadWalkway734Tests.cs`.

Acceptance: `dotnet test Periapsis.sln` with `PERIAPSIS_KSP_INSTALL` set prints two `Passed!` lines; `godot/` builds; `-harness site` and `-harness facilities` pass (the walkway bridges' colliders within 0.05 m of their drawn meshes).
