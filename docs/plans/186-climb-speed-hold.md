# 186-climb-speed-hold.md — Climb autopilot holds an airspeed

**Status:** DONE (2026-10-12). `maxAirspeed` holds a speed; the stock plane climbs to 11.3 km.
**Branch:** `186-climb-speed-hold`
**Fixes:** known-bugs "Harness `ClimbReport` cannot fly the stock plane since plan 154" (harness side).

## Goal

`FlightPathClimbReport` can fly the `Aeris 4A` from the runway to 10 km and report what happens there, so plane
acceptance runs can use a climb again.

## Problem

Since plan 176 the autopilot flies: lift-off ~90 m/s, steady 12° climb (plan 177). But it runs at full throttle, and
2 × `turboFanEngine` push the plane to Mach 3.6 at 2.7 km (q 620 kPa), where it tumbles. Whether that thrust is right
is a separate, blocked question (known-bugs "Jet thrust ~2.2x", reference readings requested). A pilot would
throttle back. The harness should too.

## Solution

`FlightPathClimbReport` gains an optional `maxAirspeed` (m/s; default NaN = full throttle, today's behaviour). When
it is set, throttle follows a proportional law on the airspeed error, clamped to [0, 1]: full below the target,
falling to 0 at about 10 % above it. Throttle shows in every row. The summary gains the max altitude reached and
the airspeed and AoA when the run ends. Default arguments keep existing calls identical.

## File Changes Summary

| File | Change |
|---|---|
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | `maxAirspeed` parameter, throttle law, throttle column |
| `docs/TESTING.md` | Row updated |
| `docs/plans/known-bugs.md` | Entry removed or reworded per the outcome |

## Verification (live)

`FlightPathClimbReport(400, 12, 8, 30, maxAirspeed: 250)` on the runway: lift-off, airspeed held within ±15 % of 250
m/s, climb through 10 km without tumbling. Report what happens near 10 km (plan 091's old "pitches up into a
stall" report).

## Outcome (live, `Aeris 4A`, runway, `FlightPathClimbReport(400, 12, 8, 30, 250)`)

- Lift-off near 75–90 m/s, 12° flight path, gear up at 30 m. Airspeed settles at **266–272 m/s** (target 250; the law
  allows up to +10 %) on 0.11–0.36 throttle, 33–110 kN.
- Steady climb to 10.2 km at 208 s. Above it, q falls below ~10 kPa and the 8° AoA limit binds. The plane can no
  longer hold 12°: the path flattens, peaks at **11,318 m**, dips to 8.0 km at a held 8–9° AoA, and climbs again. No
  stall pitch-up, no tumble, no crash in 400 s. Plan 091's "pitches up into a stall near 10 km" does not reproduce.
- The summary's lift-off time and max AoA are wrong on a standing start (new known-bugs entry).
