# 147-ascent-residual-remeasure.md — re-fly the plan 048 stack on the stored pressure curve

**Status:** DONE (2026-10-10). Measurement only; no code change.
**Branch:** `147-ascent-residual-remeasure`
**Fixes:** known-bugs "Ascent drag — altitude residual".

## Why

Plan 048 left the flameout altitude 10.2 % low (40.4 km against the reference ~45 km). Plan 146 replaced the
scale-height placeholder, whose air above 10 km was 4–15× too dense, with the stored pressure curve. Drag above
10 km is where altitude was being lost, so re-fly before tuning anything else.

## Measurement (PeriapsisHarness over MCP)

Craft: the 048 stack built from stock part names (`mk1pod_v2`, `fuelTank_long`, `liquidEngine2_v2`), scratch
file — the saved `launch.craft` has since grown to 24 parts and is no longer that stack.
`Launch(path, "pad")`, then `AscentToOrbitReport(5000000, 1e9, 0, 62)` (no turn: straight up, full throttle).

| Metric | 048 | Now | Reference |
|---|---|---|---|
| Burn time | 58.4 s | **58.4 s** | 58 ± 2 s ✓ |
| Speed at flameout | 1863 m/s | **1965 m/s** | ~1950 ± 10 % ✓ (+0.8 %) |
| Altitude at flameout | 40.4 km | **42.6 km** | ~45 ± 10 % ✓ (−5.3 %) |
| Max Q | — | 77.6 kPa at 8.5 km | — |

Both rows are inside the 048 acceptance bar. The remaining −5 % is within the reference's own "~". Nothing tuned.
