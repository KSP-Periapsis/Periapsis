# 748 task - Tourism fares

Done in one pass by the planner (small change, two source files).

1. `sim/Contracts/ContractTuning.cs`: add `TourFareBase` 10,000, `TourFarePerTourist` 6,000, `TourTripFactor` (0.6 / 0.7 / 1.0 / 2.5), tuning rows.
2. `sim/Contracts/ContractGenerator.More.cs` `MakeTour`: fare and reputation as in the plan.
3. `tests/Periapsis.Sim.Tests/TourismRewards744Tests.cs`: new formula, example table.
4. Docs: `docs/36-contracts.md`, `docs/00-project-plan.md`.

Acceptance: sweep 0 differences; examples (1/2/3 tourists) home suborbital 9.6k/13.2k/16.8k, home orbit 16k/22k/28k, moon flyby 22.4k/30.8k/39.2k, moon orbit 32k/44k/56k, moon landing 80k/110k/140k, second-moon landing 100k/137.5k/175k (before the prestige factor); `dotnet test Periapsis.sln` two `Passed!` lines; godot builds.
