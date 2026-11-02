# Plan 1394: a data-driven contract layer for Contract Configurator packs (investigation)

**Branch:** `1394-contract-configurator-census`
**Kind:** investigation only. No sim or head code changed. Instruments: `docs/analysis-tools/installprobes/ContractCensus.cs` and `ContractRank.cs`
(`dotnet run --project docs/analysis-tools/installprobes -- <install> contract-census [<out.tsv>]`, then `... contract-rank <out.tsv>`).
**Replaces:** item 1 of `backlog/mod-support-queue.md`. **Builds on:** plans 421, 426, 588, 609, 777, 783, 790, 1080, 1120 (the stock contract layer), 623/660 (config database, patcher), 1387 (shape of this investigation).
**Task doc:** `1394-contract-configurator-task.md`.

## 0. Provenance and the owner's rules

- Corpus: a temp copy of the reference install with these installed through CKAN: ContractConfigurator (MIT, `LICENSE_ContractConfigurator.txt`) and the packs FieldResearch,
  KerbinSpaceStation (Bases and Stations), Tourism, CommNetRelays, AnomalySurveyor, ExplorationPlus (8 files), and from Spacetux: GrandTours, RoverMissions (Redux), UnmannedContracts.
  Plus Near Future and the Community Tech Tree. Read only. Numbers are from this copy and this build (main at 5a654a5a). ModuleManager patches were applied by our patcher before counting.
- Owner rules, 2026-11-02: public information is allowed, including the published source and wiki; never decompile or open a DLL. **No DLL was opened; no source file of Contract Configurator was read.**
  The semantics below come from the wiki pages read on 2026-11-02, all `[P]` (a wiki is not a proof): https://github.com/jrossignol/ContractConfigurator/wiki (index of parameter, requirement,
  behaviour pages), `/wiki/Expressions` (types, operators, `@` reference forms, lambdas, one-line rule), `/wiki/Data-Node` (DATA keys, `uniquenessCheck`, `requiredValue`). Config keys and node shapes are `[C]`
  (shipped text). What a parameter does when it is a behaviour of the plugin and the wiki page was not read is `[H]`, marked "SRC" where the published source would settle it.
  Pages that exist and were not read yet (the plan that builds each piece reads its own page): `.../wiki/Global-Functions`, `.../wiki/Iterators`, one page per parameter, requirement and behaviour
  (`<Name>-Parameter`, `<Name>-Requirement`, `<Name>-Behaviour`).
- The packs carry their own licences (CC BY-NC-SA for Tourism, MIT for the plugin, others by author). We read them at run time from the player's install, as for every mod: nothing from a pack enters this repo.

## 1. Parse census (denominators)

| Item | Result |
|---|---|
| `.cfg` in `ContractPacks/` and `ContractConfigurator/` | **156** (packs 123 + plugin 33); parsed **156**, failed **0** (our reader, after patching) |
| top-level nodes after patching | `CONTRACT_TYPE` **102**, `CONTRACT_GROUP` **9**, `AGENT` 21, `CONTRACT_DEFINITION` 24 (plugin: names an agent for each stock type), `CC_EXPERIMENT_DEFINITIONS` 11, `CELESTIAL_BODY` 3 (plugin biome list), `Localization` 3, plus the patch statements themselves (kept in their files after they ran) |
| contract types per pack | KerbinSpaceStation 20, Tourism 16, AnomalySurveyor 16, GrandTours 12, UnmannedContracts 12, FieldResearch 8, CommNetRelays 8, ExplorationPlus 8 (one file each), RoverMissions 2 |
| names | 102 distinct, 0 duplicates; every `CONTRACT_TYPE` has a `group` and every group is defined (0 missing) |
| size | nodes per contract: min 1, median 11, max 42 |
| patch statements in these folders that our patcher skips for an unsupported construct | **0** (all `NEEDS` ones gate on absent mods: SCANsat, OPM, RealSolarSystem, RemoteTech, Strategia, Kopernicus, AntennaRange) |

Every one of the 102 contracts therefore reaches us as an ordinary parsed node tree; nothing about the config grammar blocks a data-driven layer. (One surprise: a single-line grep of `CONTRACT_TYPE`
finds more files than nodes, because patch lines `@CONTRACT_TYPE[...]` match too.)

