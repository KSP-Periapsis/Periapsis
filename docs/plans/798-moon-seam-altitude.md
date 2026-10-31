# 798: the major moon's seam seen from altitude (chunk-edge normals)

**Fixes:** the known-bugs entry "Terrain seam on the home body's major moon" (deleted; plan 793 had measured it only at 3 to 400 m).

## Problem

Owner, 2026-10-31, new detail: the camera was about 30 km up. A straight line runs across the ground, one side darker than the other, like a lighting step.

## Diagnosis

`-harness bodylook -look-body 6 -look-lat -0.447 -look-lon -105.660 -look-sun 40 -look-heading 0 -look-heights 10000,20000 -look-pitches 45,45` (the camera at 30 km did not settle in the
harness's 120 s; 10 and 20 km show it) draws straight brightness steps along chunk edges (level 5 chunks are about 10 km wide).

- `PERIAPSIS_LOOK_PARAM=debug_albedo=1` (the colour with no lighting): no step. `relief_on=0` (the far relief maps off): the picture is unchanged. So the step is the mesh normal.
- `TerrainShadingRules.VertexNormals` gave an edge vertex a one-sided difference toward its own chunk, so two chunks sharing an edge computed different normals for the same
  place. Near the ground (3 m vertex spacing) that is 0.15 degrees; at the 10 km level 5 chunks (about 300 m spacing, a cratered moon) it is 2.7 degrees on average and 33 at worst
  (`chunkEdgeNormalSteps`, now also measured over three times the camera height as `farChunkEdgeNormalSteps`).

## Fix

`TerrainChunk.SampleEdgeRing` samples the ground one grid step outside each edge (136 samples, not stored in the chunk cache); `MeshData.EdgeNeighboursLocal` carries them as positions and
`VertexNormals` takes the central difference at an edge too, which the chunk across the edge also gets. `TerrainBuildQueue.BuildNow` passes it. Test:
`Chunks_that_share_an_edge_agree_on_its_normals_with_the_ring_and_do_not_without_it` (less than 1e-6 rad with the ring, over 0.01 without).

## Outcome

Same-level shared edge vertices within 30 km of the point: 561, mean step 2.73 to 0 degrees, worst 32.8 to 0 (60 km: 521 vertices, 2.97 to 0, 22.3 to 0). Edges between levels (a coarse and a
fine mesh of the same ground) 2.86 to 1.65 mean, 20.4 to 7.7 worst; the rest is the two meshes' resolution and is left. Pictures at 10 km, normal quality: before `look-6-10000m` with straight
steps at about x 455 and 820, after none. Harness switches added: `PERIAPSIS_LOOK_PARAM=name=value,...` sets float shader uniforms on the terrain material of a bodylook run.
