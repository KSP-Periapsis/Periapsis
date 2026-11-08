# 1564-flats-side-slopes-task.md

Task doc for plan 1564 (done in one pass by the owner's pre-approval).

1. Measure the slope of the flats' sides before (`SmallMoonFlatsTests.Flats_edge_sides_have_a_range_of_slopes`, ray method in the plan).
2. `FlatsEdgeProfile` (signed distance field, width from the stored term's ruggedness, `[H]`), `PlanetNoiseTerm.RuggednessUnit`, `RegisterSmallMoonFlats`, cache tag.
3. Measure after; tune the three widths and the ruggedness breakpoints until most sides are gentler and some steeper.
4. Delete the known-bugs entry; one `bodylook` picture with the sun high.
