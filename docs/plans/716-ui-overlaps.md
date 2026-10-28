# Plan 716 - UI overlaps: hub pill check, editor tool row at narrow widths

**Problem.** (1) `-harness modes` failed "the pill is centred at the top" at 1280x720 and 1600x900. Cause: the check was stale, not the pill: plan 485 moved the hub's career bar to the top right corner and the check kept asserting a centred pill (a failure since 485 on origin/main). (2) At 1152x648 (and in fact 1280x720) the editor's tool row (Place, Move, Rotate, Re-root, Clear, CoM, CoT, CoL), centred at the top, lay over the craft summary pill (top left) and the career bar (top right): 485 px of row between a 420 px pill and a 453 px bar.

**Change.** (1) `ModesCheck` now asserts the pill sits in the top right corner. (2) `EditorToolStrip` is a flow container that keeps clear of the controls it is given (`Avoid`: the summary pill and career bar): where its one-line width would touch one, it drops below them and sits between the catalogue and the staging column, wrapping to two rows if that is narrower than one line. `career-ui` checks the row overlaps neither pill, the career bar, the staging column, nor (when dropped) the catalogue.

**Outcome.** `career-ui` passes at 1152x648, 1280x720 and 1600x900 (before: fails the new check at 1152x648); `modes` passes at 1280x720 and 1600x900.
