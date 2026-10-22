# Plan 524: engine ground-box tests after plan 514

Two tests in `EditorAttachParts490Tests` failed on origin/main after plan 514 (reported by the plan 521 agent).

## Cause

Plan 514 made `PartMeshBounds.Build` count only the objects the active variant shows. The Poodle (`liquidEngine2-2_v2`) is a `DoubleBell` by default (bottom node -1.5 m); the -2.68 m bell belongs to its `SingleBell` variant, which now has its own box under `PartExtentKey.Of(key, "SingleBell")`. Before 514 the one box covered both variants, so the stored cube looked stale (stops 1.2 m short) and the tests expected the box to reach -2.68 m. That expectation was wrong for the default variant; the code is right.

## Fix

Test expectations only: the stale-cube list no longer contains the Poodle; the Poodle's default box must reach its bottom node (-1.5 m), and its `SingleBell` variant box must reach -2.68 m.

## Outcome

Full suite with the install: Data 1406 of 1406 passed, Sim 4747 of 4747 passed. No other failure from plans 503-523.
