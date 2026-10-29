# Task 733 - revert keeps tourists, new flight has no burn

Read `docs/plans/733-revert-tourists-burn-bar.md`. Done in one pass by the planning agent (owner treats known-bugs fixes as approved). Blocks: (1) the roster merge in `UseGameRosterForLaunch`, (2) the manoeuvre and burn reset on a new launch, (3) `Revert733Tests`.

Acceptance: `dotnet test Periapsis.Sim.Tests --filter Revert733Tests` passes and fails without the sim change; `dotnet test Periapsis.sln` two `Passed!` lines; `godot/` builds.
