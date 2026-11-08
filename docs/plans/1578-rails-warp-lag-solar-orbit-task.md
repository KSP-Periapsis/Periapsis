# Task 1578: rails warp on a star orbit keeps its frame rate

See `1578-rails-warp-lag-solar-orbit.md` for the measurements and the change.

- Measure first: `-harness physics-rate -rate-script star-warp [-rate-relays 4] [-rate-warp 10000] [-rate-map 0|1] -rate-seconds 20` with `PERIAPSIS_FRAME_PROF=1`, `PERIAPSIS_HITCH_MS=50`, low quality, temp `-saves`/`-content-settings`/`-game-settings`, `--audio-driver Dummy`, `-site orbit`, a small craft (`Kerbal 1`). Compare with a worktree of `origin/main` carrying only the harness script, alternately.
- Gate per-game-time upkeep on the head's real time (`RailsUpkeepDue`), never on frames; a step taken by hand is never gated.
- Do not change `ForwardOrbitPath`, `PatchedPropagation` or `LandingPrediction` internals (the search results stay exact); skip a search only when the elements prove it cannot succeed.
- Tests: `RailsWarpUpkeepTests`; quick tier; the plan 1558/1569 sphere-entry tests; `StarOrbitNodeCacheTests`.
- Done when: the process time of a 10,000x star orbit with the map open is under 6 ms on a loaded machine with no frame over 50 ms from our own work, quick tier green, godot builds with no new warnings.
