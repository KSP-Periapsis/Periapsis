# Plan 1399: Contract Configurator contracts playable: runtime tree, base parameters, requirements, registration (follow-up B of plan 1394)

**Branch:** `1399-contract-config-runtime`
**Kind:** `sim/` runtime on top of plan 1396's model, expression and validator layer; one harness scenario in `godot/`. Stock contracts are unchanged.
**Task doc:** `1399-contract-config-runtime-task.md`.
**Fixes:** nothing in `known-bugs.md`.
**Builds on:** plans 421, 790, 1120 (the contract book, rewards, Mission Control), 1394 (the census and ranking), 1396 (read `1396-contract-config-model.md` section 4, the `ConfigWorld` hooks).

## 0. Provenance

Public information only, read on 2026-11-02, all `[P]` (a wiki and a source file are not a proof). No DLL was opened.

- Wiki, https://github.com/jrossignol/ContractConfigurator/wiki: `Data-Node` (`requiredValue` default true, null blocks the offer; `uniquenessCheck` NONE, CONTRACT_ACTIVE, CONTRACT_ALL, GROUP_ACTIVE, GROUP_ALL), `Parameters` (`optional`, `hidden`, `hideChildren`,
  `completeInSequence`, `disableOnStateChange`, rewards and failure keys), and the per-type pages `ReachState-Parameter`, `Orbit-Parameter`, `HasCrew-Parameter`, `ReturnHome-Parameter` (landed or splashed on the homeworld), `NewVessel-Parameter` (launched after the accept),
  `HasAntenna-Parameter` (`RELAY` or `TRANSMIT`), `VesselParameterGroup-Parameter`, `Duration-Parameter`, `Rendezvous-Parameter` (default distance 2000), `Docking-Parameter`, `PartValidation-Parameter`, `Sequence-Parameter`,
  `CompleteContract-Requirement` (`minCount` default 1, `cooldownDuration`), `Facility-Requirement` (`minLevel` 1, `maxLevel` 3), `Any-Requirement`, `Orbit-Requirement`, `ReachSpace-Requirement`.
