# 086 — task doc: tanks of one stage drain together

Plan: `docs/plans/086-even-same-stage-drain.md`. Read it first. Branch `086-even-same-stage-drain` (already checked out).

Rules: `AGENTS.md`. In particular, Unity scripts are C# 9, there is no `==` on doubles, and you do not commit unless told to.

## Block A — proportional drain (commit 1)

- [x] `ResourceInventory.Drain(string, double, HashSet<int>)`: walk stage groups from highest to lowest; within a
      group drain `min(remaining, groupTotal)` in proportion to each eligible tank's `Amount`; empty the group
      exactly when the take covers it. Eligible = name matches, not `NoFlow`, `Amount > 0`.
- [x] Update the XML docs that say "then list order" for this overload.
- [x] `tests/Periapsis.Sim.Tests/EvenStageDrain086Tests.cs` with the five cases in the plan's Verification.
- [x] `dotnet test Periapsis.sln` green (report the pass counts for Sim and Data).

## Block B — harness (commit 2)

- [x] `PeriapsisHarness.DrainBalanceReport(double seconds, double dt = 0.02)` as in the plan: SAS off, full
      throttle via `SetControls` + `StepSim` (as `BurnReport` does), per-stage LF tank count, amount/max and
      min/max fill fraction, attitude change in degrees and final |angular velocity|, then restore SAS.
- [x] `powershell -File unity/sync-plugins.ps1`.
- [x] Positive compile check: from `Unity_RunCommand`, the harness method must exist (done by the reviewer).
- [x] Grep the changed `.cs` files for lines starting with `"` (broken string literals).

Stop before committing and report: the files changed, the test counts, and anything you were unsure of.
