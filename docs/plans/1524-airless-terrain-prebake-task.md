# Task 1524: bake the ground of the map-based bodies

Plan: `1524-airless-terrain-prebake.md`.

Done:

1. `data/Geometry/TerrainGroundBake.Airless.cs`: `BakeAirlessChunk` (ground texture: colour without tone, tone without fine noise; crater texture: sun-independent change and the wall direction's east and north parts), a CPU port of `macro_noise`, the two coarse octaves, the biome dressing and `body_look`; a snowy chunk is refused (null).
2. `TerrainShader`: `BakedAirlessShader` (a third program; markers `BAKEHOME` / `BAKEAIR` inside the baked block), the ground read from the bake plus the fine noise and the live sun; `ground_covers` no longer needs the home body (a map-based body skips the colour-map base reads inside 20 km too).
3. `TerrainBakeSystem`: a `ChunkBaker` delegate and an `airless` flag (no shore rule, no snow instance uniform, a refused chunk keeps the full shader until the inputs change); `BodyNodes.MakeAirlessBake` (map mips 5 and 6 once per body); `PERIAPSIS_TERRAIN_BAKE=home` bakes the home body only.
4. `BodyLookCheck`: variant `bake=0|1` (in-process A/B of the baked against the full shader), bake counts in the report.
5. `ModPlugins`: loads the mod assemblies into the context the data assembly is in (under the Godot editor, the harness, the default context cannot find `Periapsis.Data` and every run died at the part catalogue).
6. Tests: `TerrainAirlessBakeTests`.

Not done: coarse octaves per vertex (see the plan: after the bake nothing is left for it to speed up).
