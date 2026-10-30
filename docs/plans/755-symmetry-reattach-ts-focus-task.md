# 755 task: symmetry in a re-attached branch, tracking station default focus

1. `sim/Craft/EditorPlacement.cs`: `CommitSubtreeOnto` re-forms the branch's inner groups; `CommitSymmetryCopies` leaves those descendants out of its layer step.
2. `godot/Scripts/Tracking/TrackingStationController.cs`: `_lastKey`/`_lastBody`, `Enter` and the refresh fallback open on the last focus, else the home body.
3. Tests: `tests/Periapsis.Sim.Tests/BranchSymmetryReattach755Tests.cs`; harness `Editor/EditorCheck.Reattach755.cs` (`-sym633 reattach`), `Tracking/TrackingCheck.cs`.
4. `docs/plans/known-bugs.md` (two entries deleted), `docs/00-project-plan.md` item 139.
5. Acceptance: `dotnet build godot/Periapsis.Godot.csproj` 0 warnings, the two harness checks, `dotnet test Periapsis.sln` two `Passed!` lines.
