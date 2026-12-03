# Plan 1388: mod config fixes (follow-ups F0 and F1 of plan 1387)

**Branch:** `1388-mod-config-fixes`
**Builds on:** plan 1387 (census), plans 623, 625, 660, 663.

## Problem

Plan 1387 found four defects of the config layer on the Near Future copy, none specific to that pack:

1. **Known-module rule (F1a).** `ModuleSupport` (plan 663) called a module known when a stock-folder part declares it after patching. A plugin module that a mod patches onto a
   stock part (`ModuleSystemHeat`, `ModuleSystemHeatColorAnimator`, `ModuleSystemHeatRadiator`, `ModuleAntennaFeed`, `ModuleDataTransmitterFeedeable`; ~30 parts) became known,
   so the pack's own parts using it were not listed inert.
2. **`it-it.cfg` (F1b).** The file indents with no-break spaces (U+00A0). Our parser skipped only space and tab, so the brace line read as a nameless node.
3. **`ja.cfg` (F1b), not fixed (owner, 2026-11-02: a mod typo is not ours to accommodate).** A patch closes an inner node with a line holding `]` (typo for `}`); every later brace is one level off and the file ends inside a node. Reported upstream: https://github.com/post-kerbin-mining-corporation/NearFutureLaunchVehicles/issues/155 (filed by the owner 2026-11-18). Plan 1779 now drops the block left open at end of file and loads the rest.
4. **Comma name lists (F1c).** `@PART[a,b,*]` was read as one name.

## Decisions

- **Stock set from the unpatched trees.** `ConfigDatabase.Build` collects the `MODULE` names of every `PART` in `Squad/` and `SquadExpansion/` before `PatchApplier` runs
  (`StockModuleNames`); `PartCatalogue.FromDatabase` hands them to `ModuleSupport.Build`. Parts with no stock-folder source file (tests, catalogues built from text) still count by
  their own modules. The unsupported list now also covers stock parts (a patched-in plugin module on a stock part is inert and listed).
- **Whitespace.** Blanks in the config reader are any Unicode whitespace except line breaks, as the original trims a line with the platform string trim `[P]`.
- **`]`.** ~~A line holding only `]` inside a node closes it as `}` does `[H]`.~~ **Owner correction, 2026-11-02:** "don't fix for typos, that is not up to us". The tolerance
  (`IsStrayBracketClose`) and its test case were removed, because it accommodated a mod's typo on an unsourced hypothesis. `ja.cfg` fails to parse again and is reported, as in plan 1387
  (mod `.cfg` 868 of 870, not 870 of 870). The no-break-space and comma-list fixes stay (documented original behaviour `[P]`). An unclosed node at end of file stays an error (existing test
  `Index_MalformedFilesSkipped`). Plan 1390's pack typo `stacksSymmetry` is only ignored as any unknown key is, with no special case in code; left as is.
- **Comma name lists.** `,` separates alternatives like `|`. Source: ModuleManager `NodeMatcher` (MIT), https://github.com/sarbian/ModuleManager , `namePatterns = name.Split(',', '|')` `[P]`.
  Applied to the name pattern and to `:HAS` node-name brackets.

## Results (modded copy, main at 1f109f7e before; this branch after)

| Item | Before (plan 1387) | After |
|---|---|---|
| mod `.cfg` parsed | 868 of 870 | ~~870 of 870~~ 869 of 870 after the 2026-11-02 correction (`it-it.cfg` fixed; `ja.cfg` stays failed, reported) |
| patch statements | 604 | 605 (a statement of a file that failed before) |
| zero-match statements | 42 | **41** (the `NFPropulsionTweakPatch` comma list now matches) |
| stock corpus parse anomalies | 0 | 0 (stock tests unchanged) |

F0 on the modded copy: `-harness editor-part-mods`: 391 of 391 mod parts cycled, all placed and model built, 0 placeholders, 0 unresolved textures, `passed: true`, no failures
(B9-switched parts per pack as in plan 1387 section 3; Launch Vehicles reads 52, the census 49). `ModParts629Tests`: 2 of 2 pass (its pad-flight test names a pack not in this copy).
Boot report now lists `ModuleAntennaFeed` on 23 parts (18 + 5 stock) and `ModuleSystemHeat` on 18 (12 + 6 stock), the 5 modules plan 1387 found missing. Quick tier: 1111 Data and 5183 Sim passed;
stock-install targeted tests (config, patch, module, catalogue, missing parts, B9): 249 Data and 128 Sim passed. Not run: the pad flight of the 281 A parts (the test only flies
FuelTanksPlus parts); a flight run of NF parts remains open.
