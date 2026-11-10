# Plan 1607: doc 43 points at the bugs doc

**Branch:** `1607-mod-doc-bugs-pointer`. Trivial-fix path (docs only). Owner, 2026-11-10: "Doc 43 should just reference the bugs doc instead of trying to list items."

## Change

- `docs/43-mod-compatibility.md` section 5 is a pointer to `docs/plans/known-bugs.md` (open bugs) and `docs/plans/backlog/mod-support-queue.md` (modules not built); the enumeration and the "closed by" list are gone.
- The table column "Open bugs and gaps" is "Notes (not built)" (generator header, `ModNote.Notes`, doc table). Bug and plan-status sentences were removed from the notes (ReStock, ReStockPlus, Fuel Tanks Plus, Mk2 Expansion, Near Future Spacecraft); what the mod supports and what is not built stays.
- The removed visual-bug statements are already covered by the "Modded part visuals" entry in known-bugs.md, so nothing was lost.

## Outcome

Sim build 0 warnings. `ModCompatibilityDocTests` 5 passed, 1 skipped (the census check needs the owner's mod copy, so the hand-edited table block was not checked against a census). Quick tier without an install: Sim 6060 passed, 4 skipped, 0 failed; Data 1325 passed, 4 skipped, 0 failed.
