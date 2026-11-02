# Plan 1396: contract-config data model, validator and expression language (follow-up A of plan 1394)

**Branch:** `1396-contract-config-model`
**Kind:** `sim/` library, no gameplay, no head change. Builds on plan 1394 (the census and the ranked follow-ups) and the stock contract layer (plans 421, 790, 1120, `sim/Contracts`).
**Task doc:** `1396-contract-config-model-task.md`.
**Fixes:** nothing in `known-bugs.md`.

## 0. Provenance

Public information only, as the owner allows. Read on 2026-11-02, all values `[P]` (a wiki and a source file are not a proof):

- Wiki: https://github.com/jrossignol/ContractConfigurator/wiki/Expressions (grammar, operator precedence, `@` forms, lambdas), `/wiki/Global-Functions` (a short page: funds, reputation, science, time),
  `/wiki/Data-Node` (DATA keys), `/wiki/Iterators`, `/wiki/Expression-Behaviour` (store variables: written bare, read with `$`).
- Published source (MIT): the registrations of every function and method, read from `source/ContractConfigurator/ExpressionParser/Parsers/Classes/*.cs`
  (`CelestialBodyParser`, `VesselParser`, `PartParser`, `KerbalParser`, `PrestigeParser`, `DurationParser`, `LocationParser`, `OrbitParser`, `WaypointParser`, `Science/{Biome,Experiment,Subject}Parser`, ...) and
  `Parsers/SimpleTypes/{Numeric,List,String,Enum,Boolean}ExpressionParser.cs`, at https://github.com/jrossignol/ContractConfigurator/tree/master/source/ContractConfigurator/ExpressionParser.
  Only the names, receiver types, argument counts and the numeric helpers (`Random(min,max)` is a continuous draw converted to the target type, `Round(v,p)`, `Log(a,b)`) were taken; every body here is written over our own types.
  No DLL was opened.
- Config keys and node shapes are `[C]` (shipped text of the nine packs of plan 1394). Anything stated about what a parameter does at run time is for follow-up B.

## 1. What was built (`sim/Contracts/Config/`, namespace `Periapsis.Sim.Contracts.Config`)

| File | Holds |
|---|---|
| `ConfigContractModel.cs` | `ConfigContractNode` (one typed tree for `CONTRACT_TYPE`/`CONTRACT_GROUP`, `PARAMETER`, `REQUIREMENT`, `BEHAVIOUR`, `DATA`, `DATA_EXPAND`, `ITERATOR` and every other node, with every key and line), `ConfigContractType`, `ConfigProblem` and its kinds |
| `ConfigContractLoader.cs` | `ConfigContractSet`: reads the 102 + 9 nodes from `ConfigDatabase` (after patching); reports a missing name, a duplicate, a missing or self-containing group |
| `ConfigTypeRegistry.cs` | the 26 parameter, 23 requirement and 11 behaviour type names of the corpus with their slice (plan 1394 section 5), keys and sub-nodes, and `Implemented` (the progress meter that follow-ups flip); the contract keys and which of them are prose or typed |
| `ConfigScopeIndex.cs` | what `@x`, `@/x`, `@../x`, `@Group:x`, `@A/B/x` point at; the values of a `DATA`/`ITERATOR` child belong to the node it sits in |
| `ConfigContractEvaluator.cs` | evaluates a contract's keys, DATA values and node keys against a world, once each (cycle check; DATA converted to its `type`; contract keys to theirs) |
| `ConfigContractValidator.cs` | the validator and the progress meter (section 3) |
| `Expressions/ExprParser.cs`, `ExprAst.cs` | the language: literals, durations (`10d`, `2m`, `1y`, Kerbin calendar), `@`/`$` references, calls, methods, list literals, lambdas, ternary, `&& \|\|`, comparison, arithmetic; the text form (embedded `@` chains, "Visit @targetBody now") |
| `Expressions/ExprEvaluator.cs`, `ExprValues.cs` | strict evaluator, bare words resolved by context, equality by tolerance and by name, conversion to a declared `DATA` type (23 scalar types, `List<T>`, the enumerations) |
| `Expressions/ExprLibrary*.cs` | every global function the 102 contracts use (27 names) and the rest of the original's registered set that has a model here (about 85 names in all), about 125 method names per receiver (body, vessel, kerbal, part, location, waypoint, biome, subject, experiment, orbit, list, string, number, node), each `Implemented` or `Unsupported` with its reason |
| `Expressions/ConfigWorld.cs` | what the language reads: the sim's own `ContractBodyInfo`, `VesselObservation`, `ResearchSubjectOption`, small records for kerbals, parts, biomes, places; hooks (`Func`) for what the game answers; `ConfigWorld.Fake()` for the validator and tests |

Design points and where they are `[P]`/`[H]`:

