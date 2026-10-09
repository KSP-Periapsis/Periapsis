# 088 — task doc: craft launched on the runway start upright

Plan: `docs/plans/088-runway-spawn-attitude.md`. Read it first. Branch `088-runway-spawn-attitude` (already checked out).

Rules: `AGENTS.md`, including "Writing a flight test" and "Axes and handedness" (`docs/23`). Unity scripts are C# 9,
there is no `==` on doubles, and you do not commit.

## Block A — the attitude rule (commit 1)

- [x] Pure static helper: (radialOut, strip direction or null, craft down or null) → `Quat`, as in the plan.
- [x] `tests/Periapsis.Sim.Tests/RunwaySpawnAttitude088Tests.cs`: the four helper cases.

## Block B — wire it in (commit 2)

- [x] Shared static wheel-consensus-down helper; `RebuildContactElements` uses it, with unchanged behaviour.
- [x] The runway branch of `SeedAttitude` uses the helper. Craft down = the consensus only when it is more than 30°
      from body −Z.
- [x] Height: the aft-clearance correction applies on the runway (`CraftSpawn.ToSurface`, `Create`'s
      `radialCorrection`, `TrySpawnCraftOnSurface`). Use the sphere clearance when the wheel override applied.
- [x] Comments that state the old "stack axis horizontal" assumption are corrected in place.
- [x] Session tests; any old runway-attitude tests updated, with the reason given.
- [x] `dotnet test Periapsis.sln` green (report the Sim and Data counts).

## Block C — harness (commit 3)

- [x] `PeriapsisHarness.SettleReport(double seconds, double dt = 0.02)` as in the plan.
- [x] `powershell -File unity/sync-plugins.ps1`.
- [x] Grep the changed `.cs` files for lines that start with `"` (broken string literals).
- [x] Live checks, done by the reviewer.

Stop before committing and report the files changed, the test counts, and anything you were unsure of.
