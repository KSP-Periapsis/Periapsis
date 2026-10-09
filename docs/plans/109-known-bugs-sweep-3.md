# 109-known-bugs-sweep-3.md — Re-measure stale known-bugs entries

**Status:** DONE (2026-10-10). Two entries closed, one narrowed, plan 028 and `docs/14` §8 item 0 closed.
**Branch:** `109-known-bugs-sweep`
**Fixes:** known-bugs "Surface-mode slope grip does not hold", "Relaunching several craft in one play session leaves
later craft as placeholder cubes"; narrows "Plan acceptance boxes left unchecked".

## Goal

Every open known-bugs entry describes something that still happens on `main`.

## Outcome (measured live on `main` after plan 108)

| Entry | Measurement | Result |
|---|---|---|
| Surface-mode slope grip does not hold | `SurfaceCharacter` (plan 007) no longer exists; EVA walks on the sim model (plan 071b). `FindSlope(15, 25)` → 15.9° at 2.75 km from the pad; pod placed there, `Eva(0)`, `MeasureEva(0, 3)` and `MeasureEva(0, 10)`: **0.000 m moved**, landed, no propellant used | Closed |
| Relaunching several craft leaves placeholder cubes | Not reproduced with two launches (plan 089) or with the full five-launch sequence of the report (plan 098, 2026-10-09): 0 placeholders each time | Closed; reopen with steps if seen |
| Plan 028 acceptance (orbit line visibility) | `Kerbal X` in a 100 km circular orbit, map view: line visible near and far, hidden behind the globe; a +400 m/s node draws its ghost orbit (`unity/Temp/captures/capture-028-*.png`) | Boxes ticked |
| Plan 029 acceptance (RCS) | Code-level and tested boxes found in code and in `RcsTranslationTests` | 8 boxes ticked; 4 live-only boxes left in the entry |
| `docs/14` §8 item 0 | ADR-013 in `docs/07` already corrected in place; the implementation uses the elevation maps (plan 006) | Closed in place |
