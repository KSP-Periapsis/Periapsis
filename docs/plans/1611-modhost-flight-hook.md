# 1611: modhost native DLL layer, slice 2 (the flight hook)

**Status:** done on the experimental branch `experimental-native-modssupport` (owner pre-approved 2026-11-11: "just continue implementing"; never merged to `main`).
**Branch:** `1611-modhost-flight-hook`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1611-modhost-flight-hook-task.md`. **Builds on:** plan 1610.

## Goal
Wire plan 1610's layer into a flight: a part whose MODULE names a class in a loaded mod DLL runs that class in the session, with the player's
part window and action groups driving it, its result stored as the session's own science data (so review, take, transmit and recovery work),
and its MODULE node kept in our save. Prove it on a second DMagic module with its own situation rule, make DMagic's 13 contract and waypoint
types load, and run it in the Godot head.

## Provenance (unchanged from 1610)
Only DMagic.dll's metadata (`docs/analysis-tools/modsigs`: references, signatures, the virtual methods its own classes override and their access),
the mod's published source where 1610 already cited it, and our own sim. No original or engine-vendor assembly was opened, loaded or reflected over.

## Design
- **The hook (sim, engine-neutral, ADR-002).** `sim/World/ExternalModules.cs`: `ExternalModules.Provider` (null by default) and the
  `IExternalModuleProvider` / `IExternalPart` interfaces. The sim names no provider. `DemoFreePlaySession.ExternalModules.cs` asks the provider
  for each part of the controlled vessel (once per part); for a part it supplies:
  - each step (after `TickScience`) passes one `ExternalVesselState` (body, atmosphere, situation, on the pad, altitude, facility, biome) to every
    part; the provider mirrors it and ticks its world once per step;
  - `RunExperiment`/`ResetExperiment` of an experiment module the part owns go to it; `ExperimentRunRefusal` leaves the decision to the module
    (only "no control" and "holds a result" stay ours);
  - a result the module files is copied into the part's `PartScienceState` (subject id, amount, transmit scalar; experiment, body and situation
    read from the subject id), raises the Collected event and posts the "recorded" note; a result that later leaves the state (taken, stored,
    transmitted, recovered, reset) is dumped from the module;
  - the module's deploy state drives the part's deploy clip (`PlayExperimentAnimation`);
  - the part's saved state goes to the new per-part `WorldVessel.ExternalModuleStates` (split, dock, merge carry it like the other per-part maps)
    and into the vessel save as `PERIAPSIS_EXTERNAL_MODULES` (escaped pairs; the braces and slashes of the node text percent-encoded).
- **The provider (`modhost/Runtime/NativeModuleProvider.cs`).** Loads the DLLs of `PERIAPSIS_MODHOST_NATIVE_MODS` (default `DMagicOrbitalScience`)
  once, keeps one stand-in world, builds a `NativePartHost` per part (config node, then the saved node, then `OnStart`), maps session experiment
  module `k` to the DLL module holding science with the same `experimentID`, runs `DeployExperiment` (or `DeployAction`) and `ResetExperiment`
  (or `ResetAction`), reads `GetData`, dumps with `DumpData`, saves with `PartModule.Save`. `InstallIfEnabled` sets the provider only when
  `PERIAPSIS_MODHOST_NATIVE=1`.
- **Godot.** `Boot` calls `NativeModuleProvider.InstallIfEnabled(install)` before the session is built (nothing without the flag). The stand-in
  assemblies are hidden from the head's code by an extern alias (their global `ConfigNode`, `TimeWarp` would shadow ours) and copied beside it.
  The DMagic `science` script waits for the DLL's clip when the layer is on and checks the experiment is the DLL's.

## Acceptance
- `modhost/Tests/FlightHookTests` (corpus, `PERIAPSIS_MOD_CORPUS`): magnetometer and recon scope in a flight session through the hook, against the native port.
- `-harness science -science-script dmagic` with `PERIAPSIS_MODHOST_NATIVE=1` and the modded copy as the install: run from the part window, result stored.
- Off by default: the quick tier unchanged; `Periapsis.sln` and `godot/` 0 warnings.

## Outcome (2026-11-11)
- **Magnetometer (`dmmagBoom`) in a flight session from DMagic.dll:** the part window's run button is the DLL's ("Log Magnetometer Data"); the run
  waits for the boom clip, then the session holds `magScan@KerbinSrfLandedLaunchPad`, 4 Mits, transmit 1, Landed: **equal to the native port**
  on subject, amount, transmit scalar, situation and body. Review is offered; the vessel save carries the DLL's MODULE node, it survives
  `World.ToFlightSaveText` → `FromFlightSave`, and a fresh DLL module built from it holds the same result. Reset clears the session's state and
  the DLL's data; run again and recover: the ledger records `Recovered magScan@KerbinSrfLandedLaunchPad`. **0 exceptions** logged in the stand-in
  world over the run.
- **Recon scope (`dmReconSmall`, `DMReconScope`, its own "low orbit only" rule):** on the pad both refuse with the same text ("The recon telescope
  is meant to operate in low orbit."), the DLL files nothing. In a 100 km orbit both file `dmReconScan@KerbinInSpaceLow`; **amount: DLL 60, native
  port 120.** The part sets `totalScienceLevel = 0.5`, which the DLL applies to the amount and the native port does not read: a gap in the native
  port, not in the layer (recorded in the task doc; the port is not changed here).
- **DMagic.dll: 20 part module classes, 4 addons, 0 types failed to load** (was 13 failures): contract, parameter, waypoint and orbit-parameter
  stand-ins load; their behaviour is inert.
- **Godot:** `-harness science -science-script dmagic`, flag on, modded copy as the install: all checks passed, including "the boom's experiment is
  run by DMagic's own DLL" and "the run recorded a magnetometer scan under the mod's experiment" (`magScan@KerbinSrfLandedLaunchPad 4 Mits`); the
  dialog shows the mod's result text with Keep and Transmit.
- **Plan 1610's failing `OwnTextTests.Every_key_the_code_asks_for_is_in_the_table`:** real on the base too. `#PERI_hubc_resume_flight` became dead
  text when plan 1608 removed its only use; deleted from the seven string tables.

## Next slice (suggestion)
Mirror more of the vessel (positions and lat/lon, the sim's clock for `Planetarium.GetUniversalTime`, warp rate), start the Flight-scene addons
(needs `ProtoPartSnapshot` modules from our save and the remaining `TimeWarp` members), route a module's own KSPEvents that are not science
(toggles) to the part window, run several DLL-supplied parts on non-active vessels, and decide what the native port should do with
`totalScienceLevel`.
