# 1611 task: modhost native DLL layer, slice 2 (the flight hook)

Plan: `1611-modhost-flight-hook.md`. Done by the planning agent itself (owner pre-approved, no stop).

## Steps
- [x] Hook in `sim/` (`ExternalModules`, `IExternalModuleProvider`, `IExternalPart`), session partial, per-part saved state through `World` and the save.
- [x] Provider in `modhost/Runtime` (`NativeModuleProvider`), saved node loaded before `OnStart` (`NativePartHost.Create(..., saved)`), part removal.
- [x] Second module: recon scope through the hook, compared with the native port on the pad and in orbit.
- [x] Contract and waypoint stand-ins (`modhost/Stubs/Assembly-CSharp/Contracts.cs`, `GameEvents.Contract`); `TimeWarp`, `Planetarium`,
      `DictionaryValueList`2`, `BaseField`1`/`BaseFieldList`2`, `CelestialBody.GetAltitude/GetLatitude/GetLongitude`, `ProtoPartSnapshot.modules`.
- [x] Godot: provider installed in `Boot` behind the flag; stand-ins hidden by an extern alias; DMagic science script extended.
- [x] Dead string `#PERI_hubc_resume_flight` removed (plan 1608 removed its use).

## Implemented
- Session: run, reset, result copy-in, dump on leave, deploy clip, save/load of the DLL's MODULE nodes, one host per part of the controlled vessel
  (hosts of parts that left are disposed; a switch of the controlled vessel drops them all).
- Stand-ins: `DictionaryValueList`2` (insertion-ordered map), `Planetarium` (`fetch`, `Home` = first mirrored body, `GetUniversalTime` = the stand-in
  engine's clock), `TimeWarp` (rate 1, the engine's delta times), `CelestialBody.GetAltitude/GetLatitude/GetLongitude` (the active vessel's values when
  over that body), `BaseField`1<KSPField>.GetValue<T>`, `BaseFieldList`2.GetValue<T>` and indexer.

## Stubbed (load only, inert)
`Contracts.Contract`, `ContractParameter`, `ContractSystem` (no contracts), `IContractParameterHost`, `ParameterState`, `Contract.State`,
`Contract.ContractPrestige`, `Contracts.Agents.Agent/AgentList` (none), `Contracts.Parameters.EnterOrbit`, `FinePrint.Waypoint`, `WaypointManager`
(a list, never drawn), `ContractDefs.Satellite`, `Utilities.WaypointParameter`, `IUpdateWaypoints` (no members), `OrbitType`, `ProgressType`,
`CelestialUtilities`, `OrbitUtilities` (an empty orbit), `ProgressUtilities` (no bodies), `SystemUtilities`, `VesselUtilities`
(`VesselAtOrbit` false), `FinePrint.Contracts.Parameters.SpecificOrbitParameter`, `ContractOrbitRenderer`, `GameEvents.Contract.onParameterChange`
(never fired). The base virtuals DMagic overrides are declared with the access it overrides them at (modsigs), so the overrides bind; nothing calls them.

## Not done / not mirrored
- Flight-scene addons are not started (DMagic's need more of `TimeWarp` and our save's `ProtoPartSnapshot` modules).
- Positions: every stand-in part sits at the vessel origin; latitude and longitude are mirrored as 0 (the anomaly scanner would need them).
- Only the controlled vessel's parts get hosts; a craft that is not controlled runs no DLL module.
- A module's KSPEvents other than run/reset (the boom's "Toggle Magnetometer") are not in the part window; our window shows the native port's
  deploy toggle beside the DLL's run button.
- `Planetarium.Sun` is null; `GetUniversalTime` is the stand-in engine's time, not the sim's.

## Guesses `[H]`
- Experiment module `k` of the session = the DLL science module with the same `experimentID`, in config order.
- A run that changed nothing the module saves, filed nothing and posted a screen message was refused, and the message is the reason.
- Deployed state for the clip: the module's `IsDeployed` when it has one (DMagic), else `Deployed`.
- Situation mapping: our Landed on the pad before launch = `PRELAUNCH`, else `LANDED`; Splashed, Flying, SubOrbital, Orbiting, Escaping one to one.
- The saved MODULE node is loaded over the config node before `OnStart` (`[P]` from save files' MODULE nodes).
- Every contract-side enum number (no source we may read gives the tables).
- `TimeWarp.CurrentRate` 1 (the layer is ticked per physics tick).
- A result's experiment, body and situation are read from its subject id (`experiment@Body<SituationToken><Biome>`).

## Differences measured (not failures of the layer)
- Recon scope in orbit: DLL 60 data, native port 120. The part's `totalScienceLevel = 0.5` is applied by the DLL and not read by the native port.
- Magnetometer: the DLL waits about 3.5 s for its clip before filing (the native port files at once); the DLL's result title is its own
  ("Magnetometer Scan from LaunchPad", the session shows the experiment title).

## Tests run
- `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj` with `PERIAPSIS_MOD_CORPUS`: 8 passed (5 fast, 1610's corpus test, 2 new).
- Quick tier of the solution; `OwnTextTests`.
- Godot `-harness science -science-script dmagic` with `PERIAPSIS_MODHOST_NATIVE=1`, modded copy as the install: every check passed.
- `dotnet build Periapsis.sln` and `godot/Periapsis.Godot.csproj` with `--no-incremental`: 0 warnings, 0 errors.
