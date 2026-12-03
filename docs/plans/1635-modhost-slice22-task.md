# 1635 task: modhost slice 22

Plan: `1635-modhost-slice22.md`. Branch `1635-modhost-slice22` from `origin/experimental-native-modssupport`.

## Steps
- [x] SystemHeat: `PartResourceDefinition._resourceTransferMode` (private field the fuel container sets by reflection). Test: `SystemHeatFromDllTests` asserts 0.
- [x] Firespitter: a lit part becomes active (`Part.force_activate` beside `OnActive`), so `OnUpdate` runs. Test: `FirespitterFromDllTests` asserts
      `requestedThrottle > 0.5`.
- [x] B9: `Subtype_switch_on_a_part_with_several_switchers_saves_each_once` (kept module node carries `currentSubtype` once).
- [x] Census: `NativeLoadCensus.OverrideFaults` / `LastOverrideFaults` (`OVERRIDE` lines, kinds `load:` and `dispatch:`); loads DLLs through
      `LoadMod` (framework redirects included); `MemberBefore` names type tokens. `BaseConverter.FixedUpdate`/`StartResourceConverter`/`GetHeatThrottle`
      and `Contract.MissionControlTextRich` made virtual from its findings.
- [x] Contract Configurator binding: `Stubs/Assembly-CSharp/MissionControl.cs` (new), Unity additions (`ContractUiValues.cs`, `Clipping.cs`,
      `ColliderBounds.cs`, sibling order), `Mathf.Epsilon` a field (Restock), `GameParameters.ParameterTypes` a field, `BaseField.originalValue`.
- [x] Framework shims: `Stubs/FrameworkShims` (new, `System.AppDomain` with `DefineDynamicAssembly`), forwarded from `Assembly-CSharp`
      (`ShimForwards.cs`), redirected by `ModAssemblyRewriter`, resolved by `NativeModLoadContext`.
- [x] Harmony: `Stubs/0Harmony` (new) records patches, applies none; the corpus `0Harmony.dll` is not loaded (a stand-in answers the name).
- [x] Loader: plugins with a missing mod dependency are held back (`NativeModLoader.MissingDependencies`); the game assembly is listed first in
      `AssemblyLoader.loadedAssemblies`.
- [x] Contract system: PSystemSpawn addons and `OnPSystemReady`, `NativeModuleProvider.OfferContracts`/`OpenMissionControl`,
      `ContractSystem.PeriapsisOffer`, `AgentList` from AGENT nodes. Test: `ContractConfiguratorTests`.
- [ ] RasterPropMonitor IVA scene (not started this slice).
