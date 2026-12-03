# Plan 1777: TweakScale through the native host, round 10 (the attach nodes, the DLL count, the stacked harness)

Status: partly done. Continues `1775-mod-tweakscale-9.md` (its "Not done (for round 10)" list). Branch `mod-tweakscale-10` (from
`origin/experimental-native-modssupport` at `21f3aea1`). Target `experimental-native-modssupport`, never `main`.

## Goal

Three steps: (1) the attach nodes move with a rescale, and the saved craft keeps them; (2) the DLL-count test counts what is installed; (3) a
harness run (tank at 2.5 in the editor stacked on another tank, save, reload, launch) with pictures.

## Step 1: the attach nodes (done)

Cause, measured (probes in the stand-in's `PartScale` and in TweakScale's scaler, since removed):

- The scaler's node loop runs. `StandardPartScaler.MoveAttachmentNodes` finds each instance node (`top`, `bottom`) among the prefab's nodes
  by id, and `MoveNode` moves it. With the scaler's `part.attachNodes` and `prefab.attachNodes` both holding `top,bottom`, a direct call of
  `MoveNode(node, base, movePart: false, absolute: true)` puts `top` at 2.0 and `bottom` at -1.8 (2.5 against the stock 1.25).
- The move is gated by the editor scene flag. `ScalePart` is called from `StandardPartScaler.DoFirstUpdate` with
  `HighLogic.LoadedSceneIsEditor` as its second argument. True: the absolute move (2x). False: the relative move (factor 1), so the nodes stay
  where the config put them. The throwaway editor part built by `NativeModuleProvider.WithEditorPart` ran with the flag false (no editor scene
  in the tests). Set the flag around the part's modules and the set moves the nodes; the reload from the saved state moves them too.
- A flight does not rescale a loaded part, so a reload in flight takes the nodes back from what the craft kept, as it takes the capacities back
  (plan 1775).

Fix:

- `NativeModuleProvider.WithEditorPart` runs the throwaway part with `HighLogic.LoadedSceneIsEditor` true (restored after).
- `EditorSetField` keeps each stack node's position as an `ATTACHNODE` node (`id`, `pos` = x,y,z) beside the MODULE and RESOURCE nodes.
  `SavedAttachNodeName` is carried by the craft and flight filters (the three places MODULE and RESOURCE were).
- `NativeWorld.AddSavedAttachNodes` puts the saved positions back on the instance's nodes before the modules load (the prefab never takes one).
- `PartDefinition.WithSavedAttachNodes` (data layer) binds a part's kept positions to its definition's stack nodes. `EditorPlacement.BoundTo`
  (the draft's stacking) and `CraftAssembly.BoundDefinition` (the flight) use it. The draft loader keeps `ATTACHNODE` beside `RESOURCE`, and the
  writer writes kept nodes back as read.

Test: `Tank_set_to_2_5_moves_its_attach_nodes_with_it` (install-backed, previously skipped) passes: top and bottom at twice the stock positions
on the set and on the reload. `--filter FullyQualifiedName~TweakScale`: 14 passed, 0 failed, 0 skipped.

## Step 2: the DLL count (done)

`TweakScale_dlls_are_counted_with_their_denominators` counts the DLL files installed under `GameData/TweakScale` (recursively) plus
`GameData/999_Scale_Redist.dll`, and expects the census to hold one row for each. The fixed list of four is kept only for the other tests.

## Step 3: harness (run, failed at the placement)

Scenario `editor-part-mods -mods-tweakscale-stack` (`godot/Scripts/Harness/Editor/EditorCheck.TweakScale.cs`, `AddTweakScaleStackScript`):
a stock fuel tank set to `PERIAPSIS_TWEAKSCALE_VALUE` (default 2.5) is the root, a stock fuel tank is placed under its new bottom node
(the child's top at the root's bottom, as the snap does), then the craft is saved, loaded and launched. It writes the stack gap, the root's
bound node positions, the masses and the saved `ATTACHNODE` lines to the JSON, and the pictures `editor-tweakscale-stack-*.png`.

Runs 1 to 3 never reached the scenario. Run 1 hung for 8 minutes with no output. Its cause (run 4, stderr): `-content-settings` takes a
settings FILE; the runs gave a folder, and `ContentRootSettingsStore.Save` threw `UnauthorizedAccessException` in `EditorCheck.Create`, which
stopped the script before any checkpoint. Run 2 had the same argument; run 3 also failed before the scenario for the same reason. Run 3 also
found the project's C# assembly missing from `godot/.godot/mono/temp/bin/Debug` (the editor loads it there; `dotnet build -o` elsewhere does
not fill it), fixed by building the head with `-o godot/.godot/mono/temp/bin/Debug`.

Run 4 (`--max-fps 30`, `-content-settings` a file, the root set to 2.5): the scenario ran to the end and FAILED with two assertions:
- the root's slider reads `Scale: 2.5` and its mass is 2 t (the 2.5 tank, as in plan 1761);
- the root's kept state holds `MODULE:TweakScale currentScale=2.5`, the two RESOURCE nodes and two `ATTACHNODE` nodes (the saved positions);
- the child placement did not commit: `the child must be placed under the root, entries=1`. The same snap convention (child top on the
  parent's bottom node, `Place`) works for the mk1 pod, the tank and the engine in the build checks, so the cause is open: the candidate
  text was not recorded (`Place` only logs the hover to `_log`), and the next step is to read that text with a checkHover. A
  `NodeWorld` index error followed (step 15) because no child existed.

So: no stack gap, no pictures, no reload or launch numbers yet. The stack-node save and the node move are shown only by the test.

## Numbers

- TweakScale native tests (`--filter FullyQualifiedName~TweakScale`, install copy): 14 passed, 0 failed.
- `Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
- `godot/Periapsis.Godot.csproj` build: 0 warnings, 0 errors.

## Outcome

Steps 1 and 2 done: a rescaled stock tank's stack nodes move with the scale on the editor's set and on the reload, the saved craft keeps them
(`ATTACHNODE`), the draft stacks parts on the moved nodes (`BoundTo`, not yet seen in a placement), and the DLL count follows the install.
Step 3 not done: the scenario runs to the 2.5 set and the saved nodes, then the child placement does not commit (open, see above). The harness
retry was made once more after the two harness-setup faults were fixed; no pictures, no stack gap, no launch mass.
