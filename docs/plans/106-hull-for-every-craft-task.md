# 106 task — every craft rests on its hull

Read `docs/plans/106-hull-for-every-craft.md`, `docs/plans/105-hull-ground-contact.md` (Outcome) and `AGENTS.md`
("Writing a flight test"; "Landed attitude needs a spinning body").

Read: `sim/Presentation/DemoFreePlaySession.cs` `RebuildContactElements`, `RefreshHullPoints`, `HasContactPath`,
`IsGroundContactVessel` and every reader of it (grep, including `unity/`), `TryApplyGroundContact`, the legacy branch
of the surface hold after it; `tests/Periapsis.Sim.Tests/HullContact105Tests.cs` (session test to copy).

## Block 1

1. `RebuildContactElements`: when there are no wheel/leg parts, build empty element/state arrays and still call
   `RefreshHullPoints`, so `HasContactPath` is true whenever a hull exists. Nothing else about elements changes.
2. Audit every `IsGroundContactVessel` / `HasContactPath` / `_contactElements` reader for a hull-only craft (zero
   elements): drivable, rover view, facility sphere shrink, readouts. Fix any that assume an element exists; list each
   reader and what you decided in the report.
3. Session test (new file `HullEveryCraft106Tests.cs`): the plan's tilted capsule case; and a hull-only craft spawned on
   a pad deck with `spawnOnPad: true` stays upright and still for 10 s (moves < 0.05 m).
4. `dotnet test Periapsis.sln` green (report any existing test whose numbers moved, and why);
   `powershell -File unity/sync-plugins.ps1`; offline compile with the scratch csproj
   (`<scratchpad>\unitycheck\unitycheck.csproj`).

Do not commit; do not open the Unity Editor.

## Acceptance

- [x] Hull for every craft with part extents; reader audit in the report
- [x] Tests pass; `dotnet test` green; offline compile 0 errors
- [x] Live checks (reviewer)
