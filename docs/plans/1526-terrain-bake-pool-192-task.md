# 1526 task: terrain ground-bake pool to 192 layers

Done by the plan's author (one constant).

1. `TerrainBakeSystem.LayerCapacity = 192`; update the doc comment (64 MiB with the snow array's 16 MiB).
2. Check by the plan 1516 and 1524 views that `bakedDrawn == bakeEligible` and `bakeDroppedForLayers == 0` (home badlands 300 m Medium; moon 300 m Low).
3. GPU ms base against branch, repeated; memory from the log line.
4. `docs/00-project-plan.md` line; no `known-bugs.md` entry existed for this.
