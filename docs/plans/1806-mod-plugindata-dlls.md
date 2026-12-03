# Plan 1806: mod PluginData DLLs and the placed scaled part (hand attach)

Status: done on branch `mod-plugindata-dlls`, squashed into `experimental-native-modssupport`. Continues `1804-mod-ts-attached.md`.
Target `experimental-native-modssupport`, never `main`.

## Problem (owner, all mods)

1. TweakScale's dialog "Missing Class: The Assembly Scale.PartDB.19x is already loaded!" still shows, with all mods on, when the editor's
   scaled part goes back to the space centre. The owner's log also has "[modhost-native] The Assembly TweakScalerFSBuoyancyIntegrator is already
   loaded!" and "KSPBurst.zRetooled.dll: FileLoadException ... Assembly with same name is already loaded".
2. A scaled part placed from the hand onto a node (attach/snap) jumps back to stock size. Scaling while already attached works.

## Causes (measured or read)

1. The native host's DLL scan (`NativeModLoader.PluginDlls`) listed every `.dll` under a mod folder, including the DLLs under `PluginData` folders
   (9 of them in the all-mods copy: `TweakScale/Plugins/PluginData/Scale.PartDB.13x|14x|15x|19x.dll`, `Scale_Sanitizer.dll`,
   `TweakScaleCompanion/FS/Plugins/PluginData/TweakScalerFSBuoyancyIntegrator.dll`, and three more). Each was loaded into the host's shared context and
   registered in `AssemblyLoader.loadedAssemblies`. TweakScale's own loader (KSPe) finds its version DLL already listed and refuses it. The original's
   loader does not load a DLL under `PluginData`; the mod loads it itself.
2. `KSPBurst.dll` and `KSPBurst.zRetooled.dll` both carry the assembly name `KSPBurst`, version 1.7.4.11. A shared context takes one name once, so the
   second throws `FileLoadException`; nothing deduplicated them.
3. The hand path (`EditorPlacementController.Hover`, `EditorPlacement.CommitCore`) mated the held part by its stock definition, so it snapped to stock nodes,
   and the new entry was created without the picked-up entry's `KeptModules` (the TweakScale scale): `SizeRatioOf` read 1.0 and the part was drawn, weighed
   and mated at stock size. Attached parts already work because `FollowNodeChange` and `BoundTo` read the kept nodes.

## Changes

- `modhost/Runtime/NativeModLoader.cs`: `PluginDlls` lists the plugin DLLs and skips any with a `PluginData` path segment below its folder
  (`IsInPluginData`, any case, any depth); `PluginDataDlls` lists those. `Load` loads the `PluginData` DLLs into the same context and registers their
  part modules and addons (`HiddenAssemblies`), but `Assemblies` (the list the game shows as loaded, `AssemblyLoader.loadedAssemblies`) does not contain
  them. `SameNameDuplicates` returns each DLL whose assembly name an earlier DLL of the list already has (the first in path order loads); `Load` reports
  each such DLL once as a failure ("not loaded: an assembly named X is already loaded from Y") and does not load it.
- Why `PluginData` DLLs are loaded but not listed (a correction to the first version of this plan, which left them out of the load altogether): the
  part module `ModuleTweakScale` is defined in the version DLL `Scale.PartDB.19x.dll`, under `PluginData`. Without it the host found no module for the
  scaled tank (the window had no TweakScale field, the craft's `MODULE` had nothing to run). Measured: with the DLLs skipped entirely, the editor showed
  no slider at all for the fuel tank. So the host registers them and hides them from the game's list.
- `modhost/Tests/PluginDataDllsTests.cs` (new): `IsInPluginData` cases, the scan over a fixture folder (no `PluginData` DLL listed), duplicate detection
  on two copies of the host assembly (same name), and a non-assembly file is no duplicate.
- `sim/Craft/EditorPlacement.cs`: the held part's `KeptModules` go to the new root entry (`CommitCore`), to each re-attached descendant
  (`CommitSubtreeOnto`) and to each symmetry copy (`CommitSymmetryCopies`). Their mass and nodes then follow from the kept scale.
- `godot/Scripts/Editor/EditorPlacementController.cs` `Hover`: a picked-up part mates by its bound definition (`EditorPlacement.BoundTo` of the
  picked-up entry), so the snap uses the scaled node positions; a catalogue part still uses its stock nodes.
- `tests/Periapsis.Sim.Tests/EditorPlacementTests.cs`: `Commit_of_a_picked_up_part_keeps_its_kept_module_nodes_on_the_new_entry`.
- Harness: `editor-part-mods -mods-tweakscale-hand` (`EditorCheck.TweakScale.cs` `AddTweakScaleHandAttachScript`, flag in `EditorCheck.PartMods.cs`):
  a loose fuel tank is scaled to 2.5 in its window, picked up, clicked onto the mk1 pod's bottom node by its scaled node, then the editor returns to the
  space centre. Pictures `editor-hand-*.png`, numbers `harness-tweakscale-hand-checkpoint.json`.

## Outcome

Measured with the owner's all-mods set (the 51 mod folders of `C:\tmp\pdata-modtest`, passed to `-mods` as one comma-separated list; a space-separated
list loads only its first folder, which is how runs 1 to 4 loaded nothing but Click Through Blocker and proved nothing).

