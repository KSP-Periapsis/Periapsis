# 115 task — wheels and legs ride building roofs

Read `docs/plans/115-wheels-on-facility-roofs.md` and `AGENTS.md` (C# 9 in `unity/`, no raw newline inside a string
literal, "Review the seams").

Read:
- `unity/Assets/Periapsis/Scripts/VesselCollisionProbe.cs` (whole).
- `unity/Assets/Periapsis/Scripts/SpaceCenter/FacilityCollisionBuilder.cs` (`IsGroundSurface` and its tagging).
- `sim/Physics/GroundProbe.cs` (`PreferredGroundProbe`, `BoundedPlaneGroundProbe`, `CombinedGroundProbe`).
- In `sim/Presentation/DemoFreePlaySession.cs`: `ReportSupportingSurface`, `ConsumePendingFacilityContacts`,
  `ReportContactSurfaceHits`, `SiteSurfaceProbes`, where hull points get their ground probe, and the drivable /
  landed gates.
- Plans 044, 068, 069 and 105 (Solution and Outcome only).

## Block 1 — sim

1. Write down, in your report, the exact path that makes a craft "resting on a facility" and why the wheels then
   carry nothing.
2. The session takes a reported **roof plane**: point, normal, and the collider name. That is the hit a wheel or the
   support cast found on a non-ground facility collider. While it is current (same max-age rule as
   `_siteSurfaceHits`), it is ground:
   - wheel and leg elements use it per element, as the site surface hits are used now;
   - hull points get it as a preferred bounded plane over the terrain;
   - the facility rigid rest yields when any wheel or leg is in contact.

   Keep the plan 044 rigid rest for craft with no wheel or leg contact.
3. Sim tests:
   - A wheeled toy craft with a roof plane 20 m above the terrain stands on its wheels, load ≈ weight, and drives
     forward.
   - Without the roof report it falls.
   - Hull points use the roof plane.
   - A craft with no wheels on a roof still rests rigidly.

## Block 2 — Unity probe

4. `TryNearestGroundHit` accepts any up-facing facility hit.
5. Collect the colliders the wheel rays hit that are not ground-tagged (roofs). For those colliders this frame:
   - the sweep skips them;
   - `QuerySupportSurface` does not report them as a resting surface.

   Report the roof plane to the session (the new method from step 2).
6. Offline compile: run `powershell -File unity/sync-plugins.ps1`, then `dotnet build` the scratch project at
   `<scratchpad>\unitycheck\unitycheck.csproj`.
   `dotnet test Periapsis.sln` must be green.

Do not commit and do not open the Unity Editor. The reviewer runs the live checks.

## Acceptance

- [x] Rest path explained; roof plane in the session; sim tests
- [x] Probe changes; offline compile 0 errors; `dotnet test` green
- [x] Live: rover on MissionControl loaded 10/10, drives, falls off the edge; runway unchanged (reviewer)
