# 1408: lab capacity readout

**Problem (owner, 2026-11-02):** the lab holds up to 750 data and 500 science, but no row said so.

**Change:** the lab's part-window status row now reads `Lab: <state>, N to research, data held / dataStorage Mits, science stored / scienceCap`, plus `science/day` while researching (`ScienceLabRules.SciencePerDay`, docs/33 section 11) or `stopped: <reason>` (the `LabCannotRun` reason: no scientist, no charge, science full, no data) when idle. The "Stored data" row and the science dialog footer show held / dataStorage for a lab. Limits come from the part config (`ScienceLabModule.DataStorage`, `ScienceConverterModule.ScienceCap`).

**Tests:** `LabStatusTextTests` (sim, fast).

**Outcome:** see the commit.
