# Plan 1405: Contract Configurator people (follow-up C of plan 1394) and SCANsat coverage in the contract layer (S2 of plan 1400)

**Branch:** `1405-contract-config-kerbals`
**Kind:** `sim/` runtime on top of plans 1396 and 1399; `tests/`. No head change (the session fills two new `ConfigWorld` hooks and five host methods). Stock contracts are unchanged.
**Task doc:** `1405-contract-config-kerbals-task.md`.
**Fixes:** nothing in `known-bugs.md`.
**Builds on:** plan 1394 (ranking), 1396 (model), 1399 (runtime), 1400 (SCANsat investigation, S2), 1402 (`ScanCoverage`; its query API is only read).

## 0. Provenance

Public information only, read on 2026-11-02, all `[P]`. No DLL was opened.

- Wiki, https://github.com/jrossignol/ContractConfigurator/wiki: `SpawnPassengers-Behaviour` (`count` default 1, `kerbal` list instead of count, `kerbalType` default Tourist, `removePassengers` default true: removed when the contract completes), `HasPassengers-Parameter` (`count` 0 = all, `index`, `kerbal`),
  `RecoverKerbal-Parameter` (met when the kerbal "goes back in to the available list at the astronaut complex"; `kerbal`, `index`), `AwardExperience-Behaviour` (`experience` default 1, `kerbal`, `parameter`, `awardImmediately`), `SpawnKerbal-Behaviour` (`KERBAL` nodes, `addToRoster`, `owned`),
  `All-Requirement` (met when every child is), `SCANsatCoverage-Parameter` (`targetBody` default the contract's, `coverage`, `scanType` one of the nine names), `SCANsatCoverage-Requirement` (`minCoverage` default 0, `maxCoverage` default 100, `scanType`),
  `SCANsatLocationCoverage-Requirement` (`latitude`/`longitude` or `pqsCity`, `scanType`).
- Published source (MIT), https://github.com/jrossignol/ContractConfigurator/tree/master/source/ContractConfigurator: `Behaviour/SpawnPassengers.cs` (the passengers are made when the contract is accepted, existing roster kerbals named in the list are reused, the rest are generated as tourists; the loading dialog is offered on the launch pad of the
  home world; on completion they are removed only when `removePassengers`, and always on cancel, decline, deadline and withdrawal), `Parameter/VesselParameter/HasPassengers.cs` (a vessel meets it when its crew holds every listed passenger; with no list it is never met).
  Only names, defaults and the shape of the rules were taken. The SCANsat integration is not in that tree (404); the SCANsat contract files in the install and the mod's localisation (`#cc.scansat.*` in `GameData/ContractConfigurator/Localization/en-us.cfg`, `[C]`) give the text of the rows.
- Config keys, node shapes and the contract files are `[C]` (shipped text of the modded copy of plan 1394 with SCANsat 21.1.0.0).

## 1. What was built

