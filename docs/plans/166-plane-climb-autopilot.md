# 166-plane-climb-autopilot.md — a harness climb autopilot that can fly the low-drag planes

**Status:** PARTIAL (2026-10-11). `FlightPathClimbReport` exists but is untuned: the `Aeris 4A` sat on the runway to
367 m/s at 5–7° AoA (q 40–67 kPa) and dove after lift-off. Its first run found plan 167. Tuning is open (known-bugs).
**Branch:** `166-plane-climb-autopilot`
**Fixes (target):** known-bugs "Harness `ClimbReport` cannot fly the stock plane since plan 154".

## Why

Plan 155: the `Aeris 4A` is stable and controllable to ≥ 420 m/s gear up, but `ClimbReport` holds nose attitude with
a fixed gain, so the plane leaves the runway near 300 m/s at ~15° AoA and loops. A first flight-path try with a fixed
gain oscillated. Harness-only work.

## Change (`PeriapsisHarness.cs`)

New `FlightPathClimbReport(double seconds, double pathDegrees, double maxAoaDegrees = 8, double raiseGearAt = 20)`:
- Ground roll: full throttle, no pitch input until `rotateSpeed` (60 m/s), then pitch the nose to 8° attitude.
- Airborne: outer loop target pitch rate = k·(γ_target − γ) with k = 0.5 /s, clamped ±5°/s; inner loop pitch input
  = kq·(target rate − measured pitch rate) **scaled by q_ref / q** (q_ref = q at 100 m/s sea level, clamp ×[0.05, 1]),
  so authority does not grow with v². AoA above `maxAoaDegrees` overrides the outer loop toward lower AoA.
  Stability assist **off** while the autopilot commands (it fights the inner loop); restored afterwards.
- Gear toggled once above `raiseGearAt` radar.
- Rows every 2 s: t, altitude, radar, airspeed, Mach, γ, pitch, AoA, q, pitch input, thrust; stop on crash; summary:
  lift-off time and speed, max altitude, max |AoA|, final speed.
Find the measured pitch rate in control axes the way `AxisResponseReport` reports it. Compile-check per AGENTS.md.

## Acceptance (live)

`Aeris 4A` runway, stage, `FlightPathClimbReport(240, 10)`: no crash, γ within ±3° of 10° after 60 s, |AoA| ≤ 10°.
Repeat for `Mallard` (heavy) and `Gull` (light). Record lift-off speeds — they inform the open lift-scale entry.
