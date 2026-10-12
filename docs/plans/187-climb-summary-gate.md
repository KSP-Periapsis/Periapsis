# 187-climb-summary-gate.md — Climb summary counts the standing start as flight

**Status:** DONE (2026-10-12).
**Branch:** `187-climb-summary-gate`
**Fixes:** known-bugs "`FlightPathClimbReport` summary misreads the standing start".

## Problem / fix

`FlightPathClimbReport` (`unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs`) reports lift-off at t = 0.1 s and a
max airborne AoA of ~90° on a runway start, because the first steps count as airborne and a standing craft's AoA is
meaningless. Fix: track "has been landed". Lift-off is the first step where the craft is not landed after having been
landed, *and* its airspeed is above 10 m/s. Max airborne AoA counts only steps after that lift-off. A run that
starts in the air (never landed) keeps today's behaviour.

## Verification

Runway run: lift-off time and speed match the first row where `landed=no` (~11 s, 75–90 m/s); max airborne AoA is
the largest row value after lift-off.

## Outcome

Live runway run: summary "lift-off at t=10.8s, 79.9 m/s" (rows: landed until 10 s, airborne at 12 s at 90 m/s),
max airborne AoA 8.3° (the AoA limit is 8°). Was "t=0.1s, 2.3 m/s" and 89.9°.
