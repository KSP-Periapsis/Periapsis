# Questions for the research agent

Open questions an implementation task could not settle from the specs. Each names the task that is waiting on it.
Answer in the cited spec (or a new observation record) and delete the entry here.

## Drag cubes for parts with two label families (blocks `backlog/deployed-drag-cubes`, census plan 244)

`tests/Periapsis.Data.Tests/DragCubeLabelCensus244Tests.cs` (2026-10-14, 498 part entries in `PartDatabase.cfg`)
finds 11 entries whose cubes mix numeric variant labels with the fairing pair: `0|1|2|Clean|Fairing` (6, e.g. the
largest stock liquid engine) and `0|1|Clean|Fairing` (5). Today `DragCubeLabelChoice.ChooseLabel` returns
`Clean`/`Fairing` and never the variant's cube.

1. Which cube does the reference game fly for such a part: the variant's, the shroud's, or a combination (and how
   combined)? A behavioural observation is enough: drag of one engine, each variant, with and without a part on the
   fairing node.

## Drag cubes driven by runtime state with no decoded meaning (same stub)

2. `ACTIVE_A|ACTIVE_B` (ISRU, orbital scanner) and `ACTIVE_A|ACTIVE_B|DEPLOY_A|DEPLOY_B` (drills, deployed-science
   central station): which module state selects `ACTIVE_A` versus `ACTIVE_B`?
3. `0|50|100` on 7 robotic hinges: are the labels the hinge angle in percent of its range, and is the cube between
   them interpolated? (Periapsis does not actuate robotics yet, so this only matters once it does.)
4. `TypeA`..`TypeI` on the comet and asteroid parts: what picks the type for a given object?

## Old-format part shaders (blocks `backlog/old-format-original-shaders`)

5. `02` §7.2 maps old-format `.mu` shader indices 1–8, 11 and 15 to named shaders only at `[P]`, and 9, 10, 12, 13 have
   no candidate. A shipped-game render of one part per index (or a model carrying the same surface in both formats)
   would settle the mapping; the binding code (`MaterialBuilder.TryBuildOriginal`) is ready once it is settled.