- Numbers are `double` everywhere; a declared `int` rounds on conversion. A null reads as false or 0 in conditions and sums (the original's methods answer defaults on null) `[P]`.
- A **bare word** (`Kerbin`, `Trivial`, `sensorAccelerometer`) is a value the other side decides: compared by name to a body, part, enumeration or text; as a method receiver it becomes the body, part, defined vessel, kerbal or experiment of that name; a single value stands for a one-element list where a list method is asked (`@targetBody.First()` with an iterator's single body) `[P]`.
- A **text value** is read as one expression when it is one (`@/a1`, `@n >= 2 ? @a : "none"`, `Kerbin`), else as text with embedded `@` chains. Keys that carry names, paths and prose (`name`, `icon`, `title`, ...) are text first, so `ExplorationPlus-Apollo` and `ContractPacks/X/a` are not arithmetic `[P]`.
- In an `Expression` requirement or behaviour a bare name reads the data store, an unset one reads 0; elsewhere the store is read with `$` (the packs write `TouristCount > 2`, the wiki example writes `$CC_TestVal`) `[P]`.
- `SelectUnique` picks at random until follow-up B wires the contract book into the `uniquenessCheck` scopes `[H]`. A DATA value is evaluated once and remembered (fixed for the contract's life) `[H]`.
- `ITERATOR` and `DATA_EXPAND` keys read as the element at `IteratorIndex` (0 by default) `[P]` (Iterators wiki page).
- Nothing is tolerated: an unknown function, method, type, key or node is a listed problem, never a skipped line; a reference that points at nothing or at itself is listed; a value that parses and resolves but cannot be evaluated is an `EvaluationError`.

## 2. Corpus result (the 102 contracts of plan 1394's modded copy, this branch)

`ConfigContractValidator.Validate(set, ConfigWorld.Fake())`, pinned by `ConfigContractCorpusTests` (install tier; run with `PERIAPSIS_KSP_INSTALL` set to the modded copy):

| Measure | Result |
|---|---|
| contract types / groups read | **102 / 9**, reader problems **0**, names distinct 102 |
| unknown parameter / requirement / behaviour / data / iterator type, unknown key or node, unknown function or method, unresolved reference, reference cycle, parse error, evaluation error against the fake world | **0 contracts each** |
| unsupported library name | `.SCANsatCoverage()` in **8** contracts (the FieldResearch group, one `DATA` value inherited by all eight): SCANsat is another mod (queue item 2); a stand-in answer is the owner's decision |
| **ready** (every name known, every function and method answers, every reference resolves, every value evaluates) | **94 of 102** |
| **playable** (ready and every type used has a runtime body) | **0 of 102** (only the two `Expression` types have one; follow-up B) |
| types known but without a body | 26 parameter, 22 requirement, 10 behaviour (58 of 60; slice 1: 19 parameter types, slice 2: 22 requirement types, ...) |

The type counts differ from plan 1394 by one: the corpus has **26** parameter types (that plan's section 2 says 25; its table lists 26).

Bugs this run found in the first draft of the layer (kept as notes so the follow-ups do not repeat them): `@x` must also see the values of the node's own `ITERATOR`/`DATA` children (FieldResearch `CollectScience` reads `@scienceSubject` from its iterator),
not only the root's; `name = A-B` and `icon = a/b/c` must not read as arithmetic; a bare vessel name (`[BaseRover].Where(...)`, `Vessel(BaseRover)`) is a vessel a `VesselParameterGroup` `define`d, not a typo; trailing blanks after an `@` chain in a text value must stay (a parser that skipped them printed "Munwith 3tourists").

## 3. Using the meter

`ConfigContractValidator.Validate(set, world)` returns a `ConfigValidationReport`: per contract the problems (kind, file, line, name, reason) and the pending types; `Summary()` prints the counts and every distinct name that blocks a contract.
A newly installed pack that uses a parameter, requirement or behaviour name the registry does not know shows up as `UnknownParameterType` (and so on) per name with the number of contracts: each is one small item for a later plan.
Follow-ups flip `ConfigTypeInfo.Implemented` in `ConfigTypeRegistry` as they give a type its runtime body; `Playable` then counts up from 0 toward 38 after follow-up B, 55, 70, 86, 93 (plan 1394 section 5).

## 4. Not done here (follow-ups)

Everything with gameplay: B runtime tree, base parameters, requirements, registration (`ConfigWorld.From(ContractWorldInfo)` already carries bodies and fleet; kerbals, parts, subjects, progress and the store come from the session there); C to F per plan 1394; G SCANsat. The `ConfigWorld` hooks the game must fill:
`BodyProgress`, `NextUnreached`, `SemiMajorAxisOf`, `MassOf`, `RotationPeriodOf`, `Space/FlyingThresholdOf`, `CanHaveOrbit` (Kolniya, Tundra, synchronous), `OrbitalSurveyComplete`, `AntennaPower`, `VesselLocation`, `BiomeAt`, `BiomesOf`,
`DifficultLocationsOf`, `SubjectCollected`, `DefinedVessel`, `NodeOutputs`, and the lists (kerbals, parts, experiments, subjects). Names the original has and the layer cannot answer yet are registered `Unsupported` with a reason: `Format`, tech, agents, launch sites, PQS cities,
`NextKerbalHireCost`, vessel mass, dimensions, MET, capacity of tanks, `LAN`/`Period`, `RosterStatus`, part engine data, `SCANsatCoverage`, `RemoteTechCoverage`.