- **Hand attach at scale 2.5** (`editor-part-mods -mods-tweakscale-hand`, run 7, `harness-tweakscale-hand-checkpoint.json`): a loose fuel tank (parked
  beside the mk1 pod) set to 2.5 in its window: the slider reads "Scale: 2.5", the mass is 2 t, the kept `MODULE` carries `currentScale` 2.5. Picked up
  into the hand (the held model is drawn at size 2), hovered (the hover reads "Attach node_stack_top to mk1pod_v2 node_stack_bottom") and clicked: the
  tank is attached (`attached` true, 2 entries), drawn at size 2, mass 2 t, the kept module still 2.5, and the pod's bottom node and the tank's top node
  are 5.6e-17 apart (the nodes meet). The saved craft holds the tank at `pos` y -2.368 with the scaled `ATTACHNODE pos` y 1.96345 and `RESOURCE`
  amounts 1440 and 1760 (the figures the owner gave). The stock-size drop the owner saw is not reproduced here: runs 1 to 4 loaded no TweakScale (the
  list note above), so this run is the only measurement with the module on; the fix is the carried `KeptModules` and the bound hover, read from the code.
- **Hub return** after that attach: `hubActive` true, the run's log has no TweakScale dialog ("Missing Class ... already loaded" is gone), and the
  `KSPBurst.zRetooled.dll` second copy is reported once ("not loaded: an assembly named KSPBurst is already loaded from KSPBurst.dll").
- **Not fixed, measured:** the TweakScaleCompanion warning "[modhost-native] The Assembly TweakScalerFSBuoyancyIntegrator is already loaded!" still
  prints once in the hub run. The message is the companion's own check, not in this repo's source. Its DLL is under `PluginData` and is now loaded by the
  host (hidden from the game's list), so the companion's check still finds it (probably through the app domain, which lists every load context). It is a
  warning, not a dialog. Next step: find the check in the companion and see what it reads.
- **Census (brief's item, changed):** the host does load the `PluginData` DLLs (registered, not listed as loaded): 9 in the all-mods copy, and the
  `PluginDataDllsTests` fixture pins the scan. The brief's "none under PluginData" would remove the part modules (measured above).
- **Tests:** `Periapsis.ModHost.Native.Tests` `PluginDataDllsTests` 9 of 9 pass (scan, `PluginDataDlls`, duplicate detection on two copies of the host
  assembly, a non-assembly is no duplicate). `EditorPlacementTests.Commit_of_a_picked_up_part_keeps_its_kept_module_nodes_on_the_new_entry` passes.
- **Harness finding:** the Click Through Blocker mod shows its "Focus Setting" dialog once per run, and it takes the editor clicks. The hand script
  clicks its Cancel button first (harness only). Without that, a click on the attach point lands on the dialog and nothing is placed.
- **Build:** `godot/Periapsis.Godot.csproj` builds with 0 warnings and 0 errors.
- Pictures: `C:\tmp\pdata-shots\editor-hand-attached.png` (the two-part craft after the attach: 2 parts, dry 2.800 t, vessel 3,090 kg, the FL-T400
  hover panel open on the right; the tank is not framed closely), `editor-hand-held.png` (the picked-up tank), `editor-hand-hover.png` (the hover
  before the click, with the dialog closed), `editor-hand-hub.png` (the space centre after the return).
