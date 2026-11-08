# Task 1574: a coasting star-orbit vessel with a transfer node keeps its frame rate

See `1574-star-orbit-node-fps.md` for the measurements and the change.

- Measure first: `-harness physics-rate -rate-script star-node [-rate-target 0|1] -rate-seconds 20` with `PERIAPSIS_FRAME_PROF=1`, low quality, temp `-saves`/`-content-settings`/`-game-settings`, `--audio-driver Dummy`, no `--max-fps`.
- Cache at the call sites in `DemoFreePlaySession` (`_chainCache`, `LandingAids`); do not touch `ForwardOrbitPath`, `ManoeuvrePlan`, `PatchedPropagation` or `OrbitLines` (plan 1573).
- Tests: `StarOrbitNodeCacheTests`, `StarOrbitNodeCostTests` (install tier); quick tier; the landing, manoeuvre and target test classes.
- Done when: the snapshot and the node panel ask costs under a millisecond on a coasting path, the landing aids are worked out once per orbit/plan change, quick tier green, godot builds with no new warnings.
