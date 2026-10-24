# Plan 625: one config database over GameData (phase 2 of plan 623)

**Branch:** `625-mods-config-db`

## Problem

Plan 623 wants third-party folders under `GameData` to be read like stock. Before this plan every catalogue read its own fixed file
(`Squad/Resources/TechTree.cfg`, `ScienceDefs.cfg`, `Squad/Experience/Traits.cfg`, the contract, agent, strategy and dictionary files, a
`Squad/Sounds` audio fallback), and parts, resource densities, unit costs and abundance each walked and parsed all of `GameData`
again on their own. A mod's definitions in any other file were never seen.

## Change

- `ConfigDatabase` (`data/Content/ConfigDatabase.cs`): every `*.cfg` under `GameData`, parsed once (files in parallel), in '/'-normalised
  ordinal-ignore-case path order. Each file is a `ConfigDbFile` (relative path, folder, tree or parse error, `zDeprecated` and
  `SquadExpansion` flags); every node of every file carries `ConfigNode.SourceFile` (`Squad/Resources/TechTree.cfg`). A file that does not
  parse is recorded, never fatal. `ConfigDatabase.ForInstall(root)` builds it once per install and shares it; it is read again when a cfg file
  is added, removed or changed (name, length, time signature), so tests that rewrite fixtures stay correct.
- Catalogues read from it (`FromDatabase(db)`; the old `FromInstall` calls and `FromDirectory` now go through it): parts
  (`PartCatalogue.FromDatabase`, same order, deprecated trees last, first name wins), resource densities and unit costs, resource abundance,
  experiments, tech tree, crew traits, contracts, agencies and construction parts, strategies and departments, the localization dictionary
  (every `Localization` node of every file, merged, a later key replaces an earlier one). The `RelativePath` constants and the
  `Squad/Localization/dictionary.cfg` paths are gone. The audio fallback looks for `<folder>/Sounds/<name>` in the stock folders first,
  then every other `GameData` folder.
- `BootstrapData` builds the database as its first task and the part, resource, abundance, localization and definition reads wait for it
  instead of each parsing `GameData` again. The boot log gets one line: cfg files, files that failed, patch nodes stored unapplied.
- Patch operator nodes (`@PART[...]` and the other operators) are stored as they are in the database (`PatchNodes`) and counted. They are not
  applied and are not `PART` nodes.

### One rule to know

The single-file catalogues (experiments, tech tree, traits, contracts, agencies, strategies, dictionary) read every folder except
`SquadExpansion/` (`ConfigDatabase.CatalogueFiles`). Before this plan they read only the base `Squad` file, so the expansion's own
`ScienceDefs.cfg`, `Traits.cfg`, `contracts.cfg` and `dictionary.cfg` were never read; reading them would change the stock counts. Opening the
expansions is a separate decision (one line: `CatalogueFiles`). Parts and resources always read every folder, as before.
**Decided and done in plan 629 (owner, 2026-10-24): the expansion is read too; the counts above are the base file's, the new ones are in that plan.**

### Not moved onto the database

`PartConfigIndex` (the editor's parallel part-config index) and `InternalSpaceCatalogue` (`Spaces`/`Props` folders) still scan `GameData`
themselves; both already read every top-level folder, so they see mod folders. Moving them is a later clean-up, not needed by the catalogues above.

## Outcome

Stock install (test `ConfigDatabase625Tests`, against the pre-plan per-file readers):

| Catalogue | Before | Database | Compared |
|---|---|---|---|
| parts | 516 (461 listed) | 516 (461 listed) | node text of every part, `ConfigDirectory`, deprecated flag, parse errors |
| resources | 10 | 10 | every density; unit cost count |
| experiments | 18 | 18 | id and title in order, problems |
| tech tree | 63 nodes, 81 links | 63, 81 | id, cost, parents in order, problems |
| traits | 4 | 4 | name and effect count |
| contracts | 19 types, 27 agents, 17 construction parts | same | type names, settings, agents, parts, problems |
| strategies | 11 strategies, 4 departments | same | names, departments, problems |
| localization | 12034 keys (en-us and the other languages) | same | language list, key counts, every key's value |

Every node's `SourceFile` equals its file's path (test). Boot reads the database once and `BootstrapData.Configs` is the shared one (test).

Modded copy (`KSP-modtest`: ModuleManager, FuelTanksPlus, Mk2Expansion, B9PartSwitch, CommunityResourcePack), through
`KspCorpus.RealInstallRoot`: 978 cfg files, 0 failed to parse, 253 patch nodes stored unapplied.

| Folder | cfg | top-level nodes | `PART` | patch nodes |
|---|---|---|---|---|
| B9PartSwitch | 12 | 15 | 0 | 1 |
| CommunityResourcePack | 9 | 178 | 0 | 0 |
| FuelTanksPlus | 62 | 106 | 48 | 38 |
| Mk2Expansion | 142 | 346 | 93 | 214 |
| Squad | 533 | 1126 | 422 | 0 |
| SquadExpansion | 220 | 297 | 143 | 0 |

The part catalogue holds 655 parts, 139 from mod folders (FuelTanksPlus 48 of 48, Mk2Expansion 91 of 93: two share a name with an earlier
part and lose to it). Whether those parts spawn and fly is phase 3. The resource catalogue holds 181 resources: all 170 `RESOURCE_DEFINITION`
nodes of CommunityResourcePack, each tagged `CommunityResourcePack/...`, plus the stock ones. Experiments 18 and tech nodes 63 are unchanged (this
copy's tech patch is a patch node, not applied).

Boot time of the install-wide reads (`BootstrapData.Fresh`, parallel, all results waited for, six runs, warm file cache, database cold each run):
stock install 1.0 to 1.3 s with the database (median about 1.1 s) against 1.1 to 1.9 s before (median about 1.3 s); modded copy 1.5 to 2.6 s.
Not run: a Godot harness launch (no screenshot asked; the godot project builds).
