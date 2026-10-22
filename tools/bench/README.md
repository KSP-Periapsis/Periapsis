# Benchmark craft

## `CPU Test 600 v23_5.craft`

The large-craft CPU benchmark used since plan 391: about 600 stock parts, built to load the physics, staging and drag code.

- **Source:** "CPU Performance Rocket (stock)" on CurseForge,
  https://www.curseforge.com/kerbal/shareables/cpu-performance-rocket-stock. It is a community shareable made for CPU
  testing, and the owner added it to the repo on 2026-10-22.
- **Licence:** not stated in the file. Check the CurseForge page before any public release of the repo.
- **Content:** a craft file with part names, positions and settings only. It holds no game assets; every part it names
  comes from the player's own install.
- **Use:**
  - Tests: `PERIAPSIS_BENCH_CRAFT=<repo>/tools/bench/CPU Test 600 v23_5.craft`.
  - Harness: `-craft "<repo>/tools/bench/CPU Test 600 v23_5.craft"`.
- **Reference results:** `launch` with a stage press every 2 s ends at about 2587.33 m (plans 456, 468, 474, 498). Re-check
  this after physics or performance changes.
