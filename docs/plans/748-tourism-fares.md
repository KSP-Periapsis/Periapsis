# 748 - Tourism fares by body, tourists and trip

**Status:** DONE (2026-10-29). **Our own design, an improvement on the original; values `[H]` owner-chosen** (owner design decision 2026-10-29).

## Problem
Plan 744 showed the tour pays the install's flat `DefaultFare` (13,000) x tourists x destinations x prestige x body slot, so a flyby, an orbit and a landing of one body paid the same.

## Change
- Fare per destination = body factor x (10,000 + 6,000 x tourists) x trip factor, summed over the contract's destinations, then the prestige funds factor (3-star keeps its x2) and the issuer's commercial bend. Body factor is the body's recovery slot, unchanged. Trip factors: suborbital hop 0.6, flyby 0.7, orbit 1.0, landing 2.5 (a landing implies the safe return every tour requires).
- Reputation: the install's base 20 (failure 10) x prestige reputation factor x the sum over destinations of body x trip factor; a one-tourist home orbit stays 20.
- `ContractTuning`: `TourFareBase`, `TourFarePerTourist`, `TourTripFactor(goal)`, two `[H]` tuning rows. `ContractGenerator.More.cs` `MakeTour` uses them; `DefaultFare` is no longer read for the fare.
- Tests: `TourismRewards744Tests` (install-backed sweep over every body and destination kind: funds and reputation 0 differences; the formula against the owner's example table exactly).
- Docs: `docs/36-contracts.md` (fare row), `docs/00-project-plan.md` item 134.

Task doc: `748-tourism-fares-task.md`.
