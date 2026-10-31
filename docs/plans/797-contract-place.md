# Plan 797: A place for every contract that names one

**Fixes:** known-bugs entry "Mission-control harness: a completed contract must leave the tracker fails" (deleted).

## Problem

Plan 795 drew a contract's place (overlay and "View in tracking station") only for a field-research line
(`ParameterKind.ResearchSubject`). A line of another kind that names a biome, and a survey contract's waypoints, had no overlay.

## Change

- `ContractArea.Of` takes the first unfinished line of any kind with a biome; its situation is the line's goal or test situation
  (landed, splashed) before its words. Failing that, a survey contract's unfinished waypoints on one body become
  `ContractArea.Discs` (latitude, longitude, trigger range). `ContractArea` compares discs by value (it is a dictionary key).
- `ContractAreaMap.BuildDiscs`: the texels within each disc's range (great circle; waypoint longitude converted to the
  elevation maps' longitude), always the disc's own texel. The session builds it without the worker (no terrain sampling).
- The standard Science type (`ReturnScience`) names a body and a scope but no biome, so it has no place to draw. The contract the
  owner saw ("gather scientific data", splashed down in the deserts) is the field-research type, which uses the same title.

## Harness bug

`-harness mission-control` section E took the first offered Science contract, else the first offer of any type. A new game is
offered no Science contract (it needs the space milestone), so it took an offer with no science line, and `OnScience` finished
nothing: the check was wrong, not the tracker. The step now offers its own Science contract (one result, home body).

## Outcome

`-harness mission-control` passes at low quality and at normal. `CheckOtherPlaces`: a situation line (goal splashed) with a biome
gives "Splashed down in Deserts"; a survey with a 20 km and a 100 m disc and one finished waypoint gives 2 discs, 377 texels
(expected 371.9 + 1 for the small disc, 1.84 km texels), and exactly one texel north of 30 degrees for the 100 m disc.
`ContractAreaTests` pass (7 and 1 install-tier skipped).
