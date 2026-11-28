# Task 2095: the session bootstrap's cost on the load's critical path

Plan: `2095-load-bootstrap-cost.md`. Branch `2095-load-bootstrap-cost`. Done in one pass; recorded here for the review.

## Files touched

- `sim/Presentation/BootstrapData.cs`: `ElevationPrefetch.LoadWithSampler` (the read-ahead builds the sampler), `BootstrapRead.Replay` batches the informational lines (public now, for its test).
- `sim/Presentation/FlightSessionBootstrap.cs`: the parallel elevation read uses `LoadWithSampler`; laps `elevation sampler`, `part catalogue (wait)`, `part catalogue (log replay)`.
- `sim/Presentation/PartModelData.cs`: `SolarPanels`, `DeployedHulls` (read beside the other model reads on a task of their own).
- `sim/Presentation/DemoFreePlaySession.cs`: `Create` takes the two tables from `PartModelData` when present; laps for the remaining part data.
- `tests/Periapsis.Sim.Tests/BootstrapData420Tests.cs`: four tests (deployable geometry, elevation sampler, replay batching; the session equality test already existed).
- `docs/plans/2095-load-bootstrap-cost.md`, this file.

## Acceptance

- The three tests above pass; the quick tier and the bootstrap-related install-backed tests pass; 0 build warnings.
- `-harness loading -loading-menu-wait 10` on the stock install: "Loading the game's data" under 0.5 s (was about 1.1 s); the whole load not slower.
- No change to what a session holds: the sampler, the solar table and the deployed hulls equal the ones built serially.
