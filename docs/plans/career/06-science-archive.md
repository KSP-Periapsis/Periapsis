# Career 06: science points, diminishing returns and the R&D archive

**Size:** M. **Depends on:** 05. **Ships:** the science point balance, per-subject progress that diminishes repeat returns, and the archive screen.

## Goal

Recovering or transmitting data banks science points. Each subject has a cap and a remaining value; repeating the same subject earns less and less until nothing is left. The R&D archive lists every subject discovered with its progress and result text.

## What exists to build on

Step 05's `ScienceData`, `DataRecovered`/`DataTransmitted` events; the hub facility focus (R&D building, plan 252); `CareerState` (step 01).

## Data to decode

- Subject caps: `scienceCap` per experiment (`ScienceDefs`), scaled by the body/situation multiplier **[C data, formula `[P]`]**.
- Diminishing returns formula: the original gives a fraction of the cap not yet earned; a repeat collection gives `value x (1 - earned/cap)` in some form (a **subject-level** `science` already earned vs `scienceCap`), and transmitted partial data counts toward `science` by its fraction **[OBS: the exact curve; record three repeat runs of one experiment with their yielded values]**.
- The "science reward for the first time" display ("first time in this situation" bonuses do not exist; just the cap).
- Archive text ordering and grouping (by body, then experiment, as the original's R&D page shows).

## New shared sim rules

- `ScienceSubjectProgress` (subject id, earned, cap, `scienceValue` multiplier); `ScienceLedger` in `CareerState` with `Bank(data, mode: recovered or transmitted)` returning gained points, updating progress, publishing a `ScienceGained` event (with reason and subject) after the difficulty reward multiplier.
- Applies in science and career; sandbox ignores data value (the experiments run and the dialog says "sandbox").
- A lab's processing adds `labBoost` to a data's value before banking (step 05 rule).

## UI

Flight: a "science gained: +x" message and top-bar balance (science and career). Hub: R&D building click opens the archive: a tree of body, experiment, subject with progress bars and the result texts; science balance in the hub bar. Recover dialog: science recovered listed.

## Save format

`career.json`: `science` (balance) and `subjects` list of {id, earned}. Revert restores the pre-flight values.

## Verification

Unit: bank full-cap data (balance = cap x multiplier), a second identical run yields less per the chosen curve (hand table), partial transmit then recover sums to no more than the cap, balance never negative. Harness: scripted run-transmit-run again; archive screen lists one subject with the right progress. Both window sizes.

## Risks

The curve is `[OBS]`. Keep it in the tuning table. Old games with data but no ledger: treat their saved data as unbanked.

## Owner observations needed

For one experiment at one situation: value yielded for the first, second and third recovery and for a transmit then recover.
