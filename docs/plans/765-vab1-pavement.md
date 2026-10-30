# Plan 765: the level-1 assembly building's pavement

**Owner report (2026-10-30):** the Vehicle Assembly Building at level 1 of 3 stands on a plain dark-grass hexagon; the original draws asphalt around it.

**Diagnosis (measured, `PERIAPSIS_FACILITY_CENSUS`):** the level-1 prefab holds `grounds/VAB_lev2_groundPlane` (303 vertices, one splat material, mask `vabLvl01GrassMask`, tarmac `ksc_exterior_terrain_asphalt`: all resolved) and the building. Nothing is skipped. The ground mesh has **no second texture set**: the splat shader reads its blend mask at UV2, which was therefore (0, 0) everywhere, so the whole hexagon was grass. Its first set spans u 0.067..0.933, v 0..1, the range every other building's ground has in the second set, so that is the mask coordinate. Levels 2 and 3 carry the second set and were right. Same cause at the crater site's ground (first set 0..1).

**Fix:** `ModelBuilder.AppendSurfaces`: a ground mesh without a second set takes its first set as the mask coordinate, only when that set lies in 0..1 (the tier-3 research buildings tile it far outside).

**Check:** `PERIAPSIS_HOVER_SWEEP=1 PERIAPSIS_SWEEP_ONLY=VehicleAssemblyBuilding PERIAPSIS_FACILITY_TIER=1 -harness hub` before and after; a census of tiers 1 to 3 lists the ground meshes without a second set (`nouv1` lines): only the level-1 assembly ground and the crater.
