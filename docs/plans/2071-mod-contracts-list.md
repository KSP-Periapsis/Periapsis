# 2071: mod contracts as rows of Mission Control's own lists (no hub panel, no separate box)

**Status:** done on the experimental branch `experimental-native-modssupport` (branch `2071-mod-contracts-list`, not pushed, changes uncommitted until the owner asks).
**Builds on:** plan 1639 (offers listed in the space centre), plan 1644 (accepting from our mission control).

## Goal
Owner decisions: (1) the hub's "Contracts offered by mods" panel goes, since the original has nothing like it in the hub. (2) Mod contracts are
ordinary rows of Mission Control's Available and Active lists, in the same row style, with Accept and Decline working. The separate mod box that sat under
the list broke the window's layout (before picture: the box overlaps the hub panel and no mod row is visible in the list).

## Change
- `godot/Scripts/Ui/ExternalSceneHost.cs`, `godot/Scripts/Hub/Boot.ModScenes.cs`: the hub's offered-contracts panel (`ShowOffered`, `ListsOfferedContracts`,
  `OfferedShown`) is removed. The career is still given to the provider on the same timer.
- `godot/Scripts/Ui/MissionControlWindow.cs`: the list's row building moves to `MakeRow` (one row style for our rows and the mods' rows). `BuildList`
  adds the mod rows after ours. The window's `_modBox` is gone. Accept and Decline call the selected mod contract's action when a mod row is selected
  (the Cancel button is hidden for it). Selecting a mod row shows its title, stars, issuer and type; once accepted, its parameters with `[x]`/`[ ]`.
- `godot/Scripts/Ui/MissionControlWindow.ModContracts.cs`: rewritten as the mod rows' source (`ModRowsNow`, read from the provider on the tab shown; none
  while a type filter is set, since the filter names our types) and their detail and actions.
- `sim/World/ExternalModules.cs`: `IExternalModuleProvider.DeclineContract(string id)` (default false). Needed for Decline: the provider had only accept.
- `modhost/Runtime/NativeModuleProvider.cs`: `DeclineContract` runs the contract's own `CanBeDeclined()` and `Decline()`; the offer leaves the offered list.
- `data/Strings/*.cfg`: `#PERI_mods_offered_contracts` removed from all seven languages. The key-coverage test (`OwnTextTests`) rejects a key no code asks for.
- `godot/Scripts/Harness/Editor/EditorCheck.ModCareer.cs`: the space-centre check no longer reads the hub panel; it checks the hub draws no panel of the
  mods' contracts. The round trip selects the offer's row, presses Accept on the detail pane, then selects it on the Active tab and reads its parameter lines.

## Verification
- Harness `editor-part-mods -mods-career -mods-roundtrip play` on the standard 60-entry mod list (`KSP-modtest`), career game, `-harness-stall 400`
  (the full list loads Kopernicus slowly; with the default 90 s the run stalls at its first step, as before this change). Exit 0 before and after.
  Before (`C:/tmp/p2071-before2`, the branch as it was): the hub panel is there; the mod box overlaps the hub panel and no mod row is in the list.
  After: no hub panel; the offer is a row (Available list, with Accept Contract and Decline Contract on the detail pane); accepting moves it to the Active
  tab ("Contract Accepted!", the contract with `[ ] Biome Scan of Minmus: 75%`).
- `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: Sim 6235 of 6236 passed (1 skipped), ModHost native 533 of 541 (8 skipped), Data
  1389 of 1389 after the key removal (the first run had 1 failure, the dead key, now removed).
- `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Not done
- **Decline is wired but not exercised in a run.** The harness has no decline step; the accept path is the one measured.
- Archived mod contracts are still not listed [H].
- The mod rows' "type" is the contract's class name (as the provider reports it), not a localised category.
- `docs/00-project-plan.md` not yet updated with this plan's line.
