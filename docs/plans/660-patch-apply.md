# Plan 660: apply the patch dialect to the config database (phase 5 of plan 623)

**Branch:** `660-patch-apply`
**Approval:** plan 623 approved 2026-10-24; the owner pre-approved this phase.

## Problem

Plan 659 reads the patch dialect into typed statements and applies nothing. Mod packs are mostly patches (`@PART[x]:NEEDS[Mod]:FINAL { ... }`), so a pack's parts
are not what its authors meant until the statements run.

## Change

- `data/Patch/Dialect/PatchApplier.cs`: applies the supported constructs of `docs/40` §8 to the parsed trees of a `ConfigDatabase` in pass order (`:FIRST`, none, per mod
  `:BEFORE`/`:FOR`/`:AFTER`, `:LAST`, `:FINAL`), `:NEEDS` against the installed mod folders, DLL file names and `:FOR` names. Edit, delete, copy, edit-or-create,
  create-if-absent on top-level nodes, nested nodes and values; wildcards, alternatives, `,N`/`,*`, `:HAS`; `* / + - ^=`; `key,N`, `key[N]`; `#$...$` references (they
  became supported: the fuel-switch patches need them). `:NEEDS` on plain nodes and values is settled too.
- `data/Patch/Dialect/PatchReport.cs`: counts, skips with file:line and reason, zero-match statements, passes, mods seen, time.
- `ConfigDatabase.Build(..., applyPatches = true)` runs it before anything reads the trees, `PatchReport` is on the database; the boot log prints the summary and the first
  20 skips as warnings. An unsupported construct skips only the node or value that uses it; it never stops boot.
- `docs/40` §10 (rules, `[H]` labels, corpus result), plan 623 phase 5.

## Tests

`PatchApply660Tests`: 17 fixtures (value edit and arithmetic, indexes, regex, create/delete, node edit/delete/copy/insert, edit-or-create, top-level copy/delete/create, names,
`:HAS`, `:NEEDS` forms, plain `:NEEDS`, pass order, file order, unsupported skips with line numbers, references, zero-match list, no-patch database), the stock install
(0 statements, tree equal to the unpatched read, cost), the corpus (`PERIAPSIS_MOD_CORPUS`: 0 skips) and the oracle comparison (runs when a cache exists). `PatchDialect659Tests`
read the files as written (`applyPatches: false`).

## Outcome

See `docs/40` §10.1 and plan 623 phase 5. Not done: an oracle comparison (no cache exists yet); `+k`/`$k` value copy, `|` rename, `#` node copy, node paths, numeric `:HAS`
(0 uses outside closed gates in the corpus).
