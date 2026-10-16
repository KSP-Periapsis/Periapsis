# 306 - SPH floor height after the decal extractor change

Regression: the Godot `editor-gizmo` scenario failed with "Sph: floor height must be 0.08, got 0.100".

**Cause.** Plan 287 stopped the facility extractor skipping objects named "decal". The hangar interior has a flat decal lying
about 2 cm above the floor; `EditorInteriorLayout.FloorSurface` (highest upward-facing triangle under the origin) now found
it, so the floor read 0.10 instead of the Unity editor's 0.08 (and the shift, anchor and light compensation moved with it).

**Fix.** A decal is an overlay, never the surface it lies on: `EditorInteriorLayout.IsDecal` and `FloorSurface` skips such nodes
(the room's bounds are unchanged). Test: a "floorDecal" quad 0.1 above the floor in `EditorInteriorLayoutTests.Room` (the floor
test and the light-compensation test failed before, pass after).

**Verified.** Godot `editor-gizmo`, `editor`, `site`, `hub` exit 0 (floor 0.08 again). `dotnet test Periapsis.sln`: Data 1000, Sim 2811 passed.
Unity: only a new public static method in `data/`, no Unity script touched; Data builds for netstandard2.1 (no offline Unity compile needed).
