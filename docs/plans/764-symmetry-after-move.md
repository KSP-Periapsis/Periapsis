# Plan 764: symmetry copies after a branch is moved

**Owner bug (2026-10-30).** Part A with Radial 2x, part B with Radial 2x on A, pick up one A (its B comes along) and put it down: a part then placed with symmetry on B lands on the wrong part, because B and its twin are no longer one symmetry set.

**Cause.** `EditorPlacement.CommitSymmetryCopies` forms "the same descendant on every copy" as a set, but skipped every descendant that already had a group id (plan 755: such a group is re-made inside the branch by `CommitSubtreeOnto`). A pick-up removes the twin A and its B, so B's old group has ONE member inside the branch: `CommitSubtreeOnto` makes no group (needs two) and the skip left B and its twin B' ungrouped. A grouped parent is what `EditorSymmetryCopies.Collect` reads to find counterparts.

**Fix.** Skip only a descendant whose old group has two or more members inside the branch. Every other descendant is grouped across the copies by its position in the branch, so each member's counterpart is the same part on the other side (Radial 2x, Mirror 2x/4x/8x).

**Tests.** `BranchSymmetryMove764Tests` (Radial 2x; Mirror 2x, 4x, 8x; fails before). Harness `-harness editor-fixes -p764 1` with real clicks (fails before, passes after). Quick tier green.
