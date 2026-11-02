# 1382 - Lab rate: one model from the wiki

**Status:** done (docs plus one test). **Owner:** pre-approved 2026-11-02.

## Problem
`docs/33-science-data.md` section 11 / 11.2 carried three conflicting lab-rate models (plans 686, 788, 791).

## Decision
The owner opened https://wiki.kerbalspaceprogram.com/wiki/Mobile_Processing_Lab_MPL-LG-2 on 2026-11-02. Its values are the model, labelled `[P]` (secondary source): per-day share of held data by scientist level (0.108 % x (1 + 0.25 x level)), level 0 counts, science = 5 x data, flat 5 EC/s (none unloaded), 750 data / 500 science, data from a result = value x (1 + 0.1) x (1 + 0.25) x 0.1, rounded up.

## Code comparison
`ScienceLabRules` (plan 791) already holds every value; nothing in `sim/` differs. The day is the constant 21 600 s (six hours, the home body's solar day in the original), `[H]`, not read from the home body.

## Changes
- `docs/33-science-data.md` section 11 rewritten to one model with the source; 11.2 says which earlier models were wrong and why.
- `docs/observations/QUEUE.md` Q-33-lab: answered from the wiki at `[P]`.
- `Science405LabTests.Lab_rate_examples_decay_and_home_pad_data`: 5.063 sci/day example, level 0 nonzero, two scientists sum, decay, 6 science on the home pad gives 1.
