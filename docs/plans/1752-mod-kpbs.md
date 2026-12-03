# 1752: Kerbal Planetary Base Systems (KPBS) through the native mod layer

**Status:** partly done on branch `mod-kpbs` (uncommitted until the owner asks). Lands on `experimental-native-modssupport` only, never `main`.
**Task doc:** `1752-mod-kpbs-task.md`. **Builds on:** plans 1610 to 1728 (native DLL host, ADR-020) and 1620 (load census).

## Goal
Install KPBS 1.6.16 from its official release, make its parts load and work through the native host, and record what does and does not work.

## Test copy
A copy of the reference install at `C:\tmp\mod-kpbs-install` (not a junction), with:

| Mod | Version | Source | Size | SHA-256 (CKAN) |
|---|---|---|---|---|
| Kerbal Planetary Base Systems (`PlanetaryBaseInc`) | 1.6.16 | GitHub `Nils277/KerbalPlanetaryBaseSystems` release 1.6.16 | 38,004,420 B | 0799A3C5...CD058 |
| ModuleManager (`ModuleManager`) | 4.2.3 | ksp.sarbian.com Jenkins 163 | 63,073 B | 9109BCED...245D3 |
| CommunityCategoryKit (`CommunityCategoryKit`) | 112.0.1 (CCK 5.2.0 in the zip) | GitHub UmbraSpaceIndustries | 124,455 B | 6002517E...65796 |
| CommunityResourcePack (`CommunityResourcePack`) | 112.0.1 (CRP 1.4.2 in the zip) | GitHub UmbraSpaceIndustries | 36,328 B | E6C26413...2ED |

The KPBS archive bundles CCK and CRP; its `GameData` was copied once, ModuleManager added beside it. KSP 1.12.5 (build 03190). All four archives matched their CKAN hashes.

Enabling: a harness run takes `-mods ModuleManager,CommunityCategoryKit,CommunityResourcePack,PlanetaryBaseInc` (the mods menu's enabled set, plan 1746; without it the 143 KPBS parts are read but never reach the part catalogue) and `PERIAPSIS_MODHOST_NATIVE=1 PERIAPSIS_MODHOST_NATIVE_MODS=PlanetaryBaseInc` (the folders whose DLLs the native host runs; the default is `DMagicOrbitalScience` only).

## Findings
1. **The plugin loads whole after stand-ins.** `PlanetarySurfaceStructures.dll`: 21 types, 0 type failures, 159 methods of which 23 were blocked at the start by 26 stand-in members. Added (plan 1752): `Part.Highlight`, `Part.highlightColor`, `Part.CheckTransferDialog`, `GameEvents.onGUIEditorToolbarReady` and `onPartActionUIDismiss`, `PartCategorizer` with its `Category`, `PartCategorizerButton` and `RUI.Icons.Selectable.Icon` (the editor filter is kept as data, no button), `SaveUpgradePipeline.NodeUtil` and `UpgradeModule`, `UpgradeScript.TargetVersion`. After this: 0 blocked methods, 0 missing members (`KpbsFromDllTests`, Install tier).
2. **Editor and launch (harness, `editor-part-mods -mods-part-sweep`, run2):** all 8 test parts found (Habitat MK2, Greenhouse, Fuel-cell tank, Nuclear reactor, landing leg, airlock, corridor, garage decoupler); a 9-part craft launched with 0 exceptions; the sweep passed. The Habitat MK2 window opens with 11 buttons. DLL controls present on 3 of the 8 parts.
3. **Outcome, "no part info" and "no external module" (plan 1752, run4):** one cause for both. The sweep's first Go EVA press (the Habitat's crew) makes the person the controlled vessel, which `World.MoveToFront` puts at index 0 and moves the craft to a later index (`DemoFreePlaySession.Eva.cs`). The sweep looked every part up at index 0, so the other seven reported "no part info", and the Habitat's own toggle (and its Science run) was sent to the person, hence "no external module". The session's `HostOf` and `GetPartInfo` are correct for the index they are given. Fix: `DemoFreePlaySession.VesselIndexOfPart` finds a part's vessel now, and the sweep reads each part through it (`PartSweepVessel`). Test: `Airlock362Tests.A_part_is_found_at_its_new_vessel_index_after_a_crew_member_goes_outside`. Run4 (same mod set, `-mods-part-list` of the 8 KPBS parts): all 8 windows open, `launchedParts` 9, 0 exceptions at launch, the Habitat's `External:0:e:toggleAnimation` answers "Status: Deploying..". The other crew's Go EVA presses are refused "actions only on controlled vessel", which is the rule.
4. **Open after the fix (recorded in `docs/plans/known-bugs.md`):** ModuleKPBSConverter is not supported and stays inert (the Fuel-cell tank, 1 part; ModuleKPBSCorridorNodes, 4 parts); the landing leg (`KKAOSS_Landing_Leg_g`, `wheelType = LEG`) has no "Toggle gear" in its window.
5. **Not verified:** the leg's deploy animation, the airlock's (it has no deploy module in its config), mesh and texture switches (no B9 part switch on the sweep craft), converters, a powered base on the pad, science and habitation numbers in flight.
6. **Screenshots (run4, `C:/tmp/mod-kpbs-run4/out/`):** `partsweep-flight.png` is the craft landed on the launch pad with the K&K Garage Decoupler's window open (Stage decoupler, Decouple here and Crossfeed greyed out, Temp 288 K of 1500 K); `partsweep-editor.png` is the Vehicle Assembly Building with the staging list showing the decoupler in stage 0 and the Bigfoot landing leg unstaged, while the part counter reads "1 part" (not reconciled).

## Changes
- `modhost/Stubs/Assembly-CSharp/`: `AlarmsAndToolbars.cs` (Part highlight, transfer dialog; two GameEvents), `GameUi.cs` (PartCategorizer, Icon), `PatchTargets.cs` (save-upgrade helpers, `TargetVersion`).
- `modhost/Tests/KpbsFromDllTests.cs` (census test, skipped without `PERIAPSIS_MOD_CORPUS` naming a copy with `GameData/PlanetaryBaseInc`).
- `sim/Docs/ModCompatibilityNotes.cs`: rows for PlanetaryBaseInc (Works with gaps), CommunityCategoryKit and ModuleManager (Not loaded).
- `docs/plans/known-bugs.md`: the open part-info item.

## Not done
- `docs/43` table not regenerated: `tools/modding-doc.ps1 -Mods` writes the whole table from a full copy of the mod set; this copy holds only KPBS and its three dependencies, so a regeneration would drop every other row. The new rows must be regenerated from a full copy.
- The engine: no MSVC toolset on this machine; the double-precision editor was built with llvm-mingw (the owner's build was used for the harness as the lead directed).
