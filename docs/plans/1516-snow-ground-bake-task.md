# Task 1516: bake snowy terrain chunks too

Plan: `1516-snow-ground-bake.md`.

Done: `TerrainGroundBake.BakeChunk` returns a `BakeResult` (ground at snow cover 0, and for a snowy chunk a 128 x 128 snow texture: ground at cover 1 and the cover's argument); `TerrainBakeSystem` holds the second array and the `bake_snow` instance uniform; the baked shader makes the cover per pixel and mixes. Tests in `TerrainGroundBake501Tests`.

Open: raise or tier the layer capacity (160 layers; the badlands view now wants 166); bake the airless bodies (plan 1502's list); vertex-evaluated coarse octaves.
