# Plan 1429: Contract Configurator, the rest of slice D and E (follow-up of plan 1394)

**Branch:** `1429-contract-config-remaining`. **Task doc:** `1429-contract-config-remaining-task.md`. **Kind:** `sim/` runtime on plans 1396 to 1420; `tests/`. No head change. **Fixes:** nothing in `known-bugs.md`.

## 0. Provenance

Public information only, read 2026-11-03, `[P]`. No DLL was opened. Wiki https://github.com/jrossignol/ContractConfigurator/wiki, pages `OrbitGenerator-Behaviour` (`RANDOM_ORBIT`: `targetBody`, `type` EQUATORIAL/KOLNIYA/POLAR/RANDOM/STATIONARY/SYNCHRONOUS/TUNDRA, `altitudeFactor` 0.8, `inclinationFactor` 0.8, `eccentricity` 0 for SYNCHRONOUS, `deviationWindow`; a fixed orbit by `SMA`/`ECC`/`INC`), `ReachSpecificOrbit-Parameter` (`index` 0, `deviationWindow` 3, "higher values give more room"), `ChangeVesselOwnership-Behaviour` (`onState`, `vessel`, `owned` default true) and `SpawnKerbal-Behaviour` (`KERBAL` nodes: `kerbal`, `name`, `gender`, `kerbalType` default Tourist, `owned`, `addToRoster`, place by `pqsCity`/`lat`/`lon`/`alt`). The wiki has no page for `Monolith` (a parameter of the AnomalySurveyor pack) and `SpawnVessel` places a craft file in the world.

## 1. Built

| File | Holds |
|---|---|
| `sim/Contracts/Config/ConfigOrbits.cs` | `OrbitGenerator` on `ConfigContractEvaluator`: `AllOrbits`/`OrbitsOf`, made once at the offer and kept in the memo (`$orbits`); the seven orbit types and fixed orbits |
| `ConfigParameterRules.cs`, `ConfigRows.cs` | `ReachSpecificOrbit` and its row ("Reach the orbit around Mun: apoapsis, periapsis, inclination") |
| `ConfigValueCodec.cs`, `ConfigWorld.cs` | `OrbitValue` carries its body and is saved with it |
| `ConfigKerbals.cs`, `ContractEngine.Config.cs` | `SpawnKerbal` (a `KERBAL` node each, `@/SpawnKerbal.Kerbals()` reads them), `ChangeVesselOwnership`, the wiki's `CONTRACT_SUCCESS` and `CONTRACT_FAILED` as trigger names, and a `CONTRACT_ACCEPTED` run of the trigger behaviours |
| `ContractWorld.cs` | `IContractHost.SetVesselOwned` (default does nothing) |
| `tests/.../ConfigContractOrbitsTests.cs` | 4 tests; `ConfigContractModelTests`/`RuntimeTests` use `Monolith` as their example of a type without a body |

## 2. Decisions `[H]`

- Orbit altitudes: lowest is the top of the atmosphere plus 10 km (10 percent of the radius with none), highest ten radii above it; a factor scales between them. STATIONARY is circular and equatorial with the body's rotation period; SYNCHRONOUS has that period, `eccentricity` and a random inclination up to `inclinationFactor`; KOLNIYA 63.4 degrees, e 0.74; TUNDRA 63.4 degrees, e 0.27 (both with that period); POLAR 90, EQUATORIAL 0.
- A vessel reaches the orbit when it orbits that body with apoapsis and periapsis, measured from the centre, each within `deviationWindow` percent and the inclination within that many degrees. The node and the argument of periapsis are not in a vessel observation and are not compared.
- `SpawnKerbal`: the person joins the roster as an available tourist (or crew with `kerbalType = Crew`), like a passenger, and leaves with the contract. Nothing is placed on the ground or in orbit; `owned`, `addToRoster` and the place keys are read and ignored.
- `ChangeVesselOwnership` finds the vessel (a defined name or an expression) and tells the host; the game has no unowned vessels, so nothing changes.

## 3. Results (modded copy with SCANsat, `ConfigContractValidator`)

| Measure | Before (main) | After |
|---|---|---|
| ready | 105 of 105 | 105 of 105 |
| playable | 97 of 105 | **104 of 105** |

Gained 7: CommNetRelaySuperDSN, the four UnmannedContracts orbital satellites, BaseCommsLost, Tourism_Investor. Left: `AS_Jool_Monolith` (`Monolith` parameter, `SpawnVessel`).

## 4. Not done

`Monolith` (no public documentation of its behaviour) and `SpawnVessel` (places a craft file in orbit; needs a host that builds a vessel from a `.craft`); placing a `SpawnKerbal` person in the world; node and argument-of-periapsis matching.
