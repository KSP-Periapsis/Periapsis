# 137-deorbit-and-land-harness.md — A harness that brings a craft home from orbit

**Status:** DONE (2026-10-10). Harness built; its first run found a sim defect (rails coasting through the atmosphere,
plan 138).
**Branch:** `137-deorbit-and-land-harness`

## Goal

After `AscentToOrbitReport` (plan 128), one call takes the craft back to the ground through the real flight path:
deorbit burn, staging down to the crew capsule, re-entry heating, the chute's safe open (plan 119), and touchdown. It
reports what happened. Launch, orbit and return become one checkable mission.

## Solution (harness only)

`DeorbitAndLandReport(double targetPeriapsisMetres = 30000, double maxSeconds = 3600)`, synchronous at 0.02 s, with
the same orbit maths as the ascent report (`AscentOrbit`):

1. **Deorbit.** Hold retrograde (`StabilityHoldMode.Retrograde`); wait until the nose is within 5° of retrograde; full
   throttle until the periapsis is at or below the target or no engine burns. Stage as in the ascent if engines run
   dry, but **never stage away the part with crew**.
2. **Strip to the capsule.** Throttle 0, then press stage until the next stage would separate the crewed part, or only
   chutes are left. Stop before a press whose stage holds a decoupler directly under the crewed part *and* would drop
   it, judged from the stage stack. Simpler rule if that is not readable: press while the stage counter's row has a
   decoupler and the current part count is above the crewed part's sub-tree.
   - The chute stage is pressed last, in the upper atmosphere, so plan 119's safe-open gate decides when it opens.
3. **Coast and re-enter** with hold retrograde, warp ×1. Log altitude, speed, hottest part, and chute state every 10 s.
   Use time warp (on rails) above 75 km if the harness has a safe way to do so; otherwise step synchronously.
4. **Touchdown.** Stop when landed, splashed or crashed. Report touchdown speed, parts left, the crew part's survival,
   peak g, peak heat ratio, overheats and part losses.

## Verification

Live: `Kerbal X` to orbit (plan 128), then `DeorbitAndLandReport`; and `Science Jr` likewise. Record the outcome.

## Outcome

- **Built.** `DeorbitAndLandReport(targetPe, maxSeconds, chuteArmAltitude = 0.8 × atmosphere top, railsWarp = true)`:
  - retrograde alignment, then the deorbit burn;
  - a strip that never stages away the crewed part (it walks the crew part's parent chain against the decouplers
    the next press fires);
  - the chute stage pressed once below the arm altitude, with plan 119's gate deciding the open;
  - rails warp only more than 2 km above the atmosphere;
  - a report of touchdown speed, parts, crew, peaks, chute and outcome.
- **Live, stock Kerbal X** after `AscentToOrbitReport` (orbit 70.1 × 115.6 km):
  - deorbit burn 3.5 s, 62 m/s, to periapsis 29.9 km; one strip press to the 3-part capsule (pod, Mk16-XL, 2.5 m
    shield); 3 of 3 crew aboard;
  - chute stage pressed at 56 km.
  - **Then the capsule flew through periapsis at 29.6 km and 2,234 m/s with Ap / Pe frozen at 82.6 / 29.5 km. No drag,
    no heating: it climbed back out to 80 km.** Outcome "time up".
- **Cause, a sim defect.** After rails warp, a coasting craft (throttle 0) at 1× stays on the rails path inside an
  atmosphere. Fixed in plan 138, where the full return is re-run.
