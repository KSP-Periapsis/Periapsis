# Plan 629: tier a end to end, and the expansions' definition files (phase 3 of plan 623)

**Branch:** `629-mods-tier-a`

## Problem

Plan 625 put every `GameData` folder on one config database; whether a third-party part then spawns and flies was open. Separately, the single-file
catalogues (experiments, traits, contracts, dictionary) skipped `SquadExpansion/` (plan 625, "one rule to know").

## Change

- **Task A (owner, 2026-10-24: read the expansions).** `ConfigDatabase.CatalogueFiles` takes every parsed file. The expansion adds, over the base files:
  38 experiment definitions (4 deployed-science ones and 34 rock-sample ones; 18 -> 56), 3 contract types (`ROCScienceArm`, `ROCScienceRetrieval`,
  `DeployedScience`; 19 -> 22), 720 localization keys (12034 base keys, 4 redefined by the expansion), and two trait nodes that name `Engineer` and
  `Scientist` again with a new effect each: `TraitCatalogue` now adds a second definition's effects to the first (4 traits, Engineer and Scientist one
  effect longer), where listing them twice would have left the effects unreachable. Tech tree, strategies, agencies: nothing added. Degrading: no module
  of the part catalogue names any of the 38 experiments (0 carried), so none is offered; the robot-arm scanners and EVA suits name `ROCScience`, which
  no definition has, so that module is hidden as before (every reader looks the id up and skips on null). Tests: `ConfigDatabase625Tests` compares the
  base file against the database as a prefix and lists the additions; `Science404Tests` (56, and `deployedWeatherReport` also needs an atmosphere),
  `Contracts421Tests` (22).
- **Model and texture paths.** `PartAssetResolver` (`data/Parts`): a model's texture is looked up beside the model (with the part's `texture = old, new`
  overrides), then as a `GameData` URL, then by file name (own top folder first, else the only one; ambiguity stays unresolved), over `.dds .png .tga .jpg
  .jpeg .mbm`; for models outside `Squad/` and `SquadExpansion/` only, so stock results cannot change. `TextureCache` (Godot) goes through it, decodes
  JPEG, and counts unresolved references (`UnresolvedCount`). `LadderData.ModelPathOf` (ladders, hatches, mesh boxes, computed cubes) falls back to
  `PartModelPathResolver` when the config's own path is not a file, so the readers find what the heads draw. `docs/03` section 3.1.2.
- **Old-format material index 14.** Three models of Mk2Expansion (the lift fans and the turboprop) use an index the stock install never does and failed to
  parse (a placeholder box in the part). Payload 40 bytes, decoded values (0.5, 0.5, 0.5, 0.5) and 1; name `[H]`. `docs/02` section 7.2.
- **Computed drag cube `[H]`** (`ComputedDragCube`, `docs/09` section 1.5.1): for a part of a third-party folder with neither a stored nor an inline cube.
  Silhouette areas by orthographic drawing, Newtonian coefficient fitted to the stock cubes. `BootstrapData` adds them after reading `PartDatabase.cfg`.
- **Mod resources and tech nodes** needed no code: the resource catalogue holds CommunityResourcePack's 170 definitions (plan 625); a part's `TechRequired`
  is looked up in the tree like a stock part's (`PartAvailability`), and all 139 mod parts name a node the tree has.
- **Harness.** `-harness editor-part-mods` (`EditorCheck.PartMods.cs`; `-mods-parts <n>` limits the cycle): every third-party part through the real
  editor (listed under its category, a pick places it as the root, its model is built and is not the placeholder, texture references unresolved), then a
  five-part stack of the pack's own tanks built with the normal snaps, launched, and its nodes checked for placeholders. Tests on the modded copy:
  `ModAssets629Tests` (Data), `ModParts629Tests` (Sim; each of the 48 tanks alone on the pad for four seconds).

## Outcome

Modded copy (`KSP-modtest`, read-only, `-install` / `PERIAPSIS_KSP_INSTALL`):

| | FuelTanksPlus | Mk2Expansion |
|---|---|---|
| parts in the catalogue | 48 | 91 (93 `PART` nodes, 2 lose a name clash) |
| listed in the editor | 48 | 82 (9 are category none) |
| picked and placed as a root | 48 | 91 |
| model built (not the placeholder) | 48 | 91 (88 before index 14) |
| texture references / unresolved | 119 / 0 | 237 / 0 |
| shaders not the install's | 0 | 0 |
| resources unknown / tech node unknown | 0 / 0 | 0 / 0 |
| drag cube: stored / inline / computed | 0 / 17 / 31 | 0 / 13 / 78 |
| alone on the pad, four seconds | 48 of 48 held | not run (phase 7) |
| parts with a B9 switch module (inert) | 0 | 19 |

`harness-editor-part-mods.json`: 139 parts cycled, `missingAssets` 0, the five-part stack launched landed with 5 nodes and no placeholder (12,432 kg). Run at low
quality (72 s) and at full quality (65 s). (Correction, plan 637: the light-blue tank in that first picture was the hover highlight on the part under the cursor, not a texture fault.) Picture: a FuelTanksPlus stack on the pad (`editor-part-mods-pad.png`, kept out of the repo).

Computed cubes against the stock cubes (293 parts, 820 axis pairs): area ratio median 1.001, within 10 % on 761; coefficient mean error 0.085 (the stock
mean 0.804, computed 0.799). The coefficients are a rough match; the areas are close.

Open: Mk2Expansion's B9 modules (phase 7), multi-`MODEL` parts (none in these two packs), a mod's own shader bundles (none here), patches (phases 4 and 5: the 253
patch nodes are still not applied, so the packs' tech and category patches are not seen).