- Published source (MIT), https://github.com/jrossignol/ContractConfigurator/tree/master/source/ContractConfigurator: `Parameter/VesselParameter.cs` (a state per vessel; `disableOnStateChange` default false and a latched state cannot be reset; `completeInSequence` blocks the check while an earlier
  sibling is incomplete; without a group only the active vessel, or any vessel when none is active, is checked), `Parameter/VesselParameterGroup.cs` (the group is met when every child is met by one vessel, which becomes the tracked vessel; `duration` starts a timer when all children hold and is reset when they stop;
  `define` binds the vessel when the timer starts; `vessel` restricts the group to the vessels bound to a defined name), `Parameter/VesselParameter/ReachState.cs` (situation membership, inclusive limits, surface speed on the ground and in the air and orbital speed otherwise, rounded to one decimal),
  `ParameterFactory/ReachStateFactory.cs` (key defaults: `minAltitude` unbounded, `minTerrainAltitude` 0, `failWhenUnmet` false, `targetBody` the contract's). Only names, defaults and the shape of the rules were taken; every body is written over our own types.
- Config keys and node shapes are `[C]` (shipped text).

## 1. What was built

`sim/Contracts/Config/Runtime/` (namespace `Periapsis.Sim.Contracts.Config`) and `sim/Contracts/ContractEngine.Config.cs`:

| File | Holds |
|---|---|
| `ConfigContractData.cs` | what a configured contract keeps in the save (`Contract.Config`): its type name and groups, every value as evaluated at the offer, the state of each tree node by node path (state, the vessels a latched node was met by, a group's tracked vessel, a timer's end), the vessels that existed at the accept, dockings, the triggers fired |
| `ConfigValueCodec.cs` | the values of the expression language as JSON and back against a `ConfigWorld` (a body or vessel is its name or key, looked up again at load) |
| `ConfigRun.cs` | the parameter tree evaluated against the vessels: `All`, `Any`, `Sequence`, `VesselParameterGroup` (tracked vessel, `duration`, `define`, `defineList`, `vessel`), `Duration`, the per-vessel leaf state with `disableOnStateChange`, `completeInSequence`, `optional`, `failWhenUnmet`; events for `PlantFlag` and `VesselDestroyed` |
| `ConfigParameterRules.cs` | what each vessel parameter asks of one vessel: `ReachState`, `Orbit`, `ReturnHome`, `HasCrew`, `VesselIsType`, `NewVessel`, `HasCrewCapacity`, `HasResource`, `PartValidation` (simple mode and `VALIDATE`), `HasAntenna`, `Docking`, `Rendezvous` |
| `ConfigRequirements.cs` | all 23 requirement types (progress from the book's milestones and the new `ContractBook.Progress` facts, tech, parts, modules, facility level, astronauts, `CompleteContract`, `Any`, `AtLeast`, `Expression`) with `invertRequirement` |
| `ConfigContractMaker.cs` | the offer: playability check, `maxSimultaneous`, `maxCompletions`, every value evaluated once and kept, `requiredValue`, `uniquenessCheck` (retried a few times with other random picks), requirements, rewards, expiry, deadline, texts, rows |
| `ConfigRows.cs` | the rows Mission Control and the tracker show (`ParameterKind.Configured`), indented by depth, with the node's `title` or the wiki's default text |
| `ContractEngine.Config.cs` | the engine side: `ConfigContracts` and `ConfigWorldProvider`, the offer pool (one candidate per contract group), accept, the `Expression` behaviour triggers (`CONTRACT_OFFERED`, `CONTRACT_ACCEPTED`, `CONTRACT_COMPLETED_SUCCESS`, `CONTRACT_COMPLETED_FAILURE`) writing the data store, the clock (`ObserveConfig` from `Observe`), a parameter's own rewards, the docking event, the progress facts (escape, spacewalk, surface EVA, return from orbit or surface), `OfferConfigured` |
| `sim/Presentation/DemoFreePlaySession.ConfigContracts.cs` | the session's `ConfigWorld`: bodies, fleet, roster, parts, semi-major axes, masses, rotation, orbits a body can have, antenna power from the antenna summary, vessel location, facility levels, research, funds, reputation and science; the docking hook |

Changed files: `ContractModel.cs` (`ParameterKind.Configured`, `ContractParameter.NodePath`, `Contract.Config`, `ContractBook.Store`/`Defined`/`Progress`/`VesselHistory`, all saved and restored with the book and its launch snapshot), `ContractTexts.cs` (a key starting with `=` is a resolved text, not a dictionary key),
`ContractEngine*.cs` (six one-line hooks), `ConfigContractEvaluator.cs` (node paths, memo export and import, live evaluation), `ConfigWorld.cs` (settable properties and the hooks of section 3), `ConfigTypeRegistry.cs` (`Implemented` flipped; `part`, `partModule`, `partModuleType`, `contractType` are text keys: part names carry dashes),
`FlightSessionBootstrap.cs` (the lazy config set), `DemoFreePlaySession.cs` (the dock hook), `godot/Scripts/Harness/Boot/ConfigContractsCheck.cs` and its two lines in `BootFlow.cs`.

## 2. Design decisions (`[P]` from the pages above unless marked)

- A configured contract is a normal `Contract` (type name = the `CONTRACT_TYPE` name), so offers, accept, decline, cancel, deadlines, weights, `career.json`, the launch snapshot and revert, rewards through `CareerRewards`, notices and messages all work unchanged.
- **Values are frozen at the offer** (`[H]`, plan 1394): one pass over every value of the contract; the result is the saved `Values`, read back with the same evaluator (`ImportMemo`), so a random body or a chosen vessel never changes. `Expression` requirements and triggers read the data store, so they are evaluated live, never remembered.
- **Vessel parameters keep a state per vessel.** A parameter outside a group looks at every vessel (the one the player flies first). A `VesselParameterGroup` takes the first vessel for which all children hold (the tracked one first), and shows the player that vessel's states. `disableOnStateChange` defaults to false outside a group and **true inside one** `[H]`: the source's constructor says false, but GrandTours' first child (`Flying` at Kerbin, no flag) can only be met together with the later ones if a met state is kept; the packs' own `disableOnStateChange = true` lines say the same.
- `NewVessel` is any vessel (not a person) that was not there at the accept; `ReturnHome` is landed or splashed on the home body; `Orbit` applies `minAltitude`/`maxAltitude` to both apoapsis and periapsis; `HasAntenna` reads the antenna summary's relay or best combined power (our metres, which is the unit the packs' 5 000 000 means); terrain altitude uses the terrain hook (altitude itself without one).
- **Offers.** The generator draws one candidate per contract group of the packs, chosen at random among the contracts that can be made now, so 100 contract types do not crowd out the 14 stock ones `[H]`; it competes by the type's weight like any type. A contract with a type that has no runtime body is never offered (the registry's `Implemented`; `ConfigContractMaker.IsPlayable`). A value that cannot be evaluated (an unsupported function) skips the contract and says why.
- Rewards are the contract's `advanceFunds`, `rewardFunds`, `rewardScience`, `rewardReputation`, `failureFunds`, `failureReputation` (the difficulty applies as for every contract); a parameter's own reward keys pay when it completes or fails. Expiry is `minExpiry`/`maxExpiry` days (none when `maxExpiry` is absent: CommNetRelays' comment says "this contract doesn't expire"), the deadline is the `deadline` key.
- Texts: a plain text is stored as `=text`; a `#autoLOC_...` key stays a key and is rendered by the dictionary (a pack whose strings are not in the dictionary shows the key; the localisation item of the queue is independent).
- Not done and said so: `ITERATOR` reads its element at index 0 (no one-contract-per-element expansion, `DATA_EXPAND` is a type without a body), `NEXT_LAUNCH` as a `Duration` start is read as the accept, `checkOnActiveContract` is read and ignored, `Rendezvous`/`Docking` events come from the manual dock of the target (`TryDockWithTarget`), not from other merge paths, terrain altitude of a vessel without a body-fixed position is its altitude.

## 3. The `ConfigWorld` hooks (plan 1396 section 4) as filled by the session

| Hook | Filled from |
|---|---|
| `Bodies`, `Vessels` | `ContractWorldInfo` (`FleetNow`; the engine passes the observations it was just fed) |
| `Kerbals`, `Parts` | the roster and the part catalogue (unlock state from `PartAvailability`) |
| `BodyProgress`, `NextUnreached` | the contract book's milestones and progress facts (`REACHED`, `ORBITED`, `LANDED`, `ESCAPED`, `RETURNED_FROM`) |
| `SemiMajorAxisOf`, `MassOf`, `RotationPeriodOf`, `SpaceThresholdOf`, `FlyingThresholdOf` | the body records |
| `CanHaveOrbit` | `[H]`: Kolniya half the rotation period, Tundra and synchronous one; apoapsis inside the sphere of influence and periapsis above the atmosphere |
| `AntennaPower`, `VesselLocation` | the vessel's antenna summary; the body-fixed position |
| `DefinedVessel`, `Store` | the book's `Defined` and `Store` |
| `FacilityLevel`, `TechResearched`, `PartUnlocked`, `ModuleUnlocked`, `CapabilityUnlocked`, `PartHasModule`, `TerrainHeight`, `PrimaryVesselKey` | facilities, the tech state, `ContractWorldInfo`, the flown vessel |
| `CompletedContracts`, `ActiveContracts` | the book (by type name or group name) |
| left empty (later slices) | `BiomesOf` (empty), `OrbitalSurveyComplete` (false), `SubjectCollected`, `DifficultLocationsOf`, `BiomeAt`, `NodeOutputs` |

## 4. Results

`ConfigContractValidator` on plan 1394's modded copy, nine packs (the copy now also holds SCANsat, whose contract files and patches are left out of the counts by `ConfigContractCorpusTests.Read`):

| Measure | Result |
|---|---|
| types with a runtime body | **19** of 26 parameter types (slice 1), **23** of 23 requirement types, **1** of 11 behaviour types (`Expression`) |
| **playable** (ready and every type used has a body) | **43 of 102** with the nine packs alone, **42** with SCANsat installed (BaseRover gains a SCANsat requirement from its patch). Plan 1394 counted 38; its slice assignment put a few contracts that need only slice 1 and 2 types in later slices. Per pack: CommNetRelays 7, ExplorationPlus 6, GrandTours 12 (all), KSS 9 (8 with SCANsat), UnmannedContracts 6, RoverMissions 1, Tourism 2 |
| a real contract accepted and completed by meeting its parameters | GrandTours `inner_planets` and CommNetRelays `CommNetRelayMoon` (`ConfigContractRuntimeCorpusTests`); in the game by `-harness config-contracts` |
| invented configs (`ConfigContractRuntimeTests`, 10 tests) | requirement gates an offer; accepted and completed with payment; a vessel that existed before does not count; group and sequence rules; another vessel does not finish what the first started; save and load of the tree; values fixed across a save; failure by `failWhenUnmet`; `maxSimultaneous`; a type without a body is never offered; progress requirements |
| stock contracts | `FullyQualifiedName~Contract|MissionControl` with the stock install: 284 of 284; quick tier: two `Passed!` lines (1123 and 5270) |

## 5. Follow-ups

Unchanged from plan 1394 (C to G), with these notes from this run: C (kerbals and passengers) needs `HasPassengers`/`RecoverKerbal` types and the kerbal behaviours; D (waypoints and orbits) fills `BiomeAt`, `NodeOutputs` and adds the generated places; `ITERATOR`/`DATA_EXPAND` expansion belongs with E;
a Docking or Rendezvous that comes from a merge other than `TryDockWithTarget` (auto-capture) does not raise the event yet.
