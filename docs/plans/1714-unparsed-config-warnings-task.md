# 1714 task: name unparsed config files at boot

Plan: `1714-unparsed-config-warnings.md`. Branch `1714-unparsed-config-warnings` from `origin/main`.

## Blocks
- [x] Port `BootstrapData.UnparsedFileWarnings` and its call in `ReadParts` (same shape as 1711; main's `ReadParts` already had the `database` the call needs).
- [x] Port `UnparsedConfigWarningsTests.cs` unchanged (SPDX header already present).
- [x] Build `sim/` and `godot/Periapsis.Godot.csproj`: 0 warnings (`--no-incremental`, Sim tests and godot).
- [x] Quick tier: `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: Data 1346 passed; Sim 6154 passed, 1 failed, 1 skipped. The failure, `LandingPredictionEncounterSkipTests.A_prediction_on_a_star_orbit_costs_next_to_nothing_and_finds_no_landing` (308 ms against a timing limit), passes alone; the machine was loaded by other agents. The two new tests pass.
