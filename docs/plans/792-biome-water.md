# 792 - Water in every home biome (check)

**Fixes:** known-bugs entry "Splashed down in every home biome: unchecked in our terrain" (deleted).

## Problem

A field-research contract asked for a result splashed down in the home body's deserts. Owner claim: every home biome can
be splashed in the original (rivers, lakes). Unchecked: does our terrain give water in every home biome?

## Outcome

`BiomeWaterTests` (install tier) samples the home body on a 0.1 degree grid (6,480,000 cell centres, 3,600 x 1,800),
takes our full terrain height (`BodyElevationCatalog.Sampler`: map, detail, decals, ice-shelf floor, sea-level correction)
and the biome at the same latitude/longitude, and counts per biome the points below 0 m. Confidence `[P]` (our
sampler's heights, not a shipped-game reading).

| Biome | Points | Below sea level | Share |
|---|---:|---:|---:|
| Water | 2,683,990 | 2,683,988 | 100.000 % |
| Grasslands | 1,417,014 | 2,773 | 0.196 % |
| Highlands | 514,081 | 5 | 0.001 % |
| Shores | 276,854 | 226,081 | 81.661 % |
| Mountains | 213,710 | 57 | 0.027 % |
| Deserts | 98,737 | 29 | 0.029 % |
| Badlands | 53,448 | 265 | 0.496 % |
| Tundra | 84,870 | 7,153 | 8.428 % |
| Ice Caps | 205,352 | 3,000 | 1.461 % |
| Northern Ice Shelf | 396,361 | 1,616 | 0.408 % |
| Southern Ice Shelf | 535,583 | 2,150 | 0.401 % |

Every one of the 11 biomes has points below sea level (11 of 11), the thinnest being Highlands (5 of 514,081). No
generator change is needed: the contract for splashed down in deserts is reachable in our terrain (29 wet points of
98,737). The test asserts no biome with points is dry. The generator's rule stays "home body, splashed situation, any
biome of the map"; no external list is read.
