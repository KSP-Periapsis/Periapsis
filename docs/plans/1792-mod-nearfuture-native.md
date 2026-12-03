# Plan 1792: Near Future on the native host, absolute checks

**Status:** done on branch `mod-nearfuture-native-2`, squashed into `experimental-native-modssupport`.
**Branch only:** `experimental-native-modssupport`. Never `main`.

## Goal

Every DLL of the Near Future, SystemHeat, DeployableEngines and KerbalActuators packs loads on the native host (census clean). Six native tests compared
the DLL with the deleted hand port (`mods/NearFuture/Sim`), and two fixtures missed a pack or looked up the part on one stand-in vessel only.

## Change

- `modhost/Runtime/NativeWorld.cs`: `Vessels`, every stand-in vessel of the world (the active one and each sim vessel's own). A part sits on the vessel of its key,
  and the editor's throwaway vessel can hold a copy of the same part, so a lookup across one vessel finds nothing or two parts.
- Tests now check the DLL's own behaviour, not the port's numbers:
  - `NearFutureCapacitorTests`: charging moves charge from the craft into the store (800 to 816 stored, total 840 kept); a discharge returns charge to the craft.
    The craft's tanks are capped, so a discharge does not conserve the total (706 of 840 measured in the first run): only "creates no charge" is asserted.
  - `NearFutureCapacitorTests` (heat): a discharge warms the part (absolute, not within 10 % of the port).
  - `NearFutureSolarFromDllTests`: the curved panel makes charge in sunlight at 60 and 20 degrees of sun (9.9 charge in 1 s at 60). Renamed; the port is gone.
  - `NearFutureReactorTests`: the fission reactor's part is looked up across all stand-in vessels (`Assert.Single` of the distinct parts); its generator makes charge.
  - `NearFuturePropulsionFlightTests`: the DLL ion engine is lit by our staging, runs at our throttle, gives thrust and draws argon. The pad pressure is read from the
    engine's own stand-in vessel (it was read from the active vessel, which is 0 kPa).
  - `NearFutureColorChangerFromDllTests`: the window's emissive colour changes and the fade only rises while the light is on (no port comparison).
  - `SystemHeatFromDllTests`: switched on from its own window (Enable Reactor, the `StartResourceConverter` action is not in that window), the reactor warms the
    radiator loop (287.57 to 287.96 K in 5 s). Lookup across all vessels. The fixture has no radiator, so the loop does not cool.
  - `DeployableEnginesFromDllTests`: lookup across all vessels; the NearFutureAeronautics folder is loaded with it.
- Temporary test folders go under `CorpusCopy.RunRoot` (not `Path.GetTempPath()`).
- `sim/Docs/ModCompatibilityNotes.cs`: the rows of NearFutureElectrical, NearFutureSolar, NearFuturePropulsion, SystemHeat and DeployableEngines carry the
  measurements (plan 1792). Their status words are unchanged (owner's call).
- `docs/43-mod-compatibility.md` regenerated from the owner's mod copy (`tools/modding-doc.ps1 -Mods <copy> -Write`).
- `docs/plans/known-bugs.md`: one open entry (below).

## Results

Native test run (`PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL` pointed at the agent's own copy of the mod install):
`FullyQualifiedName~NearFuture|FullyQualifiedName~SystemHeatFromDll|FullyQualifiedName~DeployableEnginesFromDll`: **8 passed, 1 failed (of 9).**

| Test | Result |
|---|---|
| NearFutureCapacitorTests: charge and discharge | pass |
| NearFutureCapacitorTests: fields edit the heat, discharge warms the part | pass |
| NearFutureSolarFromDllTests: panel makes charge in sunlight | **fail**: zero-exception check; the DLL's `Start` throws a NullReferenceException (known-bugs). The charge check passes (9.9 EC at 60 degrees). |
| NearFutureReactorTests: fission reactor burns fuel, warms core, makes charge | pass |
| NearFuturePropulsionFlightTests: DLL engine lit, burns argon, gives thrust | pass |
| NearFutureColorChangerFromDllTests: cabin light fade | pass |
| SystemHeatFromDllTests: reactor modules, reactor warms radiator loop | pass |
| DeployableEnginesFromDllTests: lift fan shroud opens | pass |
| NearFutureReactorTests: stand-in converter runs the stock fuel cell like the native port | pass (not a DLL test: it compares the stock converter stand-in with the deleted port's own rule, plan 1615; left as it was) |

Census (`ModLoadCensusTests`, the copy's DLLs): 3 of 3 pass, so every corpus DLL is counted with its denominators and the stand-in gap ranking runs.
KerbalActuators (`KerbalActuatorsFromDllTests`, WildBlueIndustries folder): 1 of 1 passes after its lookup moved to all stand-in vessels (it failed on the
same `Vessel.parts` lookup as the others). docs/43 was regenerated from the same copy.

## Open

- The solar panel's `Start` NullReferenceException (`CelestialBody` `get_position` on a null body reference). The panel still makes charge; the cause is not identified.
  Entry in `docs/plans/known-bugs.md`.
- Reactor and radiator: the SystemHeat fixture has no radiator; a loop with a radiator (cooling) is not measured.
- Thrust: the ion engine's `finalThrust` in the flight reads 190 N at 0.99 atm, the applied thrust 303 N (already recorded by plan 1621); not re-measured here.
