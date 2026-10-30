# Task 768: no home-surface science

1. `sim/Contracts/ContractGenerator.cs` `MakeScience`: Surface option only when `!b.IsHome && book.Has("Land:" + b.Name)`.
2. Delete the backlog bullet in `docs/plans/backlog/contract-rebalance.md`.
3. Test `tests/Periapsis.Sim.Tests/ScienceHomeSurface768Tests.cs`.
4. Quick tier tests, build godot with 0 warnings.
