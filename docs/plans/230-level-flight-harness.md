# 230-level-flight-harness.md — Harness: level-flight top-speed run

**Status:** DONE (2026-10-14). `PeriapsisHarness.LevelFlightReport(altitude, seconds, gearUp)`: altitude hold with
integral pitch trim, full throttle, rows every 5 s (thrust, drag, intake supply and demand). It was used to compare the
`Aeris 4A`'s top speed with the owner's reference readings, which are recorded in known-bugs ("Plane breaks apart before
its top speed").

Notes from the live runs:
- A plain proportional loop could not hold altitude at high dynamic pressure: the plane sank 2.4 km. The integral trim
  fixed that; the hold now keeps ±300 m up to Mach 3.8.
- `SetUnlimitedPropellant(true)` appears to make intake air unlimited too (the run showed 0 supply against 27 units/s
  demand, yet full thrust), so do not use it for air-supply tests.
- The 800 m/s placement occasionally starts near 145 m/s. Read the first rows before trusting a run.
