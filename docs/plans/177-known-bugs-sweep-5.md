# 177-known-bugs-sweep-5.md — Re-measure the plane entries after plan 176

**Status:** DONE (2026-10-12). Docs only. AoA 0 lift recorded as fixed by plan 176, drag and climb re-measured, and the
observation needed for the jet-thrust entry is named.
**Branch:** `177-known-bugs-sweep-5`
**Fixes:** the "AoA 0 lift ~30 % low" bullet of "Whole-craft aero residuals" (fixed by plan 176).

## Goal

The plane entries in known-bugs describe `main` after plan 176 (`39f35e3`).

## Outcome (measured live, `Aeris 4A`, 500 m, `AeroNetCases`)

| Case | Lift ours / reference (N) | Drag ours / reference (N) |
|---|---|---|
| 100 m/s AoA 0 | 32,617 / 29,175 (+12 %) | 13,171 / 19,217 (−31 %) |
| 160 m/s AoA 0 | 57,783 / 53,111 (+9 %) | 28,364 / 42,821 (−34 %) |
| 256 m/s AoA 0 | 73,695 / 71,612 (+3 %) | 72,154 / 108,154 (−33 %) |
| 160 m/s AoA 7 | 441,750 / 434,116 (+2 %) | 105,816 / 129,593 (−18 %) |
| 256 m/s AoA 7 | 605,324 / 621,762 (−3 %) | 201,419 / 265,090 (−24 %) |

Per surface at 160 m/s, AoA 7 (`SurfaceForceAxes`, top axis), every lifting part is within +4 % of `OBS-2026-10-11` §4.3
(`deltaWing` 105.4 / 101.1 kN, `structuralWing` 51.8 / 49.7, `R8winglet` 24.8 / 23.8, `elevon2` 15.8 / 15.2,
`StandardCtrlSrf` 13.2 / 12.6). The AoA 0 shortfall before plan 176 came from the stability assist deflecting the
rudder and winglets for pitch, not from the wing incidence suspected in plan 175.

`FlightPathClimbReport(240, 12, 8, 30)`: lift-off ~90 m/s, steady 12° climb at AoA 1–8°, gear up at 30 m. Then
thrust 1,185 kN at Mach 2.8 and **Mach 3.63 at 2.66 km**; tumble at 57 s, crash at 74 s.

The jet-thrust entry cannot be settled from thrust alone. The deciding reading (transonic and supersonic drag and
thrust in the reference) is named in that entry.
