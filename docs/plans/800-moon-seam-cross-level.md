# 800: the moon's seam between a fine and a coarse chunk (follow-up of plan 798)

**Fixes:** nothing new in known-bugs (plan 798 deleted the entry); the owner still saw a seam on the left of plan 798's 10 km picture.

## Problem

Plan 798 made two same-level chunks agree on their shared edge. A fine chunk beside a coarser one still lit the edge differently: at 10 km on the major moon the cross-level
edge vertices differed by 1.65 degrees on average and 7.7 at worst, and the strongest ones lie along the line left of the centre of the picture, (411,166) 6.7, (350,283) 5.9,
(310,378) 3.8, (298,409) 2.5 degrees (new log line `strongest cross-level edge steps on screen`, viewport pixels). The camera is the harness's, at the reported point
(`-look-lat -0.447 -look-lon -105.660`, elevation 4074 m); the HUD of that picture is the landed craft's, not the camera's.
A look with the far relief maps taken in sooner (`relief_fade` 4 to 16 km) was tried and drawn much darker and different: not a fix.

## Fix

The quadtree is 2:1 balanced, so a coarser neighbour is exactly one level up and its vertices are the fine chunk's even ones. Across such an edge the fine chunk takes its edge normals
(even vertices) over twice the step, from the same four points the coarse chunk's one-step difference reads (`VertexNormals(..., coarserEdges)`; the odd ones take the mean of the even ones
beside them). `SampleEdgeRing` now samples two steps outside the edges. The head decides the mask: `TerrainNodes.RefreshEdgeNormals` runs when the drawn set changed, finds the drawn chunks
whose same-level neighbour is not drawn but its parent is, and rebuilds the mesh from its kept data (`ChunkMeshes.Data`), at most 2 per update; the terrain is not settled while any wait.
Test `A_fine_chunk_beside_a_coarser_one_takes_its_edge_normals_over_twice_the_step_and_matches_it` (under 1e-6 rad with the mask, over 0.005 without).
Across a cube face edge the two stencils read different points (the faces' axes differ) and a corner vertex on a flagged and an unflagged edge follows the flagged one: both left as they were.

## Outcome

Cross-level shared edge vertices within 30 km of the point: 183, mean step 1.66 to 0 degrees, worst 7.7 to 0 (60 km: 218 vertices, 2.12 to 0, 11.5 to 0). Same-level edges stay 0.
Pictures at 10 and 20 km, normal quality, `look-6-10000m.png`, `look-6-20000m.png`: before and after at the same spot; the line left of the centre is gone. Harness additions:
`PERIAPSIS_LOOK_PARAM=name=a:b` sets a vec2 uniform; the bodylook log lists where the strongest cross-level steps fall in the picture.
