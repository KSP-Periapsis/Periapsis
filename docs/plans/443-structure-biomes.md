# 443-structure-biomes.md - Structure biomes of the assembly building and the hangar follow the building's level

**Status:** IMPLEMENTED (2026-10-20), branch `443-structure-biomes`. Shared `sim/` only (the Godot head needs no change: the world it builds is the current level's prefab). Follows plans 343 (biomes), 417 (facilities), 423 (the open item "structure biomes by level").

## Goal

A vessel touching a part of the assembly building (VAB) or the spaceplane hangar (SPH) reports that structure as its biome, and which structures exist depends on the building's level. Science situations (`ScienceSubjects`, key = the name without spaces) therefore name the right structure for the current level.

## Source

`[P]` the owner-approved wiki notes: VAB level 1 has the VAB hex area and the VAB Main Building; level 2 adds the VAB South Complex; level 3 removes the South Complex and adds VAB Tanks, VAB Round Tank and VAB Pod Memorial. SPH level 1 has the SPH hex area and the SPH Main Building; level 2 is unchanged; level 3 adds SPH Tanks, SPH Round Tank and SPH Water Tower.

## Names and mapping

- The display names are the install's own biome names: each is a value in the localization dictionary (`#autoLOC_6002105` to `6002123`), read at runtime by the install-backed test `Every_structure_name_is_a_biome_name_in_the_install_dictionary`. Nothing is copied into the repo as content; the strings are data literals a lookup must match.
- Which collider is which structure comes from the tier prefabs (docs/17 section 8): a structure is a child of the prefab root. A census of `VABLevel1/2/4` and `SPHLevel1/2/3` gave: VAB `VAB2`/`VAB3`/`mainBuilding` (main building), `SouthComplex` (level 2 only), `Tank`, `ksp_pad_cylTank`, `Pod Memorial` (level 3 only), `grounds` and the ground collider (hex area); SPH `Building`/`mainBuilding` (main building), `Tank`, `ksp_pad_cylTank`, `ksp_pad_waterTower` (level 3 only), `Ground` and the ground collider (hex area). The level 2 hangar has an extra `Tower` child that the notes do not list, so it is read as part of the main building `[P]`. A child that names no structure belongs to the hex area.
- The tier prefab the heads build already differs by level, so the world holds exactly the structures of the level. The session also filters a reported name by the building's current level (sandbox and science: every structure at level 3), which guards a report made across an upgrade.

## File changes

`sim/Bodies/FacilityStructures.cs` (new: the table, the child-name mapping, the level rule), `sim/Collision/CollisionShape.cs`, `FacilityCollisionWorld.cs`, `FacilityCollisionWorldBuilder.cs` (a shape carries its structure), `FacilityContactProbe.cs` (reports the structure, else the facility), `sim/Presentation/DemoFreePlaySession.Biome.cs` (level filter), tests `FacilityStructures443Tests`, plan 423's open item.

## Verification

`FacilityStructures443Tests` (66 with plan 213's; Data 1375 and Sim 4315 pass, the Sim run without the install; an install-backed full Sim run stalled in an unrelated test on this machine, the new install-backed test passed alone): the structures per building and level, the child-name mapping, synthetic tier prefabs built into a world give exactly the level's structures, the session reports (or refuses) each structure by level with its key, an upgrade drops the south complex, sandbox shows level 3, and the install's dictionary holds every name. Not driven live in the Godot harness: no new head code.
