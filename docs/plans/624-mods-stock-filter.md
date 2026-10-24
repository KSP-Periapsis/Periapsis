# Plan 624: stock filter and mod report (phase 1 of plan 623)

**Branch:** `624-mods-stock-filter`

## Problem

Plan 623 lets third-party part packs sit in the reference install's `GameData`. The owner plays from that install, so mod folders
would also reach every install-backed test that asserts stock counts or stock-only results, and nothing at boot said what
`GameData` holds beyond `Squad`.

## Change

- `ModFolderReport` (`data/Content`): scans each top-level `GameData` folder as text (top-level `PART` nodes, files with a top-level
  patch-operator node, `.dll` files, `.cfg` files) plus any `.dll` placed directly in `GameData` as its own entry. Nothing is parsed
  into the catalogue and no DLL is opened. `BootstrapData.ReadParts` logs one line per entry; the harness JSON carries
  `gameDataFolders`.
- `KspCorpus` (tests): `InstallRoot` is, when `GameData` holds anything beyond `Squad` and `SquadExpansion`, a temporary stock-only
  view (directories linked, `.cfg`/`.txt` copied, `GameData` linking only the two stock folders), so every existing install-backed
  test and census is stock-only unchanged. `RealInstallRoot` is the real install for later mod-corpus tests. With no mods the view
  is not built and `InstallRoot` is the install itself.

## Outcome

Full suite, stock install (no mods): Data 1426 of 1426, Sim 5015 of 5015 (before this plan's Sim test; 5016 with it).

Modded copy (`<modtest>`: `ModuleManager.4.2.3.dll`, `B9PartSwitch`, `CommunityResourcePack`, `FuelTanksPlus`, `Mk2Expansion`):
the install-backed tests are identical to the stock run after one more rule found by the first runs. CKAN also drops craft into
`Ships/` (four `Kerbal X+` craft here), which the stock view would otherwise see: it now copies `Ships/` without the files the
install's CKAN registry lists, except files that also sit in `preexisting-ships/` (the owner's own, reinstalled by a mod). Before
the rule 2 Data and 2 Sim tests differed (stored-part census, fuel-line and strut counts 107 vs 103, 30 vs 54/29); after it the
six affected test classes pass (35 Sim, 22 Data) and the rest of the modded run was identical (Data 1424 and Sim 5014 passed
besides those four). The first fake-folder run also showed the view must carry the engine binary and player library: every
top-level file is copied now.

Fake folder (temp install of links to the stock install plus `GameData/FakeMod`: a copy of one stock part under another name,
a patch file, a stub `.dll`): Data suite 1426 of 1426, identical to stock.

Boot report (test `BootModReport624Tests`, run against the modded copy): one line per `GameData` entry, seven here (`Squad`,
`SquadExpansion`, the four mod folders and `ModuleManager.4.2.3.dll`), also written to the harness JSON as `gameDataFolders`.
Not run: a Godot harness launch (the JSON field is a one-line addition; the godot project builds).
