# Career 08: reputation

**Size:** S. **Depends on:** 02. **Ships:** a reputation value that rises and falls on events and later scales contract offers.

## Goal

Career has a reputation score (a bounded number, shown in the top bar). Completing contracts raises it, failing or cancelling them lowers it, and losing crew lowers it. Reputation affects which contracts are offered and the Administration's strategy limits (steps 09, 12). Science mode has none.

## What exists to build on

`CareerEvent` bus (README rule 4); crew loss paths in `World` (`LoseCrewMember`, plan 344); funds step's reason-tagged events.

## Data to decode

Almost none is in cfgs. **[OBS]**: the range (about -1000 to 1000 in the original, shown as a scale), the starting value per difficulty, the loss for a crew death, the gain and loss per contract (these are contract parameters, step 09), the curve that maps reputation to the difficulty of offered contracts and strategy commitment ceiling. Search the dictionary for the labels. Keep every value in the tuning table with a `Source`.

## New shared sim rules

- `Reputation` in `CareerState`: `Add(delta, reason)` applying the difficulty reputation multiplier; clamp to the range; event `ReputationChanged`.
- Crew death penalty: hooked to the crew loss event (a killed crew member, not a missing one that returns); the amount is tuning `[OBS]`.
- Query `Reputation.Fraction` (0..1 normalised) for contract weighting.
- Decay/inflation: none in the original beyond the above **[OBS]**.

## UI

A reputation bar in the career top bar (value and a small trend), a tooltip with the recent changes (from the reason log), and entries in the flight report ("reputation -x for crew loss"). The Administration building page (step 12) shows it as well.

## Save format

`career.json`: `reputation` (double), plus a short `reputationLog` (last 20 entries, display only). Revert restores it.

## Verification

Unit: add/clamp/multiplier, crew death hook (a missing-crew event does not fire it, a death does), event payloads. Harness: kill a crew member in a crash and assert the drop and the message; revert restores.

## Risks

Small, but tune values are guesses until observed: do not make later steps depend on the exact numbers, only on the API.

## Owner observations needed

Range and start value; crew loss penalty; one example of a mid-game reputation and the contract reward scaling it gives.
