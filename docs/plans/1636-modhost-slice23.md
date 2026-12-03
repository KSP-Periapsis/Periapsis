# 1636: modhost native DLL layer, slice 23 (Contract Configurator offers contracts; RasterPropMonitor's props run in an internal space)

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`).
**Branch:** `1636-modhost-slice23`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1636-modhost-slice23-task.md`. **Builds on:** plan 1635 ("Not done").

## Goal
1. Contract Configurator offers contracts in the space centre with 0 exceptions (its loader's end-of-frame wait, localisation tags in config values, the
   mission control screen's null reference). 2. RasterPropMonitor in a minimal internal-space hook; one screen's render texture recorded. 3. Restock,
   NFPropUtils, HarmonyInstallChecker run; the working mods together in harness runs. 4. B9's doubled `currentSubtype` in the head's save path. 5. The
   `ModSetTests` flake.

## Provenance (unchanged from 1635)
Mod DLL metadata (member and string tokens of the mods' own IL, read through reflection: which members a method uses, which literals it names, never a
method body as source), the mods' own config files, the engine vendor's public script reference, the localisation format's public description. No
original or engine-vendor assembly was opened; no decompiled source was read.

## Design and findings
- **Why Contract Configurator's loader never finished (goal 1) [C].** Two causes, found in order. (a) Its system-ready listener is added in its addon's
  `Start`, and the layer fired the planetary system's ready event before any frame, so nobody heard it and the loader never started: the planetary-system
  addons now get `Start` at once (`EngineRuntime.StartNow`) and then the event. (b) The loader's last coroutine yields `WaitForEndOfFrame` in a loop
  until the loaded scene is the main menu (its IL compares `HighLogic.LoadedScene` with 2); the layer goes straight from loading to the first game scene,
  so it waited for ever. The coroutine runner was not at fault (an end-of-frame wait resumes on the next frame). After the event the scene now reads as
  the main menu while only those addons' coroutines run (`AdvanceRoutinesOf`, up to 2,000 frames, no Update of anything else) [P: the original's order
  loading screen, main menu, game scene]. Result: 3 of 3 CONTRACT_TYPE nodes load.
- **Localisation tags (goal 1).** A config value that is a whole tag (`agent = #autoLOC_SCANsat_Agents_Name`) is handed out translated by the database
  (`NativeWorld.Localized`, on top-level nodes and nodes by url; a tag no dictionary holds stays) [P: the original translates its database's tags on
  load]. Placeholders with modifiers (`<<C:1>>`) are filled; the capitalise modifier is applied, case and gender ones dropped [P].
