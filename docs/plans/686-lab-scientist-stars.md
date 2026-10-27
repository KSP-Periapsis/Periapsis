# 686-lab-scientist-stars.md - Science lab scientist factor is 0.25 x total stars

**Status:** DONE (2026-10-27). **Branch:** `686-lab-scientist-stars`. Owner decision 2026-10-27; evidence in [`docs/33`](../33-science-data.md) 11 and 11.1.

## Change

`ScienceLabRules.MitsPerSecond` used `dataProcessingMultiplier x (1 + scientistBonus x scientists) / researchTime`. It is now `dataProcessingMultiplier x (scientistBonus x total stars) / researchTime` `[P]`: the stars are the experience levels of the scientists aboard, summed (`DemoFreePlaySession.ScientistsIn`, now returning stars). The config comment "need at least one! So 0.25x - 2.5x" fits 2 seats x 5 stars x 0.25; a level-0 scientist adds nothing, so a lab with only level-0 scientists researches at 0.

The lab refuses to start with "needs a scientist with at least one star in the lab" (`LabCannotRun`). The rest of the rate formula, `researchTime` and the bonuses are untouched until `Q-33-lab` readings.

## Tests

`Science405Tests` (rate rule: 0 stars = 0, 3 stars summed from two scientists, 10 stars = the file's 2.5x), `Science405LabTests` (the fixture crew member is now a scientist; timings follow the 5-star rate).
