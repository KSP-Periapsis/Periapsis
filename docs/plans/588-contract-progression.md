# 588 - Progress shapes the offers: the explore chain and the star weights

**Reports (owner, 2026-10-24):** "The missions are not progressing: I have been into orbit and I still get mostly 1-star surveys." Also: a new career should have offered the non-generated "Explore" contracts (launch, reach space, orbit, then the next body) in sequence. And: "I have unlocked EVA and should be getting the recovery missions."

## Measurement (sim test `Contracts588Tests`, real catalogue, 20 seeds x 10 refreshes, offer target 10)

Before: no explore contracts exist at all (milestones were only paid, never offered); the chain stage rows are identical for a fresh career and after the first launch.

| after first orbit (before) | 1 star | 2 star | 3 star |
|---|---|---|---|
| Test | 195 | 133 | 0 |
| Tour | 179 | 124 | 0 |
| Survey | 155 | 24 | 91 |
| Science | 266 | 0 | 0 |
| Station | 104 | 69 | 0 |
| Satellite | 100 | 70 | 0 |
| Base | 99 | 68 | 0 |
| Recovery | 165 | 0 | 0 |
| Flag | 158 | 0 | 0 |
| all | 1421 (71%) | 488 | 91 |

## Diagnosis

- The prestige weights (3 : 2 : 1, moved by reputation) did not depend on progress except through which prestiges were allowed, so the first orbit unlocked 2 stars but left 1 star at 60 % for every type that chooses its prestige.
- Flag, science return and rescue at the home body are 1 star by rule (`docs/36`), so after the first orbit they are the "easy" bulk; nothing new (another body) is offered until a fly-by exists, and nothing offered the fly-by.
- The install names the line (`Progression`: `DisableTutorialContracts` "first launch, reach space, and orbit home", `DisableProgressionContracts` "the line of contracts after the tutorial", `PassiveBaseRatio` the share paid passively) but plan 421 only paid the milestones passively.
- Recovery (rescue): the data gives no prerequisite beyond `AllowKerbalRescue`, `MaximumAvailable`/`MaximumActive` (9999) and the body being reached by an orbit; it is generated once the first orbit is done (home body, 1 star), 8 % of offers at that stage. Nothing in the install ties it to EVA or an Astronaut Complex level [H: the original's own gating is not in data]. Part recovery and compound recovery (`AllowPartRecovery`, `AllowCompoundRecovery`) are not built (needs a spawned part or craft); only the kerbal rescue exists.

## Change

- `ContractTypes.Explore`: the progress chain, offered one step at a time by `ContractEngine.EnsureProgressOffers` (launch, reach space, orbit home, then per body in the world's order the first missing of fly-by, orbit, landing; `NextProgressStep`). The offer never expires, has no deadline, is not drawn by the generator and comes back after a refresh that throws the offers away. Reaching the step completes an accepted contract (it pays the node's rest: base x body factor x (1 - `PassiveBaseRatio`) `[H]`) or withdraws an unaccepted one, and the next step is offered at once. The passive milestone payment is unchanged. Session sets `OfferProgressChain`.
- `ContractGenerator.PickPrestige`: the easy weight halves for each harder prestige the progress allows (`[H]`).
- Owner design: the first orbit of the home body unlocks both 2 and 3 stars (`Allowed`), and `RefreshOffers` fills the pool to a minimum mix scaled by the offer target (`ContractTuning.QuotaOf`: 25 % 2-star, 12.5 % 3-star, rounded down; 8 offers: two 2-star, one 3-star). The install has no per-prestige offer count (only `AverageAvailableContracts` 10 and per-type caps), so the mix is `[H]`.

**Owner decision (2026-10-24):** 2- and 3-star contracts stay unlocked together at the first home orbit "for now". Recorded in `docs/36`; plan 640 changed the explore chain's order and ratings but not this gate.

## Outcome

After the first orbit (same measurement, 20 seeds x 10 refreshes), offers by stars: 1-star 792 (40 %), 2-star 735 (37 %), 3-star 473 (24 %) against 1421 / 488 / 91 before. Surveys: 47 / 43 / 163 (were 155 / 24 / 91). Fresh and after first launch stay 1-star only (nothing else is allowed yet) but now hold one explore offer (launch, then reach space, then orbit). Pools of 8 after an orbit reached through `Observe`: every one of 20 seeds holds at least two 2-star and one 3-star (e.g. 2/2/3, 1/4/2). Recovery appears as 6 % of offers after the first orbit (1-star at the home body by rule). Contract, mission control, career and session tests: 419 passed. Part and compound recovery, and the chain stalling at a body with no surface, were built in plan 609.
