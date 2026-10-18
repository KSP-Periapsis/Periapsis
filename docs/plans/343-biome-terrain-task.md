# 343 task: biome-based terrain and biome readout

Read `docs/plans/343-biome-terrain.md` for the design, the measurements and the pictures. Context files: `data/Scene/BiomeMapAsset.cs`, `data/Scene/BiomeCatalogue.cs`, `data/Geometry/EquirectMap.cs`, `data/Geometry/TerrainShadingRules.cs`, `godot/Scripts/TerrainShader.cs`, `godot/Scripts/BodyNodes.cs`, `godot/Scripts/BodyLookCheck.cs`, `godot/Scripts/Ui/FlightReadouts.cs`, `docs/14-planetary-scene-data.md` section 7.22.

Done (2026-10-18):

- Blend lookup (`BiomeBlend`, `BiomeCatalogue.LookupBlend`), biome-to-surface table (`BiomeSurfaceRules`), baked images (`BiomeSurfaceImages`), with unit tests (`BiomeBlend343Tests`) and install tests (`BiomeOrientation343Tests`: orientation against the elevation sampler, blend over all 15 maps, table coverage of all 145 names).
- Terrain shader: three biome textures, border meander, family shares, soil colour or tint, tone, crater and slope multipliers; `biome_on` switch. `BodyNodes` bakes once per body per run.
- HUD `BIOME` row under the coordinates (`HudText.BiomeValue`, `HudBiome343Tests`); tracking station info already had the `Biome` line (plan 334) and keeps it.
- Harness: `bodylook` `-look-lat/-look-lon/-look-sun/-look-biomes/-look-tag`; `tour` `-tour-ab-only`, `-tour-quality`, a `biome dressing off` switch.

Not done: biomes are not used by the sim (resource abundance and science already read them through `BiomeLookup`); no per-biome scatter, no per-biome water colour; the table's numbers are tuned by eye on the home body and the large moon only; other bodies have only the word rules. The Unity head is frozen and has none of this.
