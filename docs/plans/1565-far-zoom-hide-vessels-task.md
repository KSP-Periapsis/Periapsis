# 1565 task: far map zoom hides vessels about a planet or moon

Implemented directly by the planning agent (small, one rule). See `1565-far-zoom-hide-vessels.md`.

Done when: the rule's unit tests pass, the quick tier and `OrbitLines269Tests`/`TrackingStation334Tests` pass, `godot/` builds
with 0 warnings, and `-harness map` with `PERIAPSIS_MAP_PHASE=targeting` reports the vessel hidden far out and kept as target.
