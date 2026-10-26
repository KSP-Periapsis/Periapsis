# Plan 659: the patch dialect, specified and parsed (phase 4 of plan 623)

**Branch:** `659-patch-dialect-parser`

## Problem

Nearly every third-party pack ships patches in the widely used patch dialect (`@PART[x]:NEEDS[Mod]:FINAL { @mass *= 2 }`). Plan 625 stores those
top-level nodes unapplied. Phase 5 must apply them, which needs the syntax written down and read into typed statements first.

## Change

- `docs/40-patch-dialect.md`: the dialect from the public syntax page (labelled `[P]`) and from a census of every patch line in the corpus; every
  construct classified supported or unsupported, with counts.
- `data/Patch/Dialect/` (`DialectParser`, `DialectModel`, `DialectCensus`): reads an already parsed config tree into node and value statements
  (operator, selector with name pattern, index and `:HAS`, `:NEEDS`, pass, assignment operator, `#$...$` references). Applies nothing. Never throws;
  unreadable text becomes a `Malformed` construct. `ConfigElement.Line` (set by `ConfigParser`) gives file:line.
- `PatchDialect659Tests`: one fixture per construct, a synthetic census, and the corpus acceptance (`PERIAPSIS_MOD_CORPUS`, else the real install;
  returns early without a mod folder).
- Provenance: the patcher's code and DLL were not read; no mod text is in the repo.

## Outcome

See `docs/40-patch-dialect.md` section 9. Corpus: 225 non-stock cfg files (0 failed), 28 patch files, all parsed (0 malformed); 259 top-level statements,
216 fully supported. Not done: applying anything (phase 5).
