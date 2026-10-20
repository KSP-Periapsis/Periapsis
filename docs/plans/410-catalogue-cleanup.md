# 410-catalogue-cleanup.md - Part categories and hidden parts, a launch clamp tower of repeated lattice sections

**Status:** DONE (2026-10-20). Shared `data/`, `sim/` rules and the Godot head (Unity frozen, ADR-017). **Branch:** `410-catalogue-cleanup`. Builds on plans 317 (parts grid), 407 (tech tree), 290/329/378 (clamps).

## Goal

The editor's parts grid lists only what the original lists, each part under its right category (no "Other" section), and a launch clamp's tower is the model's lattice section repeated down to the ground instead of one lattice stretched.

## Problem

1. 483 listed parts, 44 of them in "Other": 22 robotics parts (category `Robotics` unknown to the mapping) and 22 parts the original never lists (category `none`, `TechHidden = True`, or no category: the flag and 8 crew figures, plus two asteroid/comet bodies).
2. `LaunchClampNodes.Unfold` scaled the truss node along its length (plans 264, 378): a 32 m drop stretched the 2.54 m lattice 12.6 times (plan 329 saw the stretched trusses).

## Solution

**Categories and hiding** (`data/Parts`). `PartDefinition.TechHidden` and `HiddenFromCatalogue` (TechHidden, category `none`, `-1` or missing). `PartCatalogue.ListedParts` leaves such parts out, as it already leaves zDeprecated ones; they still resolve by name (`TryGet`), so a craft that names them loads. `Robotics` joins `PartCatalogueQuery.FixedCategories` (after Control); `CategoryGlyphs` maps it to the install's own `robotics` / `robotics_selected` textures (present in `sharedassets6.assets`). The tech tree's part lists (`TechRules.PartsOf`, counts, `TechNodeHidden`) read `ListedParts`, so they follow with no change; no node loses all its parts (census: `basicRocketry` 4 to 3, `generalRocketry` 4 to 3, `basicScience` 8 to 7, `electrics` 11 to 9, `advConstruction` 25 to 24, `commandModules` 6 to 5, `heavierRocketry` 7 to 6, `precisionEngineering` 9 to 8, `precisionPropulsion` 9 to 8, `fieldScience` 7 to 6; the two `hideEmpty` leaves are still empty). No part in the install is debug or test (name/title scan: none), and none with a valid category carries `TechHidden`.

**Clamp tower** (`sim/Presentation/LaunchClampRule`, `godot/Scripts/LaunchClampNodes`). The model's tower is separate pieces: `obj_girdercap` (0.6 m cap under the head), `obj_girder` whose child `obj_girder_mesh` is one 2.54 m section (UV v 0.016 to 0.987, the `truss` texture made to repeat) and `obj_ground` (the anchor). The tower is now `TowerSectionCount(drop)` = nearest whole number of sections (at least 1) copies of the girder mesh stacked one section length apart below the head, each scaled by the same small `TowerSectionScale` (0.5 to 1.5 for one section, 0.75 to 1.25 for two, closer to 1 for more) so the last one ends on the ground. Editor (plan 378's unfold) and flight share the code.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Parts/PartDefinition.cs`, `PartCatalogue.cs`, `PartCatalogueQuery.cs` | Modify | Hidden rule, Robotics |
| `godot/Scripts/Ui/CategoryGlyphs.cs` | Modify | Robotics glyph |
| `sim/Presentation/LaunchClampRule.cs`, `godot/Scripts/LaunchClampNodes.cs` | Modify | Repeated sections |
| tests | Modify | `PartCatalogueQueryTests`, `PartCatalogueTests`, `PartPoseRulesTests`, Tech407 |

## Verification

Data and Sim tests (see Outcome); harness `editor-stack` and `site -site pad` for the Kerbal X and the Ariane 5, before and after.

## Outcome

- **Catalogue:** 516 parts, listed 483 to 461; "Other" gone (it held 44: 22 robotics and 22 parts the original hides); Robotics 22 parts. Hidden (all still resolve by name): `flag`, the 8 `kerbalEVA*` figures (no category); `liquidEngine`, `liquidEngine2`, `smallRadialEngine`, `HighGainAntenna5`, `mk2LanderCabin`, `probeCoreHex`, `rocketNoseCone_v2`, `roverBody`, `Size2LFB`, `spotLight1`, `spotLight2` (category `none`, `TechHidden`); `PotatoRoid`, `PotatoComet` (category `none`). No debug or test part exists in the install. Tech node part counts fall as listed above; no node became empty.
- **Clamps:** `editor-stack` (fresh `-saves` each run): the towers' lowest point above the floor, Kerbal X 0.005 m (3 clamps, head 38.9 m); Ariane 5 0.006 / 0.005 / 0.005 m (heads 51.0 / 33.9 / 33.9 m); before (same build, `PERIAPSIS_CLAMP_STRETCH=1`, the old single stretched lattice) the Ariane read 0.11 / 0.074 / 0.074 m. Pictures: the Kerbal X `editor-stack-Kerbal-X-clamps.png` shows streaks before, a repeated truss after. Pad pictures (`site -site pad`, `PERIAPSIS_SITE_CLOSE=clamp`) show no visible difference since the pad drop is 4 to 5 m (2 sections against a x1.7 stretch) and the HUD covers the base.
- **Tests:** `dotnet test Periapsis.sln` (install set): Data 1334 passed, Sim 3695 passed. New: hidden/Robotics tests, an install census test, a clamp section rule test.
- The harness switch `PERIAPSIS_CLAMP_STRETCH=1` draws the old tower for comparison.
