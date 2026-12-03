# 1610: modhost native DLL layer, slice 1 (one DMagic science part from its own DLL)

**Status:** done on the experimental branch `experimental-native-modssupport` (owner pre-approved 2026-11-11; never merged to `main`).
**Branch:** `1610-native-mod-dll-slice1`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 accepted for this branch (owner 2026-11-11). ADR-019 (per-mod ports under `mods/`) is unchanged and stays the default.
**Task doc:** `1610-modhost-native-dll-slice1-task.md` (what is implemented vs stubbed, every `[H]`).

## Goal
Plan 1609 measured the surface (3,075 game-API and 1,181 engine names over 25 mod DLLs) and recommended no-go. The owner accepted building
the layer anyway (size fine, correctness the concern). Slice 1 proves the mechanism end to end on the smallest real target: the magnetometer
boom (`dmmagBoom`, module `DMModuleScienceAnimate`) running from `DMagicOrbitalScience/Plugins/DMagic.dll` itself, compared with the native
port under `mods/DMagic`.

## Where it lives (owner, 2026-11-11)
Everything is under `modhost/` (see `modhost/README.md`): `modhost/Stubs/` (the assemblies named as mods bind), `modhost/Runtime/` (loader,
world mirror, part host), `modhost/Tests/`. No Godot side was needed (nothing is drawn). No core code (`sim/`, `data/`, `godot/`) was changed:
the setting is `PERIAPSIS_MODHOST_NATIVE=1` (`NativeModules.Enabled`, default off), read by `NativeModLoader.Resolve`; the flight session
does not consult it yet (slice 2 adds the one hook).

## Provenance (owner, 2026-11-11; ADR-020)
Never opened, loaded or reflected over: the original game's or the engine vendor's assemblies; nothing under the workshop's reconstruction
or decompiled folders. Used:
- DMagic.dll's own metadata through `docs/analysis-tools/modsigs` (new): assembly references with version and key, type and member references
  with decoded signatures, attribute usages with named arguments and enum-constant values, the DLL's own type definitions. No method body.
- The mod's published source (https://github.com/DMagic1/Orbital-Science, `Source/Part Modules/DMModuleScienceAnimate.cs`,
  `Source/DMConfigLoader.cs`, `Source/DMAsteroidScience.cs`, `Source/DMUtils.cs`, `Source/Scenario/DMScienceScenario.cs`,
  `Source/DMSeismicHandler.cs`, `Source/Part Modules/DMEnviroSensor.cs`; read as text 2026-11-11) to know which calls a path makes and
  which enum name a compiled constant stands for.
- The archived modder API reference for two enum tables: `https://web.archive.org/web/2024/https://www.kerbalspaceprogram.com/ksp/api/class_vessel.html`
  (`Vessel.Situations`) and `.../class_part_module.html` (`PartModule.StartState`).
- The engine vendor's public script reference for the lifecycle (messages, order of execution, coroutines, `Object` equality, WrapMode).
- Our own sim and data (experiment definitions, body science values, subjects, biomes, config database, model clip lengths).

## Design
- **Binding.** DMagic.dll references `Assembly-CSharp`, `UnityEngine.CoreModule`, `UnityEngine.AnimationModule`, `UnityEngine.PhysicsModule`,
  each 0.0.0.0 with no public key, plus `mscorlib`/`System`/`System.Core` 4.0.0.0. The stubs are unsigned 0.0.0.0 assemblies of those
  names; `NativeModLoadContext` hands the mod the host's own copy of each (one type identity), loads sibling mod DLLs by simple name, and lets
  the framework names fall through to .NET 8's facades. 874 member references in DMagic.dll; the JIT resolves them per method, so only the
  executed paths need their members.
- **Engine loop** (`EngineRuntime`): `AddComponent` sends `Awake`; each `Tick` = `Start` for new behaviours, `FixedUpdate`, fixed-wait
  coroutines, `Update`, coroutines, animation players, `Invoke`s, then queued destructions. Messages found by name on the most derived type.
  An exception in a message is logged and the loop continues.
- **Part modules** (`PartModule`): `[KSPField]` values from the MODULE node by field type, `RESOURCE` nodes into `resHandler`, `OnLoad`,
  `OnStart(state)`, `OnStartFinished`; `Save` writes name, `isEnabled`, the persistent fields, then `OnSave`. Events/actions from
  `[KSPEvent]`/`[KSPAction]` on the class and its bases, bound to the most derived method of that name.
- **Loader** (`NativeModLoader`): every `.dll` under a GameData folder into one context; part module classes by class name; `[KSPAddon]`
  classes started by `StartAddons(startup)` (DMagic's config loader runs at MainMenu and reads its `.cfg` nodes through `GameDatabase`).
- **Mirror** (`NativeWorld`, `VesselView`): the sim's body, situation, altitude, facility (landedAt) and biome are written into the stand-in
  vessel; experiments, subjects and body values come from our catalogues.

## Acceptance
- Fast (no corpus, `modhost/Tests/NativeRuntimeTests`, 5 tests): lifecycle order, coroutine waits, destroyed-object equality, an exception in
  a message is logged; a fixture mod DLL loaded through the loader binds to the stubs, its fields, events, actions, hiding method, coroutine,
  save and load round trip, and a MainMenu addon.
- Corpus (`DMagicFromDllTests`, `PERIAPSIS_MOD_CORPUS`, install tier, skipped without it): native port vs DLL on the pad.

## Outcome (2026-11-11)
- DMagic.dll loads: 1 assembly, **20 part module classes and 4 addons registered; 13 types failed to load** (all contract and waypoint classes:
  `Contracts.Contract`, `Contracts.ContractParameter`, `FinePrint.*` are not stubbed). DMagic's config loader ran ("Successfully Added 14 New
  Experiments To Contract List").
- `dmmagBoom` from the DLL vs the native port: **fields equal** (experimentID, xmitDataScalar, rerunnable, dataIsCollectable,
  usageReqMaskExternal, interactionRange, experimentActionName, customFailMessage); **run event** `DeployExperiment` = "Log Magnetometer Data",
  the native run action's label; **science equal**: `magScan@KerbinSrfLandedLaunchPad`, 4 Mits, transmit 1, deployed, in both; the DLL waited
  3.48 s for its clip (`experimentWaitForAnimation`) where the native port files at once. **Saved state** (`IsDeployed`, `Deployed`, the
  `ScienceData` node) loads back into a fresh DLL module with the same data. **0 exceptions** logged over the run.
- Differences seen (not failures): the DLL shows only "Toggle Magnetometer" for the clip (`showStartEvent`/`showEndEvent` false); the native port
  labels its toggle "Deploy Magnetometer". The DLL titles the result "Magnetometer Scan from LaunchPad" (its own wording); the native port uses
  the experiment title. The DLL opens a result page (recorded, not drawn); the native port posts a note.
- Builds: `Periapsis.sln` and `godot/` 0 warnings (`--no-incremental`).

## Next slice (suggestion)
Wire it in: one hook in the flight session (a part module supplier interface in `sim/`, implemented in `modhost/Runtime`, read only when
`PERIAPSIS_MODHOST_NATIVE=1`) that builds a `NativePartHost` per part with a DLL module, mirrors the vessel each tick, maps the session's
experiment run, review and reset onto the DLL's events, and stores the DLL's `ScienceData` in the session's science state. Then a second DMagic
module with its own situation rule (recon scope, seismic pair) and the save path (the DLL's MODULE node in our save).
