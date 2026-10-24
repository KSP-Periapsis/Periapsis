# 589 Survey site radius scales with distance

**Owner design choice (2026-10-24):** the accepted range of a loose ground survey site was a flat 5 km (plan 483), too generous for a site 7 km from the space centre. "2-3 km is fine if it is far away; 7 km is not far away."

## Change
Loose ground waypoint radius = `clamp(0.05 x distance from the space centre, 500 m, 2,500 m)`; an unknown distance (no site) gets the maximum. `[H]` numbers within the owner's bounds, in `ContractTuning` (`SurveyGroundRadiusPerMetre/MinMetres/MaxMetres`, listed in `Rows()`). Only the generator's radius rule changed (`ContractGenerator.GroundLooseRadius`, `SurveyRadius`): not offer weighting (plan 588), not altitude bands (plan 587), not the precise type (data range, 500 m on the ground), not low/high loose factors.

Curve: 1 km 500 m; 7 km 500 m; 30 km 1,500 m; 100 km 2,500 m; 500 km 2,500 m (the maximum is reached at 50 km).

## Saved contracts
`RangeMetres` is saved in each contract parameter, so accepted contracts keep the radius they were generated with; only newly generated offers use the curve. Offers already in the list keep theirs too.

## Outcome
Sim tests: `SurveyTypes483Tests.Ground_loose_radius_grows_with_the_distance_from_the_space_centre` (1, 7, 30, 100, 500 km), updated radius assertions in `SurveyTypes483Tests` and `Contracts426Tests`.