## 2. What the packs use (contracts using it, of 102)

Counts are contracts, not nodes; a group's features count for each member contract (a group's `DATA` and `REQUIREMENT` apply to all of them). Full tables with per-pack splits: run the instrument.

**PARAMETER (26 types; plan 1396 corrected 25):** VesselParameterGroup 55, HasCrew 53, ReachState 39, All 37, VisitWaypoint 26, VesselIsType 23, RecoverKerbal 17, Orbit 16, ReturnHome 16, HasPassengers 14,
CollectScience 13, NewVessel 10, PartValidation 10, HasAntenna 8, Docking 7, Any 6, HasCrewCapacity 6, Duration 5, ReachSpecificOrbit 5, Sequence 5, HasResource 2, Rendezvous 2, VesselDestroyed 2,
Monolith 1 (the AnomalySurveyor plugin), PerformOrbitalSurvey 1, PlantFlag 1. Notable keys: `completeInSequence`, `disableOnStateChange`, `hideChildren`, `optional`, `define`/`defineList` (VesselParameterGroup binds a vessel to a name).

**REQUIREMENT (23 types):** Expression 36, ReachSpace 27, CompleteContract 26 (with `minCount`, `cooldownDuration`, `checkOnActiveContract`), Orbit 22, Any 17, FlyBy 12, Facility 8, PartModuleUnlocked 5, FirstLaunch 4, Landing 4, Escape 2,
PartUnlocked 2, TechResearched 2, then one each: AtLeast, Docking, HasAstronaut, PartModuleTypeUnlocked, Rendezvous, ReturnFromOrbit, ReturnFromSurface, Spacewalk, SplashDown, SurfaceEVA. `invertRequirement` is common.

**BEHAVIOUR (11 types):** WaypointGenerator 27, Expression 18, DialogBox 16, SpawnPassengers 14, OrbitGenerator 5, then one each: AwardExperience, ChangeKerbalType, ChangeVesselOwnership, RemoveKerbal, SpawnKerbal,
SpawnVessel. Sub-nodes: `WAYPOINT` (22 contracts), `CONTRACT_COMPLETED_SUCCESS` (17, the trigger of an Expression behaviour), `DIALOG_BOX` with `TEXT`/`INSTRUCTOR`/`KERBAL`/`IMAGE`/`BREAK` (16), `RANDOM_ORBIT` 5,
`PQS_CITY` 3, `RANDOM_WAYPOINT` 3, `RANDOM_WAYPOINT_NEAR` 1, `PARAMETER_COMPLETED` 1, `VALIDATE` 1, `DATA_EXPAND` 2.

**DATA types:** CelestialBody 53, bool 38, int 37, double 29, List<CelestialBody> 26, string 24, Vessel 22, List<AvailablePart> 16, List<ScienceSubject> 9, List<Vessel> 7, Location 7, ScienceRecoveryMethod 5, Biome 4, Kerbal 4,
List<Kerbal> 4, List<ScienceExperiment> 4, ScienceSubject 4, plus 10 more types used by 1 or 2. `ITERATOR`: ScienceSubject 4, CelestialBody 2, ExperimentSituations 1, int 1.

**Contract keys:** title, synopsis, completedMessage, group, name (102 each), rewardFunds, rewardReputation (101), description 90, targetBody 90, genericTitle 78, prestige 75, maxSimultaneous 71, genericDescription 70, rewardScience 68,
agent 66, advanceFunds 62, cancellable and declinable 52, failureReputation 50, failureFunds 38, maxCompletions 37, min and maxExpiry 32, deadline 21, autoAccept 5. All already have a counterpart in the stock rewards, expiry and state machine.

