# Plan 1441: Contract Configurator, `SpawnVessel` and `Monolith` (last blocked contract of plan 1429)

**Branch:** `1441-contract-spawn-vessel`. **Task doc:** `1441-contract-spawn-vessel-task.md`. **Kind:** `sim/` runtime on plans 1396 to 1429; `tests/`. **Fixes:** nothing in `known-bugs.md`.

## 0. Provenance

Public information only, read 2026-11-03, `[P]`. No DLL was opened.

- `SpawnVessel`: the wiki page https://github.com/jrossignol/ContractConfigurator/wiki/SpawnVessel-Behaviour. Behaviour key `deferVesselCreation` (default false); `VESSEL` nodes: `name` (default the craft's), `craftURL` (relative to `GameData`), `craftPart`, `flagURL`, `vesselType` (default Ship), `owned` (default false), `targetBody` (default the contract's body); an `ORBIT` node (`SMA ECC INC LPE LAN MNA EPH REF`, `REF` overridden by `targetBody`); the ground keys `lat`, `lon`, `pqsCity`, `pqsOffset`, `alt`, `height`, `heading`, `roll`, `pitch`; `CREW` nodes.
- `Monolith`: no wiki page. The pack's published source, https://github.com/jrossignol/ContractPack-AnomalySurveyor, `source/AnomalySurveyor/AnomalySurveyor/MonolithParameter.cs` and `MonolithFactory.cs`: the parameter is a scripted cut scene. It waits for a person on EVA to become the active vessel (the candidate); the candidate counts when within 2 km of the monolith at once, or within 10 km and nearer to it than the mother vessel after 10 seconds; the person is then "Star Jeb", moved through the system by script (kicks and flybys), and the parameter completes at the end, after the monolith and the person are destroyed. The factory reads no keys. The contract's own closing dialogs read `$starJebName` (a value the parameter writes to the data store).

## 1. Built

| File | Holds |
|---|---|
| `sim/Contracts/ContractWorld.cs` | `ContractVesselSpec`, `ContractVesselOrbit`; `IContractHost.SpawnContractVessel` / `RemoveContractVessel` (defaults: null / nothing) |
| `sim/Contracts/Config/Runtime/ConfigVessels.cs` | `SpawnVessel`: reads the `VESSEL` nodes, asks the host to place each at the accept, defines each name in the book (`Book.Defined`, so `vessel = Monolith` in a `Rendezvous` finds it), removes them when the contract ends; `ConfigSpawnedVessel` saved in `ConfigContractData.Vessels` |
| `sim/Contracts/Config/Runtime/ConfigRun.Monolith.cs` | the `Monolith` parameter |
| `sim/Presentation/DemoFreePlaySession.ContractVessels.cs` | the session's host: parses the craft (`CraftDocument`, parts the catalogue lacks left out), builds assembly and inventory, adds a rails vessel on the orbit (`REF` = index in the world's body list) or on the ground (terrain contact plus clearance plus `height`); `RemoveContractVessel` |
| `sim/Presentation/FlightSessionBootstrap.cs` | sets `ContractCraftRoot` (the install's `GameData`) |
| `ConfigTypeRegistry.cs`, `ConfigRows.cs`, `ContractEngine.Config.cs`, `ConfigRun.cs` | the two types have bodies; the row "Investigate the monolith"; the engine places at the accept and removes at the end |
| `tests/.../ConfigContractVesselTests.cs` | 6 tests; `ContractFixture.FakeHost` records spawns and removals |

## 2. Decisions `[H]`

- The vessel is made when the contract is accepted whatever `deferVesselCreation` says (an unaccepted offer leaves nothing in the world). A vessel that cannot be placed (missing file, no known part, unknown body) refuses the accept and takes back the ones already made. The vessels leave the world when the contract ends any way (the story has the monolith vanish).
- `CREW`, `flagURL`, `craftPart`, `pqsOffset` and heading/pitch/roll are not read; `owned` is passed to the host and ignored (the game has no unowned vessels). A vessel of type `Unknown` is already outside the candidates of a `VesselParameterGroup`.
- `Monolith`: the cut scene is not played (no scripted vessel motion in this game). It completes on the two distance conditions above, records the person (`ConfigNodeState.Tracked`, and the data store's `starJebName` for the closing dialogs) and nothing happens to the person. "The mother vessel" is the vessel the contract defined as `Discovery One`; without one only the 2 km rule applies.
- `REF` is the index of the original's body list (`docs/09` section 1.2: 0 star, 1 home, 2 and 3 its moons, 6 rust world, 8 gas giant, 13 and 16 as listed there), not the catalogue's `BodyRecord.Id` (which numbers the stock bodies differently). `DemoFreePlaySession.ReferenceBodyOrder` holds the 17 stock bodies' names in that order (data literals the catalogue is matched by; a test sets its own); an index beyond it, or a `targetBody` the game lacks, places nothing.

## 3. Results

Corpus (modded copy with SCANsat, `ConfigContractValidator`): ready 105 of 105, playable 104 of 105 before, **105 of 105** after (`AS_Jool_Monolith` gained). The corpus test now asserts every contract type is playable.

## 4. Not done

Playing the cut scene; `CREW` nodes; `craftPart`; the offset and orientation keys; ground placement was written from the existing stranded-part code and is covered by the fake host's contract only (the session's orbit and ground branches have no install-free test of their own beyond plan 1441's session test).
