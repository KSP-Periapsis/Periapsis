# Plan 1779: a config file that ends inside a block

**Status:** done on branch `cfg-unclosed-tail` (owner decision, 2026-11-18).
**Upstream:** TweakScale issue #377, https://github.com/TweakScale/TweakScale/issues/377 (the real case, `patches/020_ScaleExponents.cfg` in TweakScale 2.4.8.9).

## Problem

A `.cfg` whose text ends inside a top-level block (its closing brace is missing, for instance hidden by a `//}` comment) was refused as a whole file
("Unclosed node ... (reached end of file)"). TweakScale 2.4.8.9's `020_ScaleExponents.cfg` is such a file, so none of its patches loaded.

## Rule (owner decision, 2026-11-18)

When a config file ends inside a top-level block, that one block is dropped. The file loads with every earlier well-formed node, and the block's
header and line are reported as a config warning. When blocks nest at the end of the file, only the outermost open block is dropped, with its
nested blocks. A brace is never inserted, and the block's contents are not kept in the tree (they are read only to find where the file ends).

Unchanged: a stray `}` at file scope stays a surplus-brace warning (nothing is dropped). An orphan `{` with no node name still refuses the file.

## Change

- `data/Config/ConfigParser.cs`: an unclosed block at end of file is no longer an error. A file-scope node that the file ended inside is dropped
  with a warning and recorded in `ConfigParseResult.DroppedBlocks` (`ConfigDroppedBlock`: header and line).
- `data/Config/ConfigParseResult.cs`: `DroppedBlocks` and the `ConfigDroppedBlock` record.
- `data/Content/ConfigDatabase.cs`: `ConfigDbFile.DroppedBlocks`, set from the parse.
- `sim/Presentation/BootstrapData.cs`: `DroppedBlockWarnings` (one line per dropped block: file, line, header), added to the boot warnings.
- `sim/Docs/ModCompatibilityNotes.cs`: TweakScale row names the dropped block and upstream issue TweakScale#377.
- `docs/42-modding-surface.md` section 2.2: the rule.

## Tests

- Unit (`tests/Periapsis.Data.Tests/ConfigParserTests.cs`): two good nodes then an open one (two kept, one dropped and one warning); nested open
  blocks at end of file (only the outermost dropped); a commented-out brace at end of file; an orphan brace mid-file still refuses; a stray `}`
  mid-file is still only a warning.
- Unit (`tests/Periapsis.Sim.Tests/UnparsedConfigWarningsTests.cs`): the unclosed-file case is now a dropped-block warning, not an unparsed file;
  an orphan-brace file is still named as unparsed.
- Fixtures moved off the old refusal: `EditorCraftFilesTests.A_missing_or_broken_file_says_why` and
  `Facilities417Tests.A_craft_files_stats_are_...` used an unclosed block as their "does not parse" case; they now use an orphan brace.
- Install-backed (`tests/Periapsis.Data.Tests/TweakScalePatchTests.cs`): `Scale_exponents_file_drops_only_its_unclosed_final_block`.

## Outcome

- Quick tier on the branch: Data 1318/1318, ModHost.Native 95/95, Sim 6187 passed, 1 skipped, 0 failed (Sim after the fixture change above).
  `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors. `godot/Periapsis.Godot.csproj` build: 0 warnings, 0 errors.
- Install-backed, on a copy of the reference install with TweakScale 2.4.8.9 unmodified (SHA-256 436AF514...3BEC, GitHub release asset
  `TweakScale-2.4.8.9.zip`): TweakScale patch tests, the stock census tests and the parser tests, 61 of 61 passed.
- **Discrepancy with the owner's description.** The file's `//}` (line 776) closes nothing: the block whose brace it hid starts at line 748, not
  at the final header (line 823). That block is the outermost open one at end of file, so the rule drops line 748 and the blocks at 785, 810 and 823
  that sit inside it. The warning reports line 748. The owner should confirm that this wider drop is intended.
- **Not verified here.** The mass test `Tank_set_to_2_5_weighs_eight_times_its_stock_dry_mass` is not on `experimental-native-modssupport`. It
  lives in the unmerged TweakScale native-host work (plan 1771, branch `mod-tweakscale-8`), so it was not run.
- Stray `}` mid-file: the task description said it is refused. It is not, today or after this change: it is a surplus-brace warning and the file loads.
  This plan keeps that behaviour.
