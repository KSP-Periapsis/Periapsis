# Task 1405: Contract Configurator people and SCANsat coverage

Done:
1. Branch `1405-contract-config-kerbals` from `origin/main`.
2. People: `ConfigKerbals.cs`, `ConfigRun.People.cs`, `ConfigPerson` in the saved contract data, the host methods (`AddPeople`, `RemovePeople`, `ChangePerson`, `AwardExperience`), the roster side in the session, engine hooks at accept, completion, failure and cancel. Registry: `HasPassengers`, `RecoverKerbal`, `SpawnPassengers`, `RemoveKerbal`, `ChangeKerbalType`, `AwardExperience` flipped to `Implemented`.
3. SCANsat: the `SCANsatCoverage("type")` method, the `SCANsatCoverage` parameter, the requirements `SCANsatCoverage`, `SCANsatLocationCoverage` and `All`; `ConfigWorld.ScanCoverage` / `ScanLocationCovered` filled from `ScanPercent` / `ScanIsScanned`; `DATA_EXPAND` made as one random element; the scope fallback for `@x`.
4. Tests, `tests/Periapsis.Sim.Tests/`: `ConfigContractPeopleTests` (7), `ConfigContractScanTests` (4), `ConfigContractRuntimeCorpusTests` (+2, install tier), `ConfigContractCorpusTests` (strict assertions back, SCANsat's contract files counted: 105 types, 10 groups, 105 ready), `ConfigContractModelTests` / `ConfigExpressionTests` (the unsupported-method example is now `RemoteTechCoverage`); `ContractFixture.FakeHost` gets the people methods.
5. Plan 1394 and plan 1400 follow-up tables updated.

Not done: see plan section 4. The `-harness config-contracts` scenario was not changed or re-run; the Tourism and SCANsat checks are in the install-tier tests.

Run:
- `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` (quick tier).
- Corpus: `PERIAPSIS_KSP_INSTALL=<modded copy> dotnet test tests/Periapsis.Sim.Tests --filter "FullyQualifiedName~ConfigContract" --logger "console;verbosity=detailed"` (prints the playable list: 62 of 105).
- Stock: `PERIAPSIS_KSP_INSTALL=<stock install> dotnet test tests/Periapsis.Sim.Tests --filter "FullyQualifiedName~Contract|FullyQualifiedName~MissionControl"`.
