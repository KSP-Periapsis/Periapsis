# Task 737 - facility sweep by the parts' own shape

Read `docs/plans/737-facility-sweep-shape.md`. Done in one pass by a delegated agent (owner-approved bug). Changes: `sim/Physics/VesselCollisionShape.cs` (`Narrowable`, `PartSweepSamples`), `sim/Presentation/DemoFreePlaySession.cs` (`TryGetFacilitySweepSamples`, `FacilitySweepFloor`), `sim/Collision/FacilityCollisionWorld.cs` (`LastCastOverlapped`), `sim/Collision/FacilityContactProbe.cs` (narrow phase), `godot/Scripts/Boot/FacilitiesCheck.cs` (step I: the plane under the bridge), tests `FacilitySweepShape737Tests`, `FacilityContactProbe263Tests`, `GearBuildingContact544Tests`.

Acceptance: `dotnet test Periapsis.sln` with `PERIAPSIS_KSP_INSTALL` set prints two `Passed!` lines; `godot/` builds; `-harness facilities` passes with the plane taxiing under the level-2 bridge without a sweep hit.
