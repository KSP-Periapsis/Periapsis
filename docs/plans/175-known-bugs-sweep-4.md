# 175-known-bugs-sweep-4.md — Re-measure the aero entries after plans 170–174

**Status:** DONE (2026-10-12). Five aero entries closed or merged, two new entries logged; re-entry and non-aero entries not re-measured.
**Branch:** `175-known-bugs-sweep-4`
**Fixes:** known-bugs "Lifting-surface lift magnitude looked one to two orders too small", "Wing drag about 3x low at
angle of attack", "Lifting-surface lift scale", "Planes lift off only at ~200 m/s…" (folded), "Body drag and body lift at
the reference" (merged into "Body lift per shape…"). Adds "Jet thrust ~2.2x at Mach 1 near sea level" and "Ground loop
near 130 m/s with no pitch input".

## Goal

Every open known-bugs entry describes something that still happens on `main` (`f6213c7`, after plan 174).

## Harness additions

- `PeriapsisHarness.AeroNetCases()`: the 12 cases of `OBS-2026-10-11` §4.2 as **signed** net lift and drag (lift along
  the control top axis made perpendicular to the flow). `DragBreakdown`/`AeroCaseSweep` sum lift *magnitudes*, which
  overstate canted surfaces (winglets) and do not compare with the reference table.
- `PeriapsisHarness.SurfaceForceAxes(min)`: each part's surface force in control axes.

Both read with stability assist off and attitude inputs zeroed, otherwise control deflection shows as side force.
Pitch input sign for `TakeoffReport`: **negative is nose up**.

## Outcome (measured live)

`Aeris 4A`, 500 m, `AeroNetCases`, ours / reference (N):

| Case | Lift | Drag |
|---|---|---|
| 100 m/s AoA 0 | 20,450 / 29,175 (−30 %) | 29,668 / 19,217 (+54 %) |
| 100 m/s AoA 7 | 225,673 / 233,697 (−3 %) | 64,844 / 63,550 (+2 %) |
| 100 m/s AoA 10 | 310,497 / 324,678 (−4 %) | 94,339 / 97,031 (−3 %) |
| 160 m/s AoA 0 | 36,672 / 53,111 (−31 %) | 49,959 / 42,821 (+17 %) |
| 160 m/s AoA 7 | 418,584 / 434,116 (−4 %) | 118,200 / 129,593 (−9 %) |
| 256 m/s AoA 0 | 48,727 / 71,612 (−32 %) | 92,334 / 108,154 (−15 %) |
| 256 m/s AoA 7 | 579,385 / 621,762 (−7 %) | 210,503 / 265,090 (−21 %) |
| 256 m/s AoA 10 | 797,476 / 891,945 (−11 %) | 298,349 / 370,001 (−19 %) |

The reference's body drag is itself the flat-coefficient defect for most parts (`OBS-2026-10-11` §4.8), so drag
residuals are `[P]` at best.

| Entry | Measurement | Result |
|---|---|---|
| Lift magnitude 1–2 orders small (049) | Superseded by plan 170; whole-craft lift above | Closed |
| Lifting-surface lift scale | AoA 3–10 lift within 3–11 % of the reference | Closed; AoA 0 residual moved to "Body lift per shape" |
| Wing drag 3x low | 256 m/s AoA 7 drag 210.5 kN against 265.1 kN | Closed; residual moved |
| Planes lift off ~200 m/s | `TakeoffReport(…, 60, −0.15)`: lift-off **76.7 m/s** at 8.8° pitch (reference hand-flown 92.7 m/s at 9.5°). Full stick at 60 m/s: off at ~69 m/s | Closed; 10 km stall folded into the climb entry |
| `Mallard` drag/lift (plan 126) | 3 km, 120 m/s, AoA 0, neutral: drag **63.4 kN**, net lift ~290 kN (was 136 / 50 kN) | Removed |
| Body drag and body lift at the reference | Whole-craft check done (above) | Merged into "Body lift per shape" |
| `ClimbReport` cannot fly the plane | `FlightPathClimbReport(240, 12, 8, 30)`: lift-off 80 m/s, climbs, then **844 m/s (Mach 2.55) at 1.8 km**, tumbles (AoA 135°) at 58 s, crashes at 2.8 km max | Updated |
| Chute landing speed | `DescentRateTests` still pins 6.52 m/s | Unchanged |

New, found on the way: the `Aeris 4A` reaches Mach 2.5 at 1.8 km because each `turboFanEngine` gives 284 kN at Mach 1.00
(jet scale 2.19 = velCurve 2.40 × atmCurve 0.92 on 130 kN); and with no pitch input it ground-loops near 130 m/s.
Both are logged, not fixed.

Not re-measured: re-entry broadside turn (aero changed since 135; still "likely physical"), the non-aero entries.