- **Why the types expanded to nothing [C].** The scanning pack picks its bodies with `HasSurface()`, which the mod defines as "has a terrain system"
  (its expression lambda reads `pqsController`). Outside a flight the host gave no terrain, so no body had one. A body with ground now gets a flat terrain
  system at its radius until terrain comes (`ExternalBody.HasSurface`, null meaning every body but the root [H]). 6 contract types (the trivial tier over
  the test world's home body; the other tiers need bodies the two-body test world lacks).
- **Why nothing was generated.** (a) Its pre-loader waits 30 real seconds after start before it generates (its `Update`'s IL) [C]; the original is past
  that by the space centre [P]; the test's clock starts at 100 s. (b) Its requirements look the body up in the progress tree, which was empty (a null
  reference): a subtree per body now (`ProgressTracking.PeriapsisSetBodies`), and the host marks what was reached (`SupplyProgress`; the test marks the
  home body's orbit, which the first tier requires). (c) `ContractParameter.ID` had an internal setter (method access error). (d) Funds and reputation
  keepers exist in a game scene (`SupplyCareer`; 0 until the host says) [H: the host's game mode is not passed]. Two `ProgressNode` types existed (one in
  the achievements namespace); the mod's calls through the global one on the other were not type-safe: merged into one [P: the original has one].
- **How its contracts are offered.** Its pre-loader generates `ConfiguredContract`s and keeps them; its mission control lists them, and its Harmony
  prefix on `Contract.Generate` stops the stock path from making an empty one. The layer still applies no patch to a stand-in, except at **patch points**
  a stand-in opts into (`GameHooks.RunPrefixes`, bound to `Harmony.PeriapsisRunPrefixes`): arguments by the target's parameter names, `__instance`,
  `__result` by reference [P: the library's documented binding]. `Contract.Generate` is the one point so far. The recorder now merges a patch method's
  own attributes (the target method's name was missing: "Contract::?").
- **Mission control screen (goal 1).** Its script finds the screen's parts by name (its literals "Sorting Group", "Toggle Available", "Text", "Background",
  "Checkmark") and builds rows from the list item prefab (the item's image and layout element, a difficulty child with three states and an image, the
  `Text` title). Added to the stand-in screen [names: C; layout: H]. The `MissionControlUI.Update` null reference was the first of these. 0 exceptions.
- **RasterPropMonitor (goal 2).** `NativeModuleProvider.BuildInternalSpace(part, name)` builds the INTERNAL node of that name: its model, and each PROP
  at its place, turn and scale with the prop's model (its MODEL url, else the first `.mu` in its folder [P]) and its MODULE nodes as internal modules.
  Run on the B9 M27 cockpit (a bare stand-in part of a claimed vessel, with the mod's computer module added as its compatibility patch would): 77 props,
  all with a model, 261 modules (JSIActionGroupSwitch 74, JSIPropTextureShift 45, JSIVariableAnimator 14, RasterPropMonitor 8, ...), **8 screens each
  with a 640 x 640 render texture, 0 exceptions** [C]. Found on the way: `GameDatabase` must be a `LoadingSystem` (the vessel computer asks it
  `IsReady()` through that base; on a plain class the runtime crashed with an access violation) [C]; `GameDatabase.GetModel` hands out the model's root,
  not a holder above it; bundle shaders resolve by name (8 shaders); vector, quaternion and colour config fields parse; the manoeuvre node prefab exists.
- **B9 doubled `currentSubtype` (goal 4) [C: not reproduced].** The harness check `editor-part-mods -mods-dll-slider` with B9PartSwitch now lists every key a
  saved MODULE node repeats (`doubledModuleKeys`) and fails on any: none (the saved B9 module carries `currentSubtype` once). Plan 1634's doubled line is
  gone with plan 1635's layer change [P].
- **`ModSetTests` flake (goal 5).** Main's code; not reproduced here (see Outcome). Backlog: `backlog/modset-round-trip-flake.md` (a file-sharing race in
  `ModSet.Write`/`Read` [H]).

## Outcome (2026-11-13)
- **Contract Configurator:** contract types 0 to **6** (3 of 3 CONTRACT_TYPE nodes load), contracts offered 0 to **6** ("Conduct a ... SCANsat survey of
  Homeworld."), exceptions 2 to **0** [C: `ContractConfiguratorTests`].
- **RasterPropMonitor:** B9 M27 cabin, 77 of 77 props with a model, 261 modules, 8 of 8 screens with a 640 x 640 render texture, **0 exceptions**; no screen
  output recorded (Not done).
- **Census, 27 of 27 DLLs load, unchanged** (behaviour fixes, not bindings): game refs 12,327 of 12,373; types 3,342 of 3,348; methods 21,349 of
  21,658; distinct missing 46.
- **Tests.** Modhost with the corpus **98 of 98** (new `RasterPropMonitorTests`). Quick tier: ModHost **35 of 35**, Data **1,329 of 1,329**, Sim
  **6,068 of 6,068**. Builds `--no-incremental`: sln and Godot **0 warnings, 0 errors**. `ModSetTests` passed in both runs (flake not reproduced).
- **Harness** (background, Dummy audio, 30 fps, quality 0, temp saves/settings, `C:/tmp/modcorpus-copy`): `editor-part-mods -mods-dll-slider` with B9:
  passed, `doubledModuleKeys` empty. `editor-part-mods` with 16 mod folders together (Harmony, B9 x3, ReStock, ReStockPlus, NearFutureProps, CRP, JSI, CC,
  SCANsat, Firespitter, DMagic, SmokeScreen, DynamicBatteryStorage, SystemHeat): 416 mod parts cycled; failures B9 146 of 148 placed, Firespitter 81 of
  83, DMagic 13 placeholder models; **2,356 mod log lines** (1,937 null references, 110 index out of range, 33 "create an instance of an interface",
  2 Firespitter `FSgroundParticles` access to `PartModule.Awake`). Sources not located (the head logs only the first line). No flight run this slice.

| DLL | binds whole | runs, 0 exceptions |
|---|---|---|
| 0Harmony | stood in for (prefixes run at stand-in patch points only) | n/a |
| HarmonyInstallChecker | yes | loaded in the 16-mod editor run; not separated |
| B9AnimationModules, B9PartSwitch | yes | yes (tests) |
| CC_RemoteTech, KerKonConConExt, MechJebRPM, SCANmechjeb, KSPSteamCtrlr | as slice 22 | n/a |
| ContractConfigurator | yes | **yes (new): 6 contracts offered** |
| DeployableEngines, DMagic, DynamicBatteryStorage, Firespitter, ModuleManager, NearFuture x4, SCANsat x2, SmokeScreen, SystemHeat, KerbalActuators | yes | yes (tests) |
| RasterPropMonitor | yes | **yes (new): props in an internal space** |
| NFPropUtils | yes | loaded in the 16-mod editor run |
| Restock | yes | editor run with all mods (exceptions not attributed); flight not run |

- The 16-mod editor run's 2,356 mod exceptions are the next slice's first job (make the head log the mod frame).

## Not done (next slice)
- RasterPropMonitor's screen output: the bare test cockpit has no power, so each screen reads as depleted and draws no first frame; its system-resource
  variables (`SYSR_*`) are unrecognised (the layer's resource data does not reach its computer). Drawing a screen in the head is not started.
- The head does not yet tell the layer the career's reached progress nodes, funds or reputation (`SupplyProgress`, `SupplyCareer` are layer API only), so
  in a played game the scanning pack's first tier stays locked until that is wired.
- Census blind spot: a call through a base type the stand-in's object does not derive from (the `GameDatabase` case) is not found by the census; it shows
  as a crash.
