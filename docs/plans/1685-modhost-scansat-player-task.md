# 1685 task: modhost SCANsat as a player uses it

Plan: `1685-modhost-scansat-player.md`.

## Blocks
- [x] `IExternalModuleProvider.SupplyBiomes` + `ExternalBiome`; the session supplies them in `SupplyExternalTerrain`.
- [x] Stand-in `CBAttributeMapSO`: attributes from the host's map, `GetAtt` answers an entry of them (`IndexLookup`, `VesselLookup`); `GameHooks.BiomeIndex`.
- [x] Test `ScansatFlightTests.Scansat_reads_our_biome_map`.
- [x] Resource list: cause measured (distributions, not part modules); harness comment corrected.

## Runs
Corpus copy `C:/tmp/mc1685` (install data, Squad, the mods named; outer-planets pack, Kopernicus and MFI added for the resource run), `--max-fps 30`,
`--audio-driver Dummy`, temp saves and settings, `PERIAPSIS_QUALITY=0`.
- `-mods-scansat-windows` (SCANsat): exit 0, passed; stock bodies: resource list 1 (Ore), drop-down hidden; with the outer-planets pack: 8 choices, list
  closed after the choice, map repainted.
- `-mods-window-sweep` (the 14 mods of plan 1684): exit 0; SCANsat exception groups 0; total 40,486, all autopilot.
- `ScansatFlightTests.Scansat_reads_*` (mod corpus): 2/2.
- Quick tier and 0-warning rebuild: see the hand-back.
- Quick tier: ModHost 43/43, Data 1,349/1,349, Sim 6,137/6,138 (1 skipped). `ScansatFlightTests` 4/4 (mod corpus). `--no-incremental`: `Periapsis.sln` and `godot/Periapsis.Godot.csproj` 0 warnings, 0 errors.
