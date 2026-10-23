# 555 - editor-tools: the grip point leaves the pointer (88 px)

**Problem.** `-harness editor-tools` failed "the grip point of the craft must stay under the pointer, it is 88 px away".

**Diagnosis.** Bisected: the run passes at `2c4974f8` and fails from plan 550 (`b5fbb5a3`), which builds the sandbox room at level 3 (before, tier 1). The failure was the hall clamp, not the grip maths:
at level 3 the layout's floor rule ("highest upward-facing triangle under the interior origin") found a platform 86.4 m above the real floor. The room then came out as 4.4 m above that
"floor", the build anchor (39 m up) and the craft lay above the hall's top, and moving the craft up was clamped. The picture showed the craft in the open sky over the building's roof.

**Change.** `EditorInteriorLayout.FloorSurface` only accepts surfaces at or below the build volume's centre height. Level 1 is unchanged (floor 0.02); level 3's floor is now 2.88 m. The check's failure message also prints the boxes and the hall.

## Outcome
Culprit commit: `b5fbb5a3` (plan 550), exposing the level-3 floor bug that was always there. `editor-tools` passes again; level-3 floor 86.40 m -> 2.88 m; `EditorInteriorLayout` data tests 8 of 8.
