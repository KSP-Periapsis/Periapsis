# 759 task — Review the test suite

Implement `759-test-suite-review.md` one slice at a time, only after the owner has answered its open questions and approved the slice. Until then the plan is all there is.

## Per slice
1. Work in a worktree on origin/main; set `PERIAPSIS_KSP_INSTALL` to the install root.
2. Slice 0: add the timing script (`.ps1` plus `.sh`, with licence header), run both projects with the trx logger, put the 100 slowest tests, per-class totals, test counts and wall times into the plan's Outcome.
3. Slice 1: add the shared read-only install fixture and move the heavy classes to it. No test removed.
4. Other slices: apply the plan's criteria to the area's files. Write a ledger entry for every changed file (kept, merged, deleted, rewritten, cheapened; the covering test for each deletion). Never delete a test that names a fixed bug without a named covering test.
5. Targeted tests while working; at completion `dotnet test Periapsis.sln` prints two `Passed!` lines with the install set.
6. Report counts and wall time before/after, coverage delta, the ledger. Stop before commit.

## Acceptance
- Test cases and wall time at or below the slice's share of the target; coverage not down more than 0.5 points; no covered-method loss except listed.
- Every removed test is in a ledger with its cover.
- Slice 10: no test returns early silently for a missing file.
