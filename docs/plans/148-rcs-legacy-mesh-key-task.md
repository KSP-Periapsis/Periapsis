# 148 task — RCS legacy `mesh` key

Read `docs/plans/148-rcs-legacy-mesh-key.md` first. Do not commit.

## Block 1 — data
- [x] `PartDefinition.ConfigDirectory` (`string? { get; internal set; }` or a constructor-free setter; keep the public
      constructor signature unchanged).
- [x] `PartCatalogue.FromDirectory` sets it from the `.cfg` path (thread the path into `Collect`).
- [x] `RcsData.BuildByPartName`: `mesh` fallback → absolute path from `ConfigDirectory` (+ `.mu` if no extension).
- [x] `TryResolveDirections` / `TryResolvePositions`: if `Path.IsPathRooted(modelPath)` use it as-is.
- [x] Tests in `tests/Periapsis.Data.Tests/RcsDataTests.cs` as listed in the plan (corpus test via `KspCorpus.InstallRoot`,
      skip when null). Print the resolved direction count for the three parts.

## Block 2 — harness
- [x] `PeriapsisHarness.DescribeRcsThrusters()` in `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs`, using
      `session.LastRcsThrusters` (`FlightControls.RcsThruster`: `ComRelativePosition`, `ThrustNewtons`, `Direction`;
      zero direction = OMNI). If `LastRcsThrusters` is null before the first step, say so.
- [x] Add a row for it in `docs/TESTING.md`'s harness table.

## Block 3 — wrap up
- [x] `dotnet test Periapsis.sln` green; `powershell -File unity/sync-plugins.ps1`.
