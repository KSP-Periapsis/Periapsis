# Task 1567: landing prediction cost on a star orbit

1. `LandingPrediction.FindImpact`: return null at once when `TwoBody.PeriapsisRadius(a, e)` is finite and over `high` (the walk's ground ceiling).
2. Test `LandingPredictionEncounterSkipTests` (cost under 5 ms a call on a star orbit; under, near and over the ceiling).
3. Remove the known-bugs entry; plan 1567 names it on its `Fixes:` line.

Run: the quick tier plus `LandingPrediction386Tests`, `LandingAids386Tests`, `NodesOnLaterPatchesTests`, `LandingPredictionEncounterSkipTests`.
