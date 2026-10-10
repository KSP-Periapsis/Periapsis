# 149 task — hull points on roofs

Read `docs/plans/149-hull-points-on-roofs.md`, `AGENTS.md`, and plans 115/116 for context. Do not commit.

## Block 1 — sim
- [x] `GroundContactDynamics.Step(..., IGroundProbe?[]? hullProbes = null)`; `CastHullPlanes` per-point probe.
- [x] Two sim tests from the plan (`tests/Periapsis.Sim.Tests/`), plus the no-regression equivalence test.
- [x] Session: `HullPointsVesselFrame`, `ReportHullSurfaceHits`, `HullSurfaceProbes`, the "on a roof" gate change,
      pass `hullProbes` into `Step`. A diagnostic `HullRoofHitCount` (current hits on non-ground colliders).
## Block 2 — Unity probe + harness
- [x] `VesselCollisionProbe`: per-hull-point casts, `_roofColliders`, `ReportHullSurfaceHits`.
- [x] `DescribeSiteSurfaces()` (harness) prints the hull hits (count, sources).
## Block 3 — wrap
- [x] `dotnet test Periapsis.sln` green, `powershell -File unity/sync-plugins.ps1`.
