# 1644 task: modhost slice 30

Plan: `1644-modhost-slice30.md`. Branch `1644-modhost-slice30` from `origin/experimental-native-modssupport`.

## Steps
- [x] Accepting a mod's offered contract: `IExternalModuleProvider.AcceptContract(id)`, `ActiveContracts()` (`ExternalActiveContract`,
      `ExternalContractParameter`), `ExternalOfferedContract.Id`. Stand-in lifecycle (`ContractLifecycle.cs`): accept registers the parameter tree, fires
      the accepted event, the contract joins the system's list; active contracts are updated every scene and flight frame; a parameter's state change
      reaches its parent; active contracts are saved and restored with their parameter trees (scenario node `PeriapsisModContracts`).
- [x] Our mission control lists the mods' offers (Available tab, an Accept button each) and active mod contracts with their parameters (Active tab)
      (`MissionControlWindow.ModContracts.cs`).
- [x] Test `ContractConfiguratorTests`: accept, tracked, not offered any more, saved, restored in the next scene with the same parameters, 0 exceptions.
- [x] Test `ModSetRoundTripTests`: the 16 mods, career offers, one accepted, a flight with SCANsat scanning, a B9 subtype switched, a SystemHeat sink,
      DBS vessel data; saved module states and scenarios read back by a second provider into a new flight; each compared, 0 exceptions.
- [x] Harness `editor-part-mods -mods-career -mods-roundtrip play|resume` (two launches sharing `-saves`): accept in our mission control, scene change
      saves, quit; the resume run finds the contract active with the same parameters.
- [x] Hub and tracking scenarios on the reference install (no mods) and on the 16-mod copy (see plan for the verdict).
- [x] RasterPropMonitor: the vessel computer's null reference (the current body), the 60-frame first update, the head's `EnterIva` through the
      interface (`IvaView`), a software raster for render textures (`SoftRaster`: clear, meshes in the pixel matrix). First frame drawn; content blank.
- [ ] RasterPropMonitor screen content and drawing it in the IVA view (see plan's Not done).
- [x] Full check on the rebased branch: quick tier three lines, modhost with the corpus.
