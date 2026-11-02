# Task 1399: Contract Configurator contracts playable (runtime tree, base parameters, requirements, registration)

Done:
1. Branch `1399-contract-config-runtime` from `origin/main`.
2. `sim/Contracts/Config/Runtime/` and `sim/Contracts/ContractEngine.Config.cs`: the saved state, the value codec, the tree evaluator, the vessel parameter rules, the 23 requirements, the offer maker, the rows, the engine hooks; `DemoFreePlaySession.ConfigContracts.cs` fills the `ConfigWorld`.
3. `ConfigTypeRegistry`: 19 parameter types, 23 requirement types and the `Expression` behaviour flipped to `Implemented`.
4. Tests, `tests/Periapsis.Sim.Tests/`: `ConfigContractRuntimeTests` (fast, 10 tests), `ConfigContractRuntimeCorpusTests` (`Tier=Install`, real GrandTours and CommNetRelays contracts), `ConfigContractCorpusTests` and `ConfigContractModelTests` updated for the new counts (SCANsat files in the modded copy are left out of the counts).
5. Harness: `-harness config-contracts` (`ConfigContractsCheck.cs`): a Career game on the modded copy, `inner_planets` offered, read and accepted in Mission Control, completed by observations; `cc-offer.png`, `cc-active.png`, `cc-archive.png`, `harness-config-contracts.json`.
6. Plan 1394's follow-up table updated (B done).

Not done: slices 3 to 7 (plan 1394 follow-ups C to G); see the plan, section 5.

Run:
- `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` (quick tier).
- Corpus: `PERIAPSIS_KSP_INSTALL=<modded copy> dotnet test tests/Periapsis.Sim.Tests --filter "FullyQualifiedName~ConfigContract" --logger "console;verbosity=detailed"` (prints the playable list).
- Stock: `PERIAPSIS_KSP_INSTALL=<stock install> dotnet test tests/Periapsis.Sim.Tests --filter "FullyQualifiedName~Contract|FullyQualifiedName~MissionControl"`.
- Harness: `godot --resolution 1600x900 --audio-driver Dummy --max-fps 30 --path godot -- -harness config-contracts -install <modded copy> -saves <temp> -content-settings <temp file> -game-settings <temp file> -out <temp>` with `PERIAPSIS_QUALITY=0`.
