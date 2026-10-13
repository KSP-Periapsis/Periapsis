# facility-biomes.md — Space-centre buildings count as their own biome

**Status:** STUB (2026-10-13, owner request after plan 210).

## Goal

A vessel touching a space-centre building (or standing on the pad or runway) reports that facility as its biome,
instead of the map biome under it (plan 210 reads `Shores` on the pad).

## Known so far

- The biome maps hold no facility sub-locations (`docs/14` §7.22.5). The science result keys name some anyway
  (`KSC`, `LaunchPad`/`Launchpad`, `Runway`), so the original treats them as pseudo-biomes.
- Plan 210's `BiomeLookup` and `DemoFreePlaySession.CurrentBiome` are where an override would sit; facility geometry and
  colliders come from `docs/17` and the space-centre build (plans 036d, 183).
- Open: which facility names exist as pseudo-biomes, and whether "touching" means collider contact or a footprint test.
