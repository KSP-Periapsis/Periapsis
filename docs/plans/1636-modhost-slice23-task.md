# 1636 task: modhost slice 23

Plan: `1636-modhost-slice23.md`. Branch `1636-modhost-slice23` from `origin/experimental-native-modssupport`.

## Steps
- [x] Contract Configurator loader: the planetary-system addons get Start before the system-ready event (`EngineRuntime.StartNow`); the loading screen's
      main-menu frames run their coroutines only (`EngineRuntime.AdvanceRoutinesOf`, the scene reading as the main menu) in `NativeModuleProvider.EnterScene`.
- [x] Database values that are a whole localisation tag are handed out translated (`NativeWorld.Localized`, on `DatabaseConfigs` and `DatabaseNode`).
- [x] Bodies with ground have a flat terrain system outside a flight (`NativeWorld.EnsureTerrain`; `ExternalBody.HasSurface`, null = every body but the root).
- [x] Progress tree per body (`ProgressTracking.PeriapsisSetBodies`, `GetBodyTree`); one `ProgressNode` type (the achievements-namespace copy removed);
      host marks reached nodes (`NativeModuleProvider.SupplyProgress`); funds and reputation keepers in a game scene (`SupplyCareer`).
- [x] Harmony prefixes run at stand-in patch points (`Harmony.PeriapsisRunPrefixes`, `GameHooks.RunPrefixes`; `Contract.Generate` is the one point);
      method-level patch attributes merged; the record keeps the resolved target and patch method.
- [x] `ContractParameter.ID` public setter; localiser placeholders with modifiers (`<<C:1>>`).
- [x] Mission control screen: sorting group with the display-mode toggles (text, background, checkmark children), list item children (difficulty
      with three states and an image, `Text` title, logo), item image and layout element, rect transforms on the texts.
- [x] Test `ContractConfiguratorTests`: 6 contract types, 6 contracts offered with titles naming the body, 0 exceptions.
- [x] Internal spaces: `NativeModuleProvider.BuildInternalSpace` (INTERNAL node, its model, every PROP with its model and modules).
- [x] `GameDatabase` derives from `LoadingSystem` (type-safety crash in RasterPropMonitor's vessel computer); `GetModel` hands out the model's root object;
      bundle shaders by name; vector, quaternion and colour config fields; the manoeuvre node prefab.
- [x] Test `RasterPropMonitorTests`: B9 M27 cockpit, 77 props, 261 modules, 8 screens with a 640 x 640 render texture, 0 exceptions.
- [x] Harness check: `editor-part-mods -mods-dll-slider` reports `doubledModuleKeys` and fails on any.
- [x] Backlog (main's code): `backlog/modset-round-trip-flake.md`.
- [ ] RasterPropMonitor screen output (text or pixels) and drawing it in the head (see the plan's Not done).
