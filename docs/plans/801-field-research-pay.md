# Plan 801: field research pays by how hard the place is to reach

Owner, 2026-10-31: "gather scientific data" pays a tad too little, because most places are far from the space centre and the near ones are done early. Design choices below are the owner's, all `[H]`, all in `ContractTuning` (`FieldResearch*`).

## Change

- Share 0.6 to 0.7 (base 22,000 x 0.7 = 15,400 per experiment unit).
- Home unit ordering (owner: space above ground at home): surface 0.2, flying low 0.3, flying high 0.5, space low 0.8, space high 1.0. Before: 0.15, 0.1, 0.15, 0.5, 0.6 (the new numbers also lift flying above the ground).
- Travel factor for a home surface line (landed or splashed): 1 within 15 km of the launch site, linear to 3 at 1,200 km. Distance is the great-circle distance to the nearest cell of the line's biome, on a 2 degree grid of the biome map (not the centroid; land and water are not told apart). Farthest ground is 0.6, under space low (0.8).
- Away from home (owner): the surface pays at least 1.1 x the space-high line of that body, on top of plan 782's landing factor. A body with no launch site has no travel factor (1).
- Flying and space situations keep their factors (flying away from home unchanged).

## Pay per experiment (funds, before the star and prestige scaling)

| Place | Before | After |
|---|---|---|
| Home surface, near (under 15 km) | 1,980 | 3,080 |
| Home surface, 600 km (travel x1.99) | 1,980 | 6,119 |
| Home surface, far (1,200 km or more) | 1,980 | 9,240 |
| Home flying low | 1,320 | 4,620 |
| Home flying high | 1,980 | 7,700 |
| Home space low | 6,600 | 12,320 |
| Home space high | 7,920 | 15,400 |
| Moon space low (fixture: reach 2.0) | 26,400 | 30,800 |
| Moon space high | 31,680 | 36,960 |
| Moon surface (fixture landing 2.50) | 32,962 | 40,656 |

Both orderings hold: home near < far surface < space low < space high; moon space low < space high < surface. Pinned in `ContractVariantTests.Field_research_is_priced_by_the_science_base_the_place_and_the_situation`.

## Code

`ContractPricing.FieldResearchUnit/FieldResearchPay/FieldResearchTravelFactor`, `ResearchSubjectOption.SiteDistanceMetres` (set by `DemoFreePlaySession.ResearchSubjectsAt`, cached per body), `ContractGenerator.MakeFieldResearch`. Docs: `docs/36` 9.3.1, backlog `contract-missing-types`.
