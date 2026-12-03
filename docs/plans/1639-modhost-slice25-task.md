# 1639 task: modhost slice 25

Plan: `1639-modhost-slice25.md`. Branch `1639-modhost-slice25` from `origin/experimental-native-modssupport`.

## Steps
- [x] `IExternalModuleProvider.SupplyCareer(ExternalCareer)` and `OfferedContracts()`; `ExternalCareer.FromMilestones` maps our milestone keys to
      progress-tree nodes; `ExternalOfferedContract`.
- [x] `NativeModuleProvider`: the game mode, funds, reputation and science reach the stand-ins; new world firsts are marked once and announced
      (`GameEvents.OnProgressReached`); offered contracts are read from the contract system and from every contract a mod still holds offered
      (`Contract.PeriapsisMade`, weak).
- [x] `ContractSystem` is a scenario module (engine object): Contract Configurator's null check on it was not type-safe (0 or 6 current contracts at
      random, 301 offers in some runs).
- [x] Head: `ExternalSceneHost.CareerSource` (supplied when a scene starts and on change, checked twice a second), the space centre's layer lists the
      offered contracts (`ModContracts` panel, one new text key in seven languages); `Boot.CareerForMods`.
- [x] Harness `editor-part-mods -mods-career` (a career game; first tier locked, orbit reached, contracts listed; `hub-mod-contracts.png`).
- [x] Test `ContractConfiguratorTests`: nothing offered before the orbit, the head's career path unlocks it, offers = the pre-loader's, 0 exceptions.
- [x] `NativeLoadCensus.MembersUsed` (the whole token walk of a method, strings included) for locating what steers a mod.
- [x] RasterPropMonitor: the patcher's instance post-load (`ModuleManagerPostLoad` on a live addon, a returned routine started); a part's crossfeed set
      (`Vessel.PeriapsisJoinCrossfeed`); an unmirrored vessel's resource totals from its parts; `NativeModuleProvider.EnterIva`
      (`CameraManager.PeriapsisSetIva`). Test: 183 system resources known, user in pod, 0 exceptions.
- [ ] RasterPropMonitor first frame, screen recording, drawing it in the head's IVA view (see the plan's Not done).
