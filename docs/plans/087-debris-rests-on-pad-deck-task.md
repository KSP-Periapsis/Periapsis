# 087 — task doc: dropped pieces rest on the pad deck

Plan: `docs/plans/087-debris-rests-on-pad-deck.md`. Read it first. Branch `087-debris-rests-on-pad-deck` (already checked out).

Rules: `AGENTS.md`, especially "Writing a flight test". Unity scripts are C# 9, there is no `==` on doubles, and you do not commit.

## Block A — one surface rule for pieces (commit 1)

- [x] Footprint test by (position, UT, body id); `IsInPadFootprint(PhysicsState)` becomes a wrapper.
- [x] Debris surface helper: terrain contact, raised to `PadBodyFixedPosition.Magnitude` inside the footprint. Does not
      require `SpawnedOnPad`, only a resolved pad position. Document it.
- [x] `SurfaceRadiusUnder` returns the helper's value.
- [x] `HoldPieceOnSurface` starts from the helper.
- [x] `tests/Periapsis.Sim.Tests/DebrisPadDeck087Tests.cs`: the three cases in the plan's Verification.
- [x] `dotnet test Periapsis.sln` green (report the Sim and Data counts).

## Block B — diagnostic and harness (commit 2)

- [x] `DemoFreePlaySession.DescribeVesselRest()` as in the plan.
- [x] `PeriapsisHarness.DescribeVesselRest()` returning it.
- [x] `powershell -File unity/sync-plugins.ps1`.
- [x] Grep the changed `.cs` files for lines that start with `"` (broken string literals).
- [x] Positive compile check in the Editor (reviewer).

Stop before committing and report the files changed, the test counts, and anything you were unsure of.
