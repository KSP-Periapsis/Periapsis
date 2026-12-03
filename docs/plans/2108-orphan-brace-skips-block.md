# Plan 2108: a nameless block mid-file is skipped, not the whole file refused

**Status:** done on branch `2108-orphan-brace-block` (from `experimental-native-modssupport` at 5639b220); not merged.
**Fixes:** the Science.cfg sentence of the known-bugs entry "Config patcher: three mod-data cases..." (deleted; the entry is now two cases) and the "Orphan brace in a patch file" owner decision in `backlog/mod-branch-merge-followups.md` (deleted).

## Problem

Owner decision, 2026-11-30: "a patch/config file with an orphan opening brace (a `{ ... }` block with no name before it, mid-file) must throw out only that
block, not refuse the whole file." Plan 1779 had decided the opposite (test `Orphan_opening_brace_mid_file_still_refuses_the_file`). The real case is
`TweakScale/patches/Squad/Science.cfg` of the modded copy: the Magnetometer block has a nameless `{ ... }` after a complete
`#@TWEAKSCALEBEHAVIOR[Science]/MODULE[TweakScale] { }` line, so every TweakScale patch of that file was missing.

`docs/` records nothing about what the original game's loader does with a nameless block, so the owner's rule is implemented as stated.

## Change

There is one reader for `.cfg`, `.craft` and `.sfs` and for patch files (`data/Config/ConfigParser.cs`; the patch dialect reads its tree), so the rule lives there only.

- `data/Config/ConfigParser.cs`: a `{` with no node name is read through its balanced closing brace (nested blocks go with it, unreported), recorded in
  `SkippedNamelessBlocks` and warned once (line of the brace). A nameless block that reaches end of file unclosed is still an error: its end is unknown, so the file is refused.
- `data/Config/ConfigParseResult.cs`, `data/Content/ConfigDatabase.cs` (`ConfigDbFile.SkippedNamelessBlocks`): the records.
- `sim/Presentation/BootstrapData.cs`: `DroppedBlockWarnings` also lists "Config block with no name skipped: <file> line N" (capped at 20 like the others).
- `docs/42-modding-surface.md` section 2.2: the rule.

## Tests

- `ConfigParserTests`: `Orphan_opening_brace_mid_file_skips_only_that_block` (replaces plan 1779's refusal test; nodes before and after kept, one warning, right line),
  `Orphan_block_skips_its_nested_braces_with_it`, `Unclosed_orphan_block_still_refuses_the_file`.
- `UnparsedConfigWarningsTests`: the refused-file case now uses an unclosed orphan block.
- `PatchDialect659Tests`, `PatchApply660Tests`: no refused file in the corpus; `Science.cfg` parses and records its skipped block.

## Outcome

- Corpus (modded copy of 2026-11-29): `ConfigParserTests`, `PatchApply660Tests`, `PatchDialect659Tests`: 105 of 105 passed. `Science.cfg` now parses: its top-level patch
  statements (about 14 headers) apply, gated as the file says (`NEEDS[Squad,TweakScaleExperimental]`); the corpus run reports no new skip beyond the tolerated FuelTanksPlus ones.
