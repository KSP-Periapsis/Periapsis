# 1401: stock .mu exactness test failure, Kerbal X launch reference, robotics perf test

## Problem

1. After plan 1389 the install-tier test `MuStockExactnessTests` failed on the stock install ("1 of 702 failed: model.mu").
2. Plan 1398 changed the stock engine path and could not run the Kerbal X launch harness.
3. `RoboticsPerf469Tests` failed once in a full run on a busy machine.

## Findings

1. **Not a regression from 1389.** The failing file is `GameData/Squad/Parts/Utility/decouplerRadialHDM/model.mu`, stopping at
   byte 11774 of 32999 on the word `0x3FA2F733`: the tag-6 box collider (28 bytes) that plan 103 taught `MuMeshExtractor` but never
   `MuReader`, the walker behind the byte-exact count. It was the one residual of "701 of 702" all along. The test tolerated a
   residual named `decouplerRadialHDM.mu`; no such file exists (stock models are all `model.mu`; `Path.GetFileName` gave
   `model.mu`), so it failed from the day it was added.
2. Fix: `MuReader` reads tag 6 (28 bytes incl. tag). Stock **702 of 702**; modded copy (NF) still byte-exact (the same test run with
   `PERIAPSIS_KSP_INSTALL` at the modded copy passes). Test renamed `Stock_models_are_all_byte_exact`, requires zero failures and
   names failing files by path with the reader's error. docs/02 §8.9 corrected in place.
3. Kerbal X `-harness launch` on stock: altitude at 30 s 3896.59 m against reference 3896.50 m (+0.09 m, 0.002 %, inside the
   10 % match rule; the orchestrator guide's figure is the same run to the metre). Plan 1398 did not move the engine path.
4. `RoboticsPerf469Tests`: 6 of 7 pass; `The_installs_6_robotics_crafts_...` asserts `rob.kals < 0.1 ms` as wall time and read
   0.118 ms (Jeb_s Quadtaxi, KAL playing) with other agents building on the machine. A wall-clock threshold; not changed here.

## Outcome

Quick tier and the Mu tests pass; see the hand-back for counts.
