# 1635: modhost native DLL layer, slice 22 (SystemHeat and Firespitter clean; Contract Configurator binds whole and runs its loader; Harmony recorded)

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`).
**Branch:** `1635-modhost-slice22`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1635-modhost-slice22-task.md`. **Builds on:** plan 1634 ("Not done").

## Goal
1. SystemHeat: the 2 fuel-container null references gone. 2. RasterPropMonitor in an IVA scene. 3. Contract Configurator: close its refs, a minimal
contract system, contracts offered. 4. Firespitter throttle, B9 doubled `currentSubtype`, census override check. 5. Restock, 0Harmony, NFPropUtils;
a decision on Harmony patches.

## Provenance (unchanged from 1634)
Mod DLL metadata (modsigs, the census, the user-string heap), the mods' own config files, the engine vendor's public script reference, the DDS format's
public specification. The census's IL pass now also names type tokens (`ldtoken`, `castclass`) by name only. No original or engine-vendor assembly was
opened; no decompiled source was read.

## Design and findings
- **SystemHeat (goal 1).** The fuel container sets a resource definition's transfer mode by reflection on a private field named by its literal
  `_resourceTransferMode` (its method's references: definition lookup, `GetType`, `GetField`, `SetValue`); the stand-in had no such field, so `GetField`
  returned null. Added the field (default PUMP [H]) and `resourceTransferMode`. **0 exceptions** in 5 s on the reactor [C].
- **Firespitter (goal 4).** `FSengine` reads the throttle in `OnUpdate`, which a part runs only while active; our staging sent `OnActive` but never made
  the part active. A lit part is now made active (as a staged part is [P]). `requestedThrottle` 0 to **1**, `finalThrust` 0 to **25** [C].
- **B9 doubled `currentSubtype` (goal 4).** Not reproduced in the layer: the kept module node of both the tank and the harness part
  `B9_Aero_HL_Extension_A` carries it once after an editor switch (new test). The doubled line of plan 1634's harness craft comes from the head's save
  path, not the layer [H: not rerun in the harness this slice].
- **Census override check (goal 4).** `OverrideFaults` reads each mod type's methods that override (virtual, slot reused) a stand-in base method of the
  same name and parameter count, before anything loads: `load:` when the override narrows access (the runtime refuses the type), `dispatch:` when the
  stand-in method is not virtual (the type loads, a call through the base never reaches the mod). Verified by making `GetMessageComplete` public again:
  the check names it [C]. It found `Contract.MissionControlTextRich` and `BaseConverter.FixedUpdate`/`StartResourceConverter`/`GetHeatThrottle`
  non-virtual (SystemHeat's converters and harvesters override them; fixed). Left: DMagic's 4 `Update`s over `ModuleScienceExperiment.Update`
  (protected in DMagic, public in the stand-in: making it virtual would narrow and stop DMagic loading; Unity messages are called by name anyway).
- **Contract Configurator binding (goal 3).** `MissionControl.cs` (mission control screen objects, list, instructor, message system, flight logs, vessel
  nodes, planetary setup, achievements per body, DDS headers [C: public spec], parameter host members). Kinds the census reported: `Planetarium+CelestialFrame`
  a value type, the instructor's avatar trigger and loop types classes, `hasSolidSurface` a field. **Refs 1,429 of 1,740 to 1,813 of 1,813; methods
  4,665 of 4,665; types 737 of 737** [C].
- **Dynamic assemblies.** CC builds its settings types with `AppDomain.DefineDynamicAssembly`, which this runtime dropped; that stopped its whole loader.
  New `FrameworkShims` assembly holds `System.AppDomain` (forwarding to the runtime's assembly builder, run-only); the game stand-in forwards the name
  there under an extern alias (so no project sees two `AppDomain`s), the rewriter points a mod's `System.AppDomain` at the game stand-in (ModuleManager
  and CC), and the runtime resolves the shim by name. The census now loads DLLs the way the runtime does (with the rewrites).
- **Harmony decision (goal 5).** Running the real library crashed the test host (internal runtime error during CC's `PatchAll`, measured). The layer
  stands in for `0Harmony`: patch classes are found by their attributes and **recorded, never applied** (`Harmony.PeriapsisPatches`, target found or
  not). Reason: the patched methods are the game's, i.e. our stand-ins; a mod's fix to code that is not there must not replace ours. The corpus's
  `0Harmony.dll` is not loaded (any DLL a stand-in answers is skipped). 0Harmony itself: census row unchanged (5,765 of 5,771 methods; it needs
  Reflection.Emit save APIs); not run [decision recorded].
- **Loader.** A plugin whose mod dependency is missing is held back, and its dependents [P: the original's rule]: CC's RemoteTech bridge threw every
  frame without RemoteTech. The game assembly is listed first in `AssemblyLoader.loadedAssemblies` [P: CC resolves `CelestialBody` in its configs only
  through that list].
- **Contract system (goal 3).** PSystemSpawn addons start once before the first game scene and `OnPSystemReady` fires (the manager is reset per world:
  a stale CC listener had leaked into later tests). `AgentList` reads the AGENT nodes (48 in the corpus). `OfferContracts` registers every concrete
  contract class of the loaded mods and asks each to generate per prestige; `OpenMissionControl` lists offered ones. CC's reflection lookups found by
  type were added as private fields (`UIList` child list, list data, message buttons, contracts window entries). **Result:** CC loads its parameter,
  behaviour and requirement factories and its contract group; **no contract is offered yet** [C]: its type loader coroutine waits at the end of every
  frame after the group (cause not found [H]), and its agent field (a localisation tag) fails its expression parser [H: the original likely hands config
  values already localised]. Exceptions on load: **87 to 2** (both `MissionControlUI.Update`, a null reference) [C]. Our own career contracts are separate.
- **RasterPropMonitor (goal 2).** Not started this slice (time went to CC).
- **Restock, NFPropUtils.** Restock's last method compiles (`Mathf.Epsilon` a static field: it loads it as a field) — **169/169** [C]. Not run in the
  editor or flight this slice; NFPropUtils not run.

## Outcome (2026-11-13)
- **Census, 27 of 27 DLLs load.** Before (slice 21): game refs 11,943 of 12,300; types 3,341 of 3,348; methods 21,155 of 21,646; missing 357. After:
  **game refs 12,327 of 12,373; types 3,342 of 3,348; methods 21,349 of 21,658; distinct missing 46** (denominators grew: 0Harmony refs now count as
  stand-in refs, the rewritten CC compiles `EmitSettings`). Override check: 0 `load:` faults, 4 `dispatch:` (DMagic, above).

| DLL | binds whole | runs, 0 exceptions |
|---|---|---|
| 0Harmony | stood in for (patches recorded, not applied) | n/a |
| HarmonyInstallChecker | yes | untested |
| B9AnimationModules | yes | yes |
| B9PartSwitch | yes | yes |
| CC_RemoteTech | no (needs RemoteTech): now held back by the loader | n/a |
| ContractConfigurator | **yes (new)** | no (2: mission control screen Update; loader stalls, nothing offered) |
| KerKonConConExt | no (needs Kerbal Konstructs) | untested |
| DeployableEngines | yes | yes |
| DMagic | yes | yes |
| DynamicBatteryStorage | yes | yes |
| Firespitter | yes | yes (throttle now read) |
| MechJebRPM | no (needs MechJeb) | n/a |
| RasterPropMonitor | yes | untested (no IVA scene) |
| ModuleManager | yes | yes |
| NearFutureElectrical, NearFuturePropulsion, NearFutureSolar, NearFutureUtils | yes | yes |
| NFPropUtils | yes | untested |
| Restock | **yes (new, 169/169)** | untested |
| SCANmechjeb | refs whole, needs MechJeb | n/a |
| SCANsat, SCANsat.Unity | yes | yes |
| SmokeScreen | yes | yes |
| KSPSteamCtrlr | no (Steam API) | untested |
| SystemHeat | yes | **yes (new)** |
| KerbalActuators | yes | yes |

- **Tests.** Modhost with the corpus: **97 passed of 97** (new: `ContractConfiguratorTests`, B9 several-switchers test; SystemHeat and Firespitter
  tightened). Quick tier: ModHost **35 of 35**, Sim **6,068 of 6,068**, Data **1,328 of 1,329** (`ModSetTests.The_list_round_trips...` failed once in
  the full run and passed alone, 10 of 10: a flake outside this slice's files). Builds `--no-incremental`: sln and Godot **0 warnings, 0 errors**.
- **Harness: not run this slice** (no corpus copy made; the B9 doubled line is therefore not rechecked in the head).

## Not done (next slice)
- CC: why its contract-type loader coroutine stays at end-of-frame; agent tags in config values; `MissionControlUI.Update` null reference; then offers.
- RasterPropMonitor IVA scene and screen texture.
- Restock in editor/flight, NFPropUtils run; B9 doubled `currentSubtype` in the head's save path.
