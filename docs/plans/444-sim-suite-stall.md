# Plan 444: the Sim suite with the install set is slow and looks stalled

## Problem

The full `Periapsis.Sim.Tests` run with `PERIAPSIS_KSP_INSTALL` set took 20 to 26 minutes and the test host sat at about 3 GB with almost no CPU,
which read as a hang.

## Diagnosis

- `dotnet test --blame-hang --blame-hang-timeout 5m` on the whole project: no hang. "All tests finished running", 4347 passed in 25 m 50 s. There is
  no deadlock or infinite loop; the stall is serial, I/O-bound install loading.
- The suite runs serially on purpose (`AssemblyInfo.cs`, `DisableTestParallelization`: shared `Console.Out` redirects). The sum of the per-test durations
  equals the wall time, so every second of install loading is a second of the run.
- About 45 test call sites loaded their own `BodyElevationCatalog` (every body's height and biome map, hundreds of MB) and every
  `FlightSessionBootstrap.Create` without `Data` re-read the part catalogue, densities, Physics.cfg, drag cubes and localization with `BootstrapData.Fresh`.
  `StagingOrder392Tests` did both for each of about 40 stock craft: 157 s.

## Fix

`tests/Periapsis.Sim.Tests/SharedElevation.cs`: one elevation catalogue (`Get`) and one serial `BootstrapData` (`Data`) per process, used by every
`FlightSessionRequest` in the tests that built their own. Both hold read-only data (see the `BootstrapData` summary). No test was removed or weakened.

## Outcome

Same 4347 tests, all pass, install set. Per class, the changed classes dropped from 157 to 26 s (`StagingOrder392`), 55 to 10 (`Science405`), 41 to 15
(`SasOvershoot436`), 56 to 32 (`CommNetSession429`), and about 350 s in total. Whole-suite wall time was 25 m 50 s and 19 m 56 s before (two runs) and 20 m 21 s
after, but other agents were loading the machine during the second run (CPU-bound classes the change does not touch, such as `JetAltitude368`, went from 33 to
88 s), so the wall time is not comparable. Further cut, not done: the suite is serial because of the shared Console state; making the Console-writing
tests one collection and letting the rest run in parallel would divide the CPU-bound part, but needs its own flakiness check.