**Expression language (what a loader must implement):**
- Reference forms (all four used): `@x` sibling 63 contracts (357 uses), `@/x` from the root 80 (539), `@Group:x` 38 (183), `@../x` 2 (3). Any value may be an expression; text values embed `@refs` and method calls.
- Operators: comparison 69, lambda `=>` 67, `&&` 50, `?:` 43, `||` 27, `* / %` 25, list literal `[a, b]` 7 (all the wiki's operator set; no `$` data-store read was seen in these packs, only the `Expression` behaviour that writes one, 18 contracts).
- Global functions (27 distinct): Random 69, HomeWorld 53, AllVessels 26, Prestige 22, AllBodies 18, AllParts 16, OrbitedBodies 13, ReachedBodies 13, Log 12, Pow 12, Sun 5, the science set (AllScienceSubjectsBy... 7 variants, AvailableExperiments, DifficultScienceSubjects...) 9 contracts, LandedBodies 2, Vessel 2, Min, Max, NewKerbal, NewKerbalWithTrait, NewKerbals, RandomKerbalName, NextUnreachedBody, MainKSCBiomes.
- Methods (74 distinct): Where 67, Count 44, Random 41, Parent 30, CelestialBody 29, IsPlanet 27, IsMoon 24, SelectUnique 23, Children 21, Contains 21, ExcludeAll 21, VesselType 21, CrewCapacity 18, IsHomeWorld 17, Name 17, IsUnlocked 16, SemiMajorAxis 16,
  Exclude 15, CrewCount 14, Concat 13, HasSurface 13, CanHaveKolniyaOrbit/CanHaveTundraOrbit 12, IsOrbiting 12, IsLanded 10, Print 10 (a log call), then a tail of 1 to 9 (science, waypoints, latitude and longitude, antenna power, biome, radius, string helpers). `SCANsatCoverage` 8 (all one group of FieldResearch).
- DATA semantics from the wiki: `requiredValue` (null blocks the offer), `uniquenessCheck` NONE / CONTRACT_ACTIVE / CONTRACT_ALL / GROUP_ACTIVE / GROUP_ALL, `hidden`, `title`. The expression of a DATA is evaluated while the offer is generated (a vessel, a body or a random pick is chosen and then fixed for the contract's life) `[H]`, SRC.

## 3. How close the stock layer is

`sim/Contracts` (6,150 lines) is **typed and hand-coded**: `ContractGenerator*.cs` has one function per install type (Flag, Test, Satellite, Science, Recovery, Explore, ARM, Sentinel, comets, Base, Station, Survey, Tour, ...), the contract holds
a **flat** list of `ContractParameter` of 18 `ParameterKind`s (`ReachSituation`, `PlantFlag`, `ReturnScience`, `TestPart`, `ReachOrbit`, `HasPart`, `RescuePerson`, `SurveyPoint`, `BuildVessel`, `HasResource`, `HasCrewTrait`,
`ReturnPeople`, `RecoverPart`, `ResearchSubject`, `DeliverAsteroid`, `MapAsteroids`, `MapComets`, `SampleComet`), the engine is fed one `VesselObservation` per vessel per second (body, situation, altitude, speed, orbit, crew, traits, parts, resources,
capabilities, biome, body-fixed position, pid) and discrete events (flag, science, recovery, experiment, parts lost, person lost, mapped objects), and `ContractBook` saves it all as JSON. Rewards go through `CareerRewards`; a texts table keys the install's `#autoLOC_` strings;
`ContractWorldInfo` hands the generator the world (bodies, unlocked parts, fleet, science subjects, terrain height, comets). Mission Control, map markers (`ContractAreaMap`, `ContractTargets`) and the editor panel read the contract through its parameters.

What is **missing for a Contract Configurator layer** (large first, all `[H]` about size):
1. A **nested parameter tree** with per-node state and `completeInSequence` / `optional` / `hideChildren` / `disableOnStateChange` (today: flat list, ordering is implicit in the kind). Needed by every contract (VesselParameterGroup 55, All 37).
2. A **vessel binding** per group (`VesselParameterGroup` + `define`): which vessel satisfies this subtree, and the "associated" vessel being remembered. We have the vessel key (plan 777) and the engine matches observations per parameter; a group-level binding is new.
3. The **expression language** and a generation-time evaluator over a typed value model (CelestialBody, Vessel, Kerbal, AvailablePart, ScienceSubject, Location, lists, enums, Duration). Nothing like it exists; contract generators are C#.
4. A **requirement checker** over our progress data. Close: plan 588's progress tree has launched, space, orbit, flyby, landed, flag, splashed, science-from; facilities (`FacilityLimits`), tech and part unlocks (`TechRules`) and the contract history in the book exist. Missing: escape, spacewalk, surface EVA, docking, rendezvous, "returned from" milestones, `cooldownDuration`, `minCount`.
5. **Behaviours** and their triggers (`CONTRACT_COMPLETED_SUCCESS`, `PARAMETER_COMPLETED`, on accept/complete/fail): waypoints and orbits are generated, passengers are added to a vessel, a vessel is spawned, a dialog is shown, a data-store value is written. We have spawning of a stranded person/part (plans 421, 609), asteroids, and waypoints with a terrain-aware map marker (426, 548, 587, 814); not passengers, not an arbitrary spawned vessel, not a dialog.
6. A **data store** (`$name` values persisted in the save).
7. The contract's registration beside our types: weights, prestige, expiry, `maxSimultaneous`, agent, an offer's rows in Mission Control that come from the tree instead of a typed record, save/revert of the tree state (`career.json` already saves the book and a launch copy).

## 4. Feature to our sim (exists / small / large)

| Feature | Contracts | State |
|---|---|---|
| ReachState (situation, altitude and speed bands, body) | 39 | small: `ReachSituation` + `TestPart` constraints cover situation, altitude, speed |
| Orbit, ReachSpecificOrbit (apoapsis, periapsis, inclination, eccentricity, deviation) | 16 + 5 | exists: `ReachOrbit` (+ small for eccentricity) |
| HasCrew (counts, trait, experience), HasCrewCapacity, HasResource, PartValidation, HasAntenna, VesselIsType | 53, 6, 2, 10, 8, 23 | small: observations already carry crew, traits, capacity, resources, parts, capabilities, type; antenna power is new `[H]` (CommNet exists) |
| NewVessel, ReturnHome, RecoverKerbal, PlantFlag, Duration, VesselDestroyed | 10, 16, 17, 1, 5, 2 | small each: launch-after-accept key (`SnapshotExclusions` exists), `OnRecovered`, `RescuePerson`, `OnFlagPlanted`, `Tick`, `OnPartsLost` |
| Docking, Rendezvous | 7, 2 | small: sim has docking; the contract engine has no event for it yet; distance from body-fixed positions |
| VisitWaypoint + WaypointGenerator (+ RANDOM_WAYPOINT, PQS_CITY, WAYPOINT) | 26, 27 | medium: `SurveyPoint` and the `ContractArea` markers do places; a generator that is data-driven (random near, named site, altitude) is new |
| CollectScience (+ science DATA, iterators) | 13 | medium: `ResearchSubject` and the science ledger do subjects; generic `Where` over subjects and `ScienceRecoveryMethod` are new |
| HasPassengers + SpawnPassengers / SpawnKerbal / RemoveKerbal / ChangeKerbalType / AwardExperience | 14 + 14 + 4 | medium: crew roster exists; a passenger that is not crew (a tourist), added to a vessel on accept or launch and removed on completion, is new; `ReturnPeople` (tours) is the nearest |
| OrbitGenerator / SpawnVessel (+ ORBIT, VESSEL) / ChangeVesselOwnership | 5 / 1 / 1 | medium: spawn of a person or part in orbit exists (rescue, recovery), asteroids exist; an arbitrary spawned vessel from a craft file or flags is new |
| DialogBox (+ INSTRUCTOR, KERBAL, IMAGE) | 16 | small to medium: our messages and toasts; the instructor portrait is game art (read from the install if present) `[H]` |
| Requirements ReachSpace, Orbit, FlyBy, Landing, FirstLaunch, Facility, PartUnlocked, TechResearched, CompleteContract, Any, AtLeast, Expression | 27, 22, 12, 4, 4, 8, 2, 2, 26, 17, 1, 36 | small each against plan 588 / `TechRules` / `FacilityLimits` / the book; Expression follows the language |
| Requirements Escape, Spacewalk, SurfaceEVA, Docking, Rendezvous, ReturnFrom*, SplashDown, HasAstronaut | 12 total | small: new progress keys |
| Expression language: parser, typed values, lambdas, ~27 global functions, ~74 methods, `@` forms | 80+ | **large** (one plan), specified by the wiki, testable on the 102 contracts |
| Data store, DATA_EXPAND, VALIDATE, Print | 18, 2, 1, 10 | small |
| `SCANsatCoverage(...)` | 8 (one FieldResearch group) | other mod: SCANsat (queue item 2). A stub that answers from stock map knowledge is a design choice the owner takes |
| `Monolith` parameter, AnomalySurveyor's own DLL | 1 | other mod's plugin: not generic; skip (its sibling 15 contracts are playable without it) |

## 5. Playable counts by slice (the instrument's table, ranked)

`ContractRank` assigns every feature of every contract to a slice and counts the contracts whose features all fall in the slices built so far. Slices:
1 core (tree, expression language, base parameters, body/vessel/part queries); 2 progress requirements, iterators, data store, Expression behaviour; 3 waypoints and generated orbits; 4 kerbals, passengers, spawned vessels;
5 science subjects; 6 dialog behaviour, `DATA_EXPAND`, `VALIDATE`; 7 other mods (SCANsat) and Monolith.

| Built | Playable of 102 | Added |
|---|---|---|
| 1 + 2 (the minimum: slice 1 alone makes 3, every contract has a requirement) | **38** | 38 |
| + 4 passengers and kerbals | 55 | 17 (mostly Tourism and KSS) |
| + 3 waypoints and orbits | 70 | 15 |
| + 6 dialog, expand, validate | 86 | 16 (AnomalySurveyor 15) |
| + 5 science subjects | 93 | 7 |
| + 7 (SCANsat, Monolith) | 102 | 9 |

By exact need beyond core: slice 2 only 35, +4 15, +3 11, +3+6 10, +5 6, +3+4+6 5, and 9 that need slice 7. Standalone on top of 1+2: slice 4 gives 17, slice 3 gives 11, slice 5 gives 6, slice 6 gives 1 (but 16 once 3 is there).
Per pack after 1+2: GrandTours 12 of 12, ExplorationPlus 6 of 8, CommNetRelays 7 of 8, UnmannedContracts 6 of 12, KSS 4 of 20, RoverMissions 1 of 2, Tourism 2 of 16, AnomalySurveyor 0 of 16, FieldResearch 0 of 8.
Whole packs reached: GrandTours, CommNetRelays and ExplorationPlus with 1+2 (ExplorationPlus needs slice 5 for two files, CommNetRelays slice 3 for one); UnmannedContracts with +3; Tourism with +4; KSS with +3, +4 and +6 for the last one; AnomalySurveyor with +3 and +6; FieldResearch with +5 and the SCANsat decision.

## 6. Design (generic, data-driven)

- **Data layer (`data/ContractConfig`):** `ConfigDatabase` already gives the 102 + 9 nodes after patching. A typed model (`ConfiguredContractType`: keys, groups with inheritance, DATA, REQUIREMENT, PARAMETER tree, BEHAVIOUR) and a **validator** that reports with file and line what a loader cannot read (unknown type name, unresolved `@ref`, cycle) as `Problems`, like `ContractsCatalogue`. Pinned by a corpus test: 156 of 156 files, 102 of 102 types resolve, zero unknown nodes under the supported set.
- **Expression language (`sim/Contracts/Config/Expr`):** a parser to an AST (cached per value string), a small typed value model, a registry of functions and methods by name (each one a one-line C# lambda over our world interfaces), an evaluator with the three scopes (`@x`, `@/x`, `@../x`, `@Group:x`) and a cycle check. Evaluated at generation (DATA, rewards, targetBody, texts) and at runtime for `Expression` requirements and behaviours. Unknown function: the contract type is **listed inert with the reason** (as unknown modules are, plan 663), never half-run.
- **Runtime:** `ConfiguredContract` is a contract kind beside the typed ones: its saved state is the resolved DATA values (the chosen body, vessel id, kerbals, the generated waypoints and orbit) plus a tree of node states; parameter nodes implement `Observe(VesselObservation)` and event hooks over what the engine already receives, so no new input path is needed for slices 1 and 2. Register through the existing generator as one more type per `CONTRACT_TYPE` (weight, prestige, expiry, `maxSimultaneous`, `maxCompletions`, uniqueness), rewards through `CareerRewards`, rows in Mission Control from the tree.
- **Behaviours** are listeners on state changes (`onState`: accepted, completed, failed, parameter completed) and one-shot generators at the offer; each is a small class with a registry like the parameters.
- **Same design for the packs on CKAN beyond these nine** `[H]` (no dependency count could be read; CKAN-meta pages were not fetched): every pack named "Contract Pack: ..." and the packs of other authors in the same format build on the same node set. What they add beyond this census is new parameter or function names; the validator's "unknown" list is the measure of what a newly installed pack still needs, which turns each missing name into one small item.

## 7. Recommended first slice and the ranked follow-up (one plan each)

**First slice (plans A and B), value 38 of 102 contracts fully playable, one whole pack (GrandTours 12) and most of two more (CommNetRelays 7 of 8, ExplorationPlus 6 of 8) and half of UnmannedContracts:**

| # | Plan | Size | Unlocks (cumulative) |
|---|---|---|---|
| A | **Data model, validator and expression language** (no gameplay): parse all 102 types, evaluate every DATA, reward, title and requirement against a fake world, report unsupported names. Includes slice 2's data store. **Done: plan 1396** (102 of 102 read, 94 ready, 8 blocked only by `SCANsatCoverage`, 0 playable; the corpus has 26 parameter types, not 25). | large | the measure for everything after; 0 playable |
| B | **Runtime tree, base parameters, requirements, registration** (ReachState, Orbit, HasCrew, VesselParameterGroup, All/Any/Sequence, ReturnHome, NewVessel, VesselIsType, Duration, PartValidation, HasResource, Docking, Rendezvous, the progress requirements, Expression behaviour, Mission Control rows, save/revert) **Done: plan 1399** (19 parameter types, all 23 requirement types and the Expression behaviour have bodies; **43 of 102 playable** by the registry's own count with the nine packs, 42 with SCANsat in the copy, against the 38 estimated here; GrandTours 12 of 12; a GrandTours and a CommNetRelays contract accepted and completed in tests, one in Mission Control by `-harness config-contracts`) | large | **38** (measured 43) |
| C | **Kerbals and passengers** (HasPassengers, SpawnPassengers, SpawnKerbal, RemoveKerbal, ChangeKerbalType, AwardExperience, RecoverKerbal, NewKerbal functions) **Done: plan 1405** (all but SpawnKerbal, which places kerbals by PQS city and waits for D; with the SCANsat types of S2 the registry's count went from **42 to 62 of 105** with SCANsat installed: Tourism 14 of 16, KSS 13 of 20; a real Tourism contract accepted, flown and completed in a test) | medium | +17 = 55 (Tourism, KSS) (measured +20, 3 of them SCANsat's own) |
| D | **Waypoints and generated orbits** (VisitWaypoint, WaypointGenerator and its three random forms, PQS_CITY, OrbitGenerator, ReachSpecificOrbit, `Location`/`Waypoint` types). **Waypoint half done: plan 1415** (62 to 69 of 105; orbits remain) | medium | +15 = 70 (UnmannedContracts, KSS, Tourism rest) |
| E | **Dialog behaviour, DATA_EXPAND, VALIDATE, spawned vessel (SpawnVessel, ChangeVesselOwnership)** | small to medium | +16 = 86 (AnomalySurveyor) |
| F | **Science subjects** (CollectScience, ScienceSubject/Experiment DATA and iterators, `AllScienceSubjectsBy...`, `ScienceRecoveryMethod`) | medium | +7 = 93 (FieldResearch needs F and G) |
| G | **SCANsat coverage** (queue item 2 of `mod-support-queue.md`, or a decided stand-in answer) | other mod | +9 = 102 |

Value per size: C (17 for medium) beats D (15 for medium), then E (16 for small to medium, but only after D). C before D is the cheapest order; D and E together are the AnomalySurveyor pack.

## 8. Risks and open questions

- A's size is the risk: the language is specified on the wiki but the semantics of each method (e.g. `Where` on a list of bodies, `ExcludeAll`, `SelectUnique` with `uniquenessCheck`) are `[P]` and come from page reads in plan A; keep the evaluator strict (unknown means inert).
- Evaluation timing: a DATA is evaluated at generation and stored `[H]`; a contract whose value must be valid at accept (a vessel that exists then) needs the re-check CC does at the offer `[H]`, SRC.
- Texts: the packs write plain English; `Localization` nodes (3) and `#cc....` keys exist for the plugin's own agents, so the language-support backlog item (queue, 2026-11-02) is independent.
- Agent flags and logos (`logoURL`, art) are pack art: read from the install if present, never shipped.
- Not measured: how many CKAN packs there are and which names they add (no dependency counts); the census is nine packs, 102 types.
