# 140-ascent-circularise-stage-aware.md — Ascent harness: per-stage burn estimate and a pitch-up while sinking

**Status:** DONE (2026-10-10). Harness only. The stock `Science Jr` reaches orbit and lands with its crew; `Kerbal X` is
unchanged or better.
**Branch:** `140-ascent-circularise-stage-aware`
**Fixes:** the plan 133 "later note": the circularise plan used the thrust of a nearly empty stage.

## Problem

`AscentToOrbitReport(80000, 80, 12)` on `Science Jr` (measured live):
- the core reaches Ap 80 km at 38.9 km and coasts;
- the circularise burn starts at 77.2 km with 474 m/s and needs 1,654 m/s;
- the core flames out 0.2 s in, and the 60 kN upper stage burns flat;
- the craft sinks from 78.9 km back to 46 km, its science parts overheat, and it ends sub-orbital.

## Solution

1. The burn time comes from `session.EstimateBurnDurationSeconds(dv)`, the burn bar's per-stage estimate. The old
   thrust-over-mass rule is the fallback.
2. In the circularise burn, while the craft sinks and its periapsis is inside the atmosphere, the nose pitches above
   the horizontal by 0.5° per m/s of sink, at most 45°. It is a test pilot's steering rule, not a game mode.

## Outcome (live)

- **(1) alone** changed nothing for `Science Jr`. The burn has to start this late anyway (the coast ends at the
  apoapsis), so the outcome stayed sub-orbital with 5 parts lost to heat. Kept, because the estimate is the right
  one.
- **(1) + (2), `Science Jr`:**
  - the pitch peaks at 32.5°, with altitude held at 73.5–78.9 km;
  - orbit 74.8 × 71.2 km (e 0.0027), 1.35 t of propellant left;
  - then `DeorbitAndLandReport(30000, 3600)`: 37 m/s deorbit, one strip press, chute open at 32.6 km, touchdown
    0.5 m/s, crew 1 of 1, no overheats.
  - **Outcome: landed, crewed part intact.**
- **`Kerbal X`, 15° kick:** orbit 78.9 × 71.4 km (before: 70.1 × 110.8 km), Δv used 3,571 m/s.
- No sim change, so `dotnet test` is unchanged (Data 722, Sim 2003).
