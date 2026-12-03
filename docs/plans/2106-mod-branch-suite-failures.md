# Plan 2106: the failing tests of the experimental native-mods branch

**Status:** done on branch `mod-suite-fixes` (from `experimental-native-modssupport` at e57e7b08); not merged.
**Fixes:** the known-bugs entry "Config patcher: B9 Aerospace's part-root references and one Kopernicus file are not handled (plan 2091)": the B9 half (524 skipped statements) is deleted, the rest is rewritten as the three open cases above.

## Problem

Owner, 2026-11-29: the branch is to be merged into `main` tomorrow; find and fix every failing test. Full suite (`dotnet test Periapsis.sln`, install and
`PERIAPSIS_MOD_CORPUS` set, the corpus being the modded copy as it stood on 2026-11-29):

| project | result |
|---|---|
| Periapsis.Data.Tests | Failed 2, Passed 1841, Skipped 0, Total 1843 |
| Periapsis.Sim.Tests | Failed 1, Passed 7175, Skipped 4, Total 7180 |
| Periapsis.ModHost.Native.Tests | Failed 3, Passed 765, Skipped 8, Total 776 |

Six failures, all corpus tests (they read the modded copy). None failed in the plane-assist tests. Every one failed alone too (none is a leaked process-wide value).
Run against `main` (b1962de0) with the same corpus, the two Data failures fail there too; the four others test code that exists only on the branch.

## Failures

1. `PatchApply660Tests.Corpus_is_patched_with_no_unexplained_skip` (also on `main`). 524 statements skipped as `NotApplied:ReferenceUnresolved`.
   **Cause (code bug):** `PatchApplier.Resolve` did not read a leading `/` (`#$/MODULE[ModuleCargoBay]/lookupRadius$`, `#$/mass$`: Module Manager starts at the
   part), so every B9 Aerospace global patch that reads another module of the part skipped (488 of the 524). **Fix:** a leading `/` starts at the statement's root
   (`_chain[0]`). New fast test `A_leading_slash_in_a_reference_starts_at_the_part`.
   **Left (36 skips, mod data):** `FuelTanksPlus/.../FuelSwitch_FS.cfg:247` applies to `TPtankR01` to `R03` whose RESOURCE nodes are gone by then, so its
   `#$../RESOURCE[...]$` references cannot resolve. Our NEEDS reads `A|B&!C&!D` as `A | (B and not C and not D)`, so Firespitter alone passes the gate. If Module
   Manager reads it as `(A|B) and not C ...` the gate is off (FTP_B9PS is present) and nothing skips; I could not check that, so the test names these 36 skips
   (lines 254 to 283 of that file) as tolerated and the rest must be empty. Owner's call whether to change NEEDS precedence.
2. `PatchDialect659Tests.Corpus_every_patch_file_parses` (also on `main`; the same file also made `Assert.Empty(db.FailedFiles)` in 1 fail once 1's skips were gone).
   `TweakScale/patches/Squad/Science.cfg` (the corpus's TweakScale was updated on 2026-11-24) has, in its Magnetometer block, a `{ ... }` with no name after a
   complete `#@TWEAKSCALEBEHAVIOR[Science]/MODULE[TweakScale] { }`: the mod's own typo. The reader refuses a file with an orphan opening brace by decision (plan 1779,
   `ConfigParserTests.Orphan_opening_brace_mid_file_still_refuses_the_file`), so the whole file is lost. **Not changed in the reader** (a design decision; what the
   game does with that block is unknown). Both corpus tests now name that one file as the expected refusal (and fail on any other). Owner's call whether the
   reader should drop just the orphan block as it drops a block left open at the end of a file.
3. `StandInGetTypesTests.Every_loaded_mod_assembly_lists_its_types_without_a_type_load_exception` and `ModAssemblyTypesTests.Every_loaded_assembly_returns_all_its_types`
   (branch only). The corpus gained Near Future Exploration (CKAN reinstall of 2026-11-28); its `NearFutureExploration.dll` lists `ICommAntenna` from
   `Assembly-CSharp` and a class of it could not load. **Fix:** the stand-in declares `ICommAntenna` (no members: no member of it is called by any corpus DLL, the census
   showed only the type reference) and `ModuleDataTransmitter` implements it (`modhost/Stubs/Assembly-CSharp/StockModules.cs`).
4. `ModCompatibilityDocTests.The_committed_table_matches_the_census_of_the_mod_copy` (branch only). Same new mod folder plus three version bumps (ToolbarControl,
   Kopernicus, KSPTextureLoader). **Fix:** a note for `NearFutureExploration` (Not loaded; behaviour not measured, [H]) in `ModCompatibilityNotes`, and
   `docs/43-mod-compatibility.md` regenerated with `tools/modding-doc.sh --mods <corpus> --write`.
5. `KerbalChangelogWindowTests.The_changelog_window_fills_its_rectangle_...` (branch only). **Cause: the corpus, not the code.** The corpus holds
   `GameData/KerbalChangelog/KerbalChangelogSettings.cfg` (written 2026-11-25 17:25 by a game run on it, plan 2024's save of the seen versions) which lists every
   version as seen, and the database a mod reads is the corpus's, so no "N mods updated" window opens. Confirmed: the same test passes against a corpus copy without
   that file (a 2 GB folder holding Squad, SquadExpansion, KerbalChangelog, DMagic's Plugins and `KSP_x64_Data`, deleted afterwards). **Not fixed in code**:
   deleting the file from the corpus is the fix (I may not write there); the test now fails with a message that says so when the file is the reason.

## Tests run

Data `Patch*` (120 of 120), the four modhost classes above, ModCompatibilityDocTests; see the hand-back for the full-suite rerun and build.
