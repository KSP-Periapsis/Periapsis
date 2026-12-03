# Task 1812: KAS rope pulls a resting craft (sim seam)

Implements `1812-kas-rope-pipe.md`, problem 1 only. Problem 2 (telescopic pipe exceptions) is blocked: no KAS 1.12 copy on the machine.

Files:
- `sim/Presentation/DemoFreePlaySession.VesselLinks.cs`: `TryLinkEnd` (a free end in physics, a pad-deck craft as a fixed end, a held craft as a
  movable end by its mass), `StoreLinkEnd` (a held end is written back along the ground), `TryRelativePosition`, `VesselLinkStretchedFor`; `ApplyVesselLinks`
  skips only when both ends are fixed.
- `sim/Presentation/DemoFreePlaySession.cs` (`StepPowered`): a stretched link wakes a rails primary into physics, beside the RCS and atmosphere rule.
- `tests/Periapsis.Sim.Tests/VesselLinkTests.cs`: `RopeFromAPadCraftToAHeldCraft_PullsTheStretchedGapToItsRestLength`.

Done when: the new test passes; it fails on the unmodified sim (checked); the existing `VesselLinkTests` pass; quick tier has all Passed! lines;
`dotnet build --no-incremental` for `Periapsis.sln` and `godot/Periapsis.Godot.csproj` reports no warnings.

Not done: the KAS-driven check (`KasFromDllTests`, `-harness kas-cable`), which needs KAS 1.12 installed; the harness distances over time.
