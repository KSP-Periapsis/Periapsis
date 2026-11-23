# 1993: Sim quick tier fails when the mod corpus and install variables name a mod copy

## Problem

With `PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL` both set to a mod test copy (a folder with `GameData`, the owner's
`<mod-copy>`), the Sim quick tier (`--filter "Tier!=Install&Tier!=Slow"`) fails 7 of 6211 tests:

- 6 cases of `ChuteWobble329Tests` (`Aligned_deploy_swings_once_and_settles`, `Broadside_deploy_peaks_stay_low_and_settle`),
  `FileNotFoundException` for `PartDatabase.cfg` in the stock-only view of the copy.
- `ModCompatibilityDocTests.The_committed_table_matches_the_census_of_the_mod_copy`: `docs/43-mod-compatibility.md` is stale
  against the copy's census.

Run alone, without the variables, both classes pass (the install is found by the walk from the main checkout: the reference
install, which has `PartDatabase.cfg`). The corpus test is `[ModCorpusFact]`, skipped without the variable.

## Cause

1. **ChuteWobble329Tests** is a quick-tier class that reads the install (`KspCorpus.InstallRoot`, `DragCubeSet.ParseFile`
   on the install's `PartDatabase.cfg`) without the `Tier=Install` trait and `[InstallFact]` that AGENTS.md requires for an
   install-backed test. Its `Build` returned `null` without an install and each case returned silently, so it was quiet only
   when the install was missing altogether. With a mod copy the install is found, the stock-only view is built
   (`KspCorpus.StockView`, which copies every top-level file of the install it finds), but the copy has no `PartDatabase.cfg`:
   that file is the drag-cube cache the original game writes once it has loaded its parts, so a copy that was never
   left to write it lacks it. `StockView` copies the file when it is present, so the view was correct; the test asked for a
   file the install may not have.
2. **docs/43-mod-compatibility.md** is generated from the copy's census by `tools/modding-doc.ps1 -Mods <copy-root> -Write`.
   The copy gained three folders with no compatibility note since the table was last written (`000_SerializationFix`,
   `KIS`, `KerbalChangelog`), so the generator refused to write (`no compatibility note for mod folder`), and the committed
   table was stale against the census.

## Fix

- `tests/Periapsis.Sim.Tests/ChuteWobble329Tests.cs`: the class carries `[Trait("Tier", "Install")]`, and its theories are
  `[InstallCubeTheory]`, a theory attribute (same skip convention as `[InstallTheory]`) that skips with a reason when there
  is no install or the install's `PartDatabase.cfg` is absent. `Build` uses `KspCorpus.InstallRootRequired`; the silent
  `no install` returns are gone. The stock-only view still copies `PartDatabase.cfg` when the install has it.
- `sim/Docs/ModCompatibilityNotes.cs`: notes for the three folders (not measured; their status is what the code says, with
  `KIS` marked unknown [H] like `999_KSP-Recall`).
- `docs/43-mod-compatibility.md`: regenerated with `tools/modding-doc.ps1 -Mods <mod-copy> -Write` (not hand-edited).

## Tests

Recorded in the Outcome below.

## Outcome

Measured on the branch after the fix (`dotnet test ... Periapsis.Sim.Tests.csproj`):

- Both classes with `PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL` set to the mod copy: 6 chute cases Skipped with the
  reason, `ModCompatibilityDocTests` 5 passed and the corpus test passed (7 s, the regenerated table matches the census).
- Both classes without the variables: 11 passed, 1 skipped (the corpus test, which needs the variable). The chute cases ran
  against the reference install, as before.
- Sim quick tier with the variables: 6211 passed, 0 failed, 0 skipped.
- Sim quick tier without the variables: 6210 passed, 0 failed, 1 skipped (the corpus test, which needs the variable).
- Builds, `--no-incremental`: `Periapsis.sln` 0 warnings, 0 errors; `godot/Periapsis.Godot.csproj` 0 warnings, 0 errors.

Note on what changed for quick-tier coverage: the six chute cases are now Install tier and no longer run in a quick-tier
pass. They run in the install-tier pass with a reference install that has `PartDatabase.cfg`, as AGENTS.md's install-backed
rule requires.

The stock-only view (`KspCorpus.StockView`) was not changed: it already copies `PartDatabase.cfg` when the install has it.

Main: `tests/Periapsis.Data.Tests/KspCorpus.cs` and `tests/Periapsis.Sim.Tests/ChuteWobble329Tests.cs` are identical on
`origin/main` to this branch's base, so the chute fix applies to main unchanged. The `ModCompatibilityNotes.cs` entries and
the regenerated `docs/43` are for this branch's notes; main's table has its own census and needs the same three notes if the
copy is the same.