| File | Holds |
|---|---|
| `sim/Contracts/Config/Runtime/ConfigKerbals.cs` | the people behaviours: `Spawn` (at the accept: the `SpawnPassengers` behaviours make their people, the roster takes them, the names a contract only refers to are noted), `Finish` (the contract is over: made people leave the roster; on failure or cancel all, on success those of a behaviour whose `removePassengers` is true), `Run` (`RemoveKerbal`, `ChangeKerbalType`, `AwardExperience` on their `onState`, default the contract's success) |
| `sim/Contracts/Config/Runtime/ConfigRun.People.cs` | `HasPassengers` helpers, `RecoverKerbal`, the `SCANsatCoverage` parameter, who has been away (`TrackPeople`), what `@/SpawnPassengers.Kerbals()` reads |
| `ConfigContractData.cs` | `ConfigPerson` and the saved `People`, `Watched`, `Away` of a contract (round trip with the book) |
| `ContractWorld.cs` | `IContractHost` gets `AddPeople`, `RemovePeople`, `ChangePerson`, `AwardExperience` (default no-ops) and `ContractPerson` |
| `ContractEngine.Config.cs`, `ContractEngine.cs` | the accept makes the people (and refuses when they cannot join the roster), `Complete` / `Fail` / `Cancel` release them, the success trigger runs the people behaviours, `ConfigHeldPeople` |
| `DemoFreePlaySession.ConfigContracts.cs`, `.Contracts.cs` | the roster side: tourists (or crew of a trait) added, removed at once or when back, made crew, experience points (`extraXP`); kerbal status in `ConfigWorld.Kerbals`; `ScanCoverage` and `ScanLocationCovered` from `ScanPercent` and `ScanIsScanned` (plan 1402); the sweep of finished tourists keeps the people of active configured contracts |
| `ConfigRequirements.cs` | requirements `All`, `SCANsatCoverage`, `SCANsatLocationCoverage` |
| `ConfigContractMaker.cs`, `ConfigScopeIndex.cs` | `DATA_EXPAND` (see 2), a plain `@x` looks in the nodes above when the node does not define it |
| `ExprLibrary.*`, `ConfigWorld.cs`, `ConfigTypeRegistry.cs`, `ConfigRows.cs` | `SCANsatCoverage("type")` on a body (percent), a larger name pool for made-up people (names are roster identities, so none repeats), the new types and their keys, row texts |

## 2. Design decisions

- **People are in the roster from the accept** (`[P]` source). A configured contract's passengers are made once, kept in the contract's data (`People`, in `SpawnPassengers` order, which is what `HasPassengers index/count` counts by) and survive a save.
  A named kerbal who is already a real crew member is reused and never removed (`Type = "Existing"`).
- **No loading dialog** `[H]`. The original offers the passengers on the launch pad of the home world. Here they are seat-able tourists in the roster and the player seats them in the editor, the way the stock tour's tourists are seated (plan 426/744). An `Applicant` or `Unowned` passenger
  (KSS PayloadSpecialist) is also a seat-able tourist, since nothing else could board it; `kerbalType = Crew` makes a crew member of the trait named (FieldResearch Scientist).
- **`HasPassengers`**: the vessel's crew holds every passenger asked for (`kerbal` list, else `index` and `count`); a latched state inside a group like every vessel parameter (plan 1399).
- **`RecoverKerbal`** `[H]` for the "away" rule: met when each person (the `kerbal` list, else the contract's made people from `index`) has been away (seen aboard a vessel or outside since the accept) and is back in the roster and aboard nothing; a person the game already took out of the roster counts as back.
  Failed when one of them is killed. Without the rule a freshly made tourist, who is "available", would complete it at once.
- **`onState`** of the people behaviours defaults to the contract's success; `CONTRACT_COMPLETED` is read as success `[H]` (SpaceCamp's `ChangeKerbalType` uses it to make the candidates crew). `AwardExperience` adds points to the save's `extraXP` (immediately, `awardImmediately` is read and ignored).
- **SCANsat**: `SCANsatCoverage` parameter is met at `coverage` percent or more `[H, inclusive]`; the requirement is met between `minCoverage` and `maxCoverage` inclusive `[H]`; the method returns the percent. `SCANsatLocationCoverage` asks `ScanIsScanned` for the point; no scan type defaults to the anomaly scan `[H]`
  (the packs write none and their titles say "anomaly scanner"); a `pqsCity` has no position source yet and makes the contract unmakeable (follow-up D). An unknown scan type is an error, never a silent 0. Without SCANsat installed nothing changes: the packs gate these on `NEEDS[SCANsat]`.
- **`DATA_EXPAND`** `[H]`: the original makes one contract per element; the offer pool makes one per type, so one element is picked at random (the list is read at a random index, modulo its length, fixed with the other values). Two expands in one contract (SCAN_Trivial: body and scan type) share the index.
- **A plain `@x` that the node itself does not define** is looked for in the nodes above it `[H]`: SCANsat's patches write `@targetBody` in the title of a requirement.

## 3. Results

`ConfigContractValidator` on plan 1394's modded copy (nine packs plus SCANsat 21.1.0.0, `PERIAPSIS_KSP_INSTALL` set to it):

| Measure | Before (main) | After |
|---|---|---|
| contract types / groups read | 102 / 9 (SCANsat's 3 / 1 left out of the count) | **105 / 10**, reader problems 0 |
| ready (every name known and every value evaluates) | 82 of 102 | **105 of 105** |
| every problem kind of plan 1396's strict list | non-zero with SCANsat (the test skipped them) | **0** (the strict assertions are back with SCANsat installed) |
| playable (every type used has a runtime body) | **42** of 102 | **62 of 105** (the 3 SCANsat contracts, BaseRover and BaseScan, and 14 Tourism contracts among them) |
| types without a runtime body | 10 parameter/behaviour types | WaypointGenerator, VisitWaypoint, OrbitGenerator, ReachSpecificOrbit, ChangeVesselOwnership, SpawnKerbal, SpawnVessel, CollectScience, DialogBox, Monolith |
| per pack | Tourism 2, KSS 8, FieldResearch 0 | Tourism 14 of 16 (InvestorTour and SubOrbital need waypoint types of slice 3; InvestorTour also SpawnKerbal on a PQS city), KSS 13 of 20 (CrewRotation, MedicalEmergency, PayloadSpecialist, BaseRover, BaseScan gained), SCANsat 3 of 3 |

Plan 1394 estimated 55 to 60 with slice 4 alone; the measure is 62 because the SCANsat types came with it. FieldResearch (8 contracts) is still not playable: it needs `CollectScience` (follow-up F).

| Check | Result |
|---|---|
| a real Tourism contract (`Tourism_LowOrbit`) accepted: tourists in the roster, flown with a pilot for an hour in low orbit, brought home, tourists out of the roster again | `ConfigContractRuntimeCorpusTests` (install tier) |
| SCANsat's `SCAN_Trivial` made while coverage is under its limit, completed at 75 percent; KSS `BaseScan` offered at 10 percent coverage and not at 90 | same file |
| invented configs | `ConfigContractPeopleTests` (7: roster at accept, carried, recovered and removed; cancel removes; refused accept; a death fails; a named passenger who stays is made crew and given experience; save and load; unique names), `ConfigContractScanTests` (4) |
| stock contracts | unchanged (see the task doc for the test counts) |

## 4. Not done, with reasons

- `SpawnKerbal` (one contract, InvestorTour, places kerbals by PQS city offsets: follow-up D), `KerbalDeaths` (named in the task brief, no contract of the corpus uses it).
- The loading dialog and a loading rule at the launch pad (a passenger can be seated anywhere the editor lets the player).
- `HasPassengers` has no "fewer than" form (the wiki documents none).
- A roster kerbal who left the roster by being swept (a tourist back home) counts as recovered; a tourist kept by `removePassengers = false` and flown home by a later contract is held only while a contract names him (`Watched`).
- Two `DATA_EXPAND` nodes of one contract share one random index.

## 5. Follow-ups

Plan 1394's table (C done) and plan 1400's table (S2 done) are updated. Next by value: D (waypoints, generated orbits, PQS cities: then InvestorTour, UnmannedContracts, KSS rest), F (science subjects: FieldResearch 8), E (dialogs, `SpawnVessel`).
