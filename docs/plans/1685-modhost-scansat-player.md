# 1685: modhost SCANsat as a player uses it (biome map, resource list, scanners, zoom map)

Branch `1685-scansat-player` from `origin/experimental-native-modssupport` (ADR-020, experimental branch only), squashed onto it.
Task doc: `1685-modhost-scansat-player-task.md`. Follows plan 1684's Not done (SCANsat's resource list, its flight main map in biome mode). Plan 1683
(the autopilot) ran in parallel; nothing here touches autopilot code.

## Sources
SCANsat's published source (its biome helpers `SCANUtil.getBiome`/`getBiomeIndex`, `SCAN_UI_MainMap.buildBiomeCache`, `SCANconfigLoader.loadResources`),
the harness's recorded windows, the corpus's resource configs. No decompiled source.

## Design and findings
- **Biome map [C].** SCANsat's `getBiome` asks `BiomeMap.GetAtt` and then looks for the answer in `BiomeMap.Attributes` by reference; no match gives
  null, and the main map's cache read `.mapColor` of it (the 383 `NullReferenceException`s of plan 1684). The stand-in map had no attributes. Now the
  session hands the provider its biome maps (`IExternalModuleProvider.SupplyBiomes`, from `SupplyExternalTerrain`, so the hub and editor get them too):
  per body the biomes in the map's order (name, display text, colour) and an index lookup in the vessel mirror's frame (as the terrain). The stand-in
  `CBAttributeMapSO` gets those attributes and answers `GetAtt` with an entry of them (a point where a mirrored vessel stands keeps that vessel's biome,
  the sim's answer). Test `Scansat_reads_our_biome_map`: Kerbin 11 biomes, 1,260 grid points, 0 null from SCANsat's `getBiome`, 1 differs from our map
  (not traced), 11 biomes met.
- **Resource list [C]; plan 1684's [H] refuted.** SCANsat's list is not read from part modules: it is `ResourceCache`'s planetary distributions
  (PLANETARY/GLOBAL/BIOME_RESOURCE nodes) of bodies that exist. In this corpus the resource pack ships no distributions; the crustal ones are the stock
  Ore and the outer-planets pack's (for its own bodies). On the stock bodies the original lists Ore alone too, so one entry and no drop-down is right.
  With the outer-planets pack's bodies in the copy it lists 8 (Ore, Dirt, Karbonite, MetallicOre, Minerals, Substrate, Uraninite, Water), the
  drop-down opens and a choice repaints the map. Nothing to fix.
- **Scanners and zoom map.** Scanning in flight (coverage grows, saved and loaded) stays covered by `ScansatFlightTests` (plan 1629/1631). The sweep
  opens the zoom map from the big map and from the toolbar and clicks its controls: no SCANsat exception (each "THREW 8" in its rows is the autopilot's
  per-frame target throw counted in the same frame).

## Outcome (2026-11-15)
Window sweep (14 mods, Kerbal X on the pad): 0 SCANsat exceptions (plan 1684: 383 in `buildBiomeCache`); 40,486 total, all autopilot (`ITargetable`
and its windows; plan 1683's area). SCANsat rows: toolbar 6 clicked, main map 11 (6 skipped), big map 21, zoom map 21 (11 skipped, 4 nothing visible),
overlay 6, settings 22 (14 skipped), instruments 1; 0 not taken. `-mods-scansat-windows`: passed, drop-downs and layers as plan 1684, resource drop-down
with 8 choices on the copy with the outer-planets pack.

## Not done
- The autopilot's `ITargetable` throws (plan 1683's area).
- A zoom-map check of its own beyond the sweep's clicks.
