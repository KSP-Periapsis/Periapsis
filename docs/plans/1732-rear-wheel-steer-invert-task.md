# 1732 task — rear wheel steer invert and symmetry fan-out

Read `docs/plans/1732-rear-wheel-steer-invert.md` first, then `AGENTS.md`.

Files touched:
- `sim/Craft/WheelSteering.cs`: `SteerAxis` (ahead/behind axis), `SpreadAlong`.
- `sim/Craft/CraftSymmetryGroups.cs` (new): symmetry set of each craft part from its `sym` links.
- `sim/Craft/CraftAssembly.cs`: `CraftAssemblyPart.SymmetryGroupId` (last parameter); set from the craft file in `Build`.
- `sim/Craft/EditorAssemblyDraft.cs`, `sim/Craft/BodyFramePartList.cs`, `sim/Physics/DockingMagnet.cs`,
  `sim/Presentation/DemoFreePlaySession.cs`: carry `SymmetryGroupId`; `noseBody` in `RebuildContactElements` is
  `WheelSteerAxis`.
- `sim/Presentation/DemoFreePlaySession.WheelSteering.cs`: `WheelSteerAxis`, `SteeringCounterparts`, `WheelFootAlongNose`
  uses the axis, `SetWheelSteering` fans out to the counterparts.
- `sim/World/World.cs` (`symmetryGroup` key written), `sim/Save/FlightSave.cs` (read).
- `tests/Periapsis.Sim.Tests/RearWheelSteerTests.cs` (new): install-backed, Crater Crawler.

Checks run:
- Regression test fails on `main` before the fix (`ahead 10, behind 0`), passes after.
- `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.
- Plan 228 steering tests (`WheelSteering228Tests`) and `RearWheelSteerTests`: 40 of 40 passed in the filter run.
- Quick tier: see the hand-back below.
- Harness (`wheels` scenario on the Crater Crawler): see the hand-back below.

Do not commit in this task; the merge step commits.
