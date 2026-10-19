# deployed-drag-cubes.md - Drag follows deployment state (one label set left)

**Status:** MOSTLY DONE. Plans 050, 111, 125, 193, 208, 209 and 396 drive every drag-cube label family but one. Left open:
comet and asteroid `TypeA`..`TypeI` (2 part entries, 9 labels, the size classes). Periapsis has no asteroid or comet vessels,
so nothing picks the label; it becomes plannable when they exist. See `questions.md` item 4.

Picked up from `known-bugs.md` (drag-cube label ignored deployment state, design gap 048). Plan 396 closed the rest:
`ACTIVE_*` cubes (equal area to `DEPLOY_*`, no effect), robotic servos (`0|50|100`, position in percent of travel) and the
variant-plus-fairing parts.
