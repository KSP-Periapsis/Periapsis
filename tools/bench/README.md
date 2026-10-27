# Benchmark craft

## `CPU Test 600 v23_5.craft`

The large-craft CPU benchmark used since plan 391: about 600 stock parts, built to load the physics, staging and drag code.

- **Source:** "CPU Performance Rocket (stock)" on CurseForge,
  https://www.curseforge.com/kerbal/shareables/cpu-performance-rocket-stock. It is a community shareable made for CPU
  testing, and the owner added it to the repo on 2026-10-22.
- **Licence:** Public Domain, as stated on the CurseForge page (read by the owner on 2026-10-22).
- **Content:** a craft file with part names, positions and settings only. It holds no game assets; every part it names
  comes from the player's own install.
- **Use:**
  - Tests: `PERIAPSIS_BENCH_CRAFT=<repo>/tools/bench/CPU Test 600 v23_5.craft`.
  - Harness: `-craft "<repo>/tools/bench/CPU Test 600 v23_5.craft"`.
- **Reference results:** `launch` with a stage press every 2 s ends at about 2551.73 m (112.52 m/s) since plan 677, where a stage dropped with its engine lit keeps burning, thrusts, tumbles and hits the rocket (plan 680 traced it: the primary's mass and thrust are unchanged, the difference is collisions with the burning stages, 12.3 m/s at the largest). Before that 2585.14 m (2587.33 m in plans 456, 468, 474, 498, before plan 639's separation collisions; see plan 662). Plan 693 (chute deploy safety: staged chutes now wait for their Deploy Mode and a canopy past its limit is destroyed) re-measured it: 2551.726 m, 112.5203 m/s, stage 1, 35 parts, unchanged. The craft has 95 chutes in stages 0 and 4 to 13; they arm and open on dropped stages at under about 120 m/s (load ratio under 0.3, Safe), so nothing waits and nothing is destroyed. Re-check
  this after physics or performance changes.
