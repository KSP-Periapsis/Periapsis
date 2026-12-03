# 1640: modhost native DLL layer, slice 26 (every scene with the 16 mods; absent-model parts left out by the layer; the census's missing members)

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`).
**Branch:** `1640-modhost-slice26`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1640-modhost-slice26-task.md`. **Builds on:** plan 1638.
Plan 1639 (career supply to mods, RasterPropMonitor screens and the IVA view) ran beside this one; nothing of it is touched here.

## Goal
1. Every scene with every working mod loaded together, mod exceptions grouped (`ModLogDigest`) and fixed. 2. Parts whose model lives in an absent mod
left out cleanly with a logged reason. 3. The 46 distinct missing members: close the real ones, list the rest with the reason. 4. A persistence round
trip with all mods.

## Provenance (unchanged from 1638)
Mod DLL metadata (member and type references of the mods' own IL, read through reflection), exception frames as the runtime reports them, the mods'
config files, the engine vendor's public script reference. No original or engine-vendor assembly was opened; no decompiled source was read.

## Design and findings
- **Scenes (goal 1) [C: measured].** The harness scenarios `hub`, `tracking`, `map -site orbit`, `launch` (Kerbal X: full throttle, staged at 1 s, 30 s),
  `warp -site orbit`, `editor` (hangar and assembly building, then back to the space centre), `quicksave` (F5, flight, stage, F9) and `editor-part-mods`
  were run on the 16-mod copy with `PERIAPSIS_MODHOST_NATIVE=1`. Mod exception lines (`[modhost-native]` in the log) before this slice's change:
  **0** in every scene except `editor-part-mods` (**9**, all `IndexOutOfRangeException` from DMagic's science modules on the absent-model parts). So the
  "layer gaps behind the exceptions" in the scenes outside the editor were already closed by plans 1631 to 1638; the one group left was goal 2's.
  The copy had no `Ships/` folder (the `hub` picker found no Kerbal X); the install's ships were copied into the harness copy (not the corpus).
- **Absent-model parts (goal 2) [C].** `NativeModuleProvider.AbsentModelFolder` names the first GameData folder a part's MODEL url starts in when that
  folder is missing; `LeftOut` makes the layer skip such a part everywhere it builds one (flight part, editor description, throwaway editor part,
  editor ship) and logs one `Info` line per part: "part X left out of the mod layer: its model is in the absent folder GameData/Y". The part stays in
  the catalogue and the editor (drawn as main's placeholder) with stock behaviour only. Doing it in the layer, not main's catalogue, follows the brief;
  main's side stays as plan 1638's backlog note `part-model-in-absent-mod.md`. [H] The original would not list such a part at all; that is the
  catalogue's decision, not the layer's.
- **The 46 missing members (goal 3) [C: census].** All 46 were the Steam controller bridge's (`KSPSteamCtrlr.dll`). 17 were references into the older
  single engine assembly name `UnityEngine` (debug log, behaviour, coroutine, object, time, wait-for-seconds): the load context now maps that name to
  the core stand-in (`NativeModLoadContext.StandIns`), and the census reads `UnityEngine 17/17`. The other **29 are not real gaps**: the Steam API
  (`Steamworks.*` in the first-pass assembly: controller, game-server utilities, the DLL and pack-size checks) and the game's Steam-only types
  (`SteamManager`, `Versioning.IsSteam`, `CallbackUtil.WaitUntil`, the nav-ball toggle's manoeuvre mode, `GameEvents.OnFlightUIModeChanged`). The bridge
  drives a Steam controller through the Steam client; there is no Steam client in Periapsis, so these stay missing on purpose.
- **The corpus grew during the slice [C].** The owner added mods to the corpus while this slice ran (27 DLLs at the first census, 37 an hour later, 47
  at the end: Kopernicus, KSPTextureLoader, ModularFlightIntegrator, CustomBarnKit, MechJeb2, KerbalEngineer, ClickThroughBlocker, ToolbarControl,
  TriggerTech, WildBlueIndustries and others). The census test's assertions on the UI and asset-bundle assemblies then failed (16 and 15 missing). This
  slice wrote those members (async operation, async and in-memory bundle loads, scroll rect, aspect fitter, raycaster); plan 1641 (slice 27) landed the
  same members first, so on the rebase its versions were kept and this slice's dropped. `RestrictedBinaryFormatTests` pinned the corpus at 27 DLLs; it
  now asserts at least 27 and that the three known rewrites stay. None of the new mods was run here; they are counted, not supported.
- **Persistence (goal 4), partly [C].** `quicksave` with the 16 mods (F5 on the pad, 4 s of flight with a stage, F9): restored UT and position within
  tolerance, **0 mod exception lines** on the reload. A career save with every mod's state compared after save, quit and resume (SCANsat coverage, B9
  subtypes, SystemHeat loops, DBS data, vessel modules) was **not built**: no harness scenario reads those states back from a resumed game yet. Per-mod
  persistence is covered by the layer tests of earlier slices (SCANsat coverage, plan 1631; B9 subtypes, plan 1636).

## Outcome (2026-11-13)
- **Mod exception lines per scene, 16-mod copy, before / after:** hub 0 / 0 (the after run was cut by its 600 s limit
  during the haze shots, on a machine shared with another slice's runs), tracking 0 / 0, map 0 / 0, launch 0 / 0, warp 0 / 0, editor (hangar, assembly
  building, back to the space centre) 0 / 0 (passed both times), quicksave 0 / 0 (passed), editor-part-mods **9 / 0** (passed; 416 parts, 13 missing
  dependency). Scenario results unrelated to mod exceptions: `hub` fails its haze-fraction check at 3,000 m and `tracking` times out waiting for the
  flight from the pad click [P: not run on a copy without mods, so not proven mod-independent].
- **Layer (`ModSetEditorTests`):** 416 parts of the 16 folders through the editor ship, **0 exception lines**, 13 absent-model parts with 13 reason
  lines.
- **Census (corpus as it stood at the end, 47 DLLs):** 47 of 47 load; game refs 18,273 of 21,017; distinct missing 2,555 (all but the 29 Steam lines from
  the DLLs added to the corpus today). On the 27 DLLs of plan 1638: distinct missing **46 to 29**, all Steam.
- **Tests.** Modhost with the corpus **98 of 99** before the rebase (the one failure the pinned
  corpus count, fixed); after the rebase onto plan 1641 the census, binary-format and editor-set classes **8 of 8**. Quick tier (before the rebase):
  ModHost **35 of 35**, Data **1,329 of 1,329**, Sim **6,067 of 6,068** (1 skipped); ModHost line after the rebase below. Builds `--no-incremental`: sln and Godot **0 warnings, 0 errors**.

| DLL | binds whole | runs, 0 exceptions |
|---|---|---|
| 0Harmony | stood in for (prefixes at stand-in patch points only) | n/a |
| HarmonyInstallChecker | yes | yes |
| B9AnimationModules, B9PartSwitch | yes | yes, editor and flight scenes with the 16 mods |
| CC_RemoteTech, KerKonConConExt, MechJebRPM, SCANmechjeb | as slice 22 (their dependency absent) | n/a |
| KSPSteamCtrlr | engine references now bind (17 of 17); Steam API absent (29) | n/a, no Steam client |
| ContractConfigurator | yes | yes |
| DeployableEngines, DynamicBatteryStorage, ModuleManager, NearFuture x4, SCANsat x2, SystemHeat, KerbalActuators | yes | yes, every scene |
| DMagic | yes | **yes, every scene; the 13 absent-model parts left out by the layer (new)** |
| Firespitter, SmokeScreen, NFPropUtils, Restock | yes | yes, every scene |
| RasterPropMonitor | yes | props (plan 1636); screens: plan 1639 |
| Kopernicus, KSPTextureLoader, MechJeb2, KerbalEngineer, ClickThroughBlocker, ToolbarControl, ... (new in the corpus) | counted only | not run |

## Not done (next slice)
- Goal 4's career round trip with each mod's state compared (needs a harness scenario that resumes a career and reads SCANsat, B9, SystemHeat and DBS
  state back).
- The mods added to the corpus on 2026-11-13 (Kopernicus and its loaders, MechJeb2, KerbalEngineer, ClickThroughBlocker, ToolbarControl, TriggerTech,
  WildBlueIndustries' newer DLLs): 2,526 distinct missing members between them; the harness copy has none of them yet.
