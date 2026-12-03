# Plan 1804: TweakScale on placed parts (grab keeps the size, a rescale keeps the attach node, Shift frees the slider, the hub return)

Status: done on branch `mod-ts-attached`, squashed into `experimental-native-modssupport`. Continues `1803-mod-ts-allmods.md`.
Target `experimental-native-modssupport`, never `main`.

## Problem (owner, real play, all mods)

1. Grabbing a TweakScaled part shows it at its stock size while it is held (and maybe after placing). The drawn size, mass, fuel and nodes must follow
   the part through grab, move, place, re-attach, undo and copy.
2. Upscaling an attached part grows it around its own origin, so its attach nodes push into the parent. In the original, the node it is attached by stays
   fixed, the part moves outward, and its children move to their new nodes. Generic: any mod that moves attach nodes at runtime.
3. The Scale slider should snap to the stock sizes (the scale control's stops, from TweakScale's intervals), and holding Shift while dragging is free.
4. Going from the editor (with a scaled part) back to the space centre gave an error: TweakScale's "Houston" dialog, "The Assembly Scale.PartDB.19x is
   already loaded".

## Causes (measured or read)

1. The held and ghost models were built by name only. `EditorScene.SetGhost` called `EditorPartModels.Instance(part, ...)` without the module size
   (`sizeRatio`), and the ghost reuse check ignored size. The picked-up branch and its symmetry copies had the same gap. The draft entry kept the size
   (`KeptModules`), so placed parts were drawn right; only the held and ghost copies were not.
2. Nothing re-placed a part after its attach nodes moved. `PartWindowModel.ApplyEditor` set the kept nodes and the mass, and left the pose, so the part
   grew around its origin and its children stayed where they were.
3. The window's slider had a power-of-ten step (`SliderStep`) and no stops; the stops existed only in the provider (`SnapSlider`, applied on the set).
4. Once-only addons (`KSPAddon(once = true)`) were kept per scene (`_onceByScene`): an addon whose startup covers the editor and the space centre started
   again on the editor-to-hub change, and TweakScale's watch dog found its PartDB assembly already loaded. The original keeps the once set for the
   session. The dialog itself was NOT seen in the harness (see Outcome).
5. Found while measuring item 2: each further set of a DLL field kept the old `RESOURCE` and `ATTACHNODE` nodes and appended the provider's rewritten
   copies (`ExternalModules.SetEditorField`), so the kept nodes doubled per set (a tank's capacities would double on reload).

## Changes

- `sim/Craft/EditorAssemblyDraft.Rescale.cs` (new): `FollowNodeChange(entryId, before, after)`. The entry's own attach node (its `ChildNodeKey`) keeps
  its world point; the rotation stays. Each child attached to a node of this part translates with that node's world move (`TranslateSubtree`). A root
  keeps its pose; its children still follow. Reads node positions only.
- `sim/Presentation/PartWindowModel.Editor.cs`: after the kept nodes and the mass are set, `FollowNodeChange` runs with the part bound before and after
  (`EditorPlacement.BoundTo`). A Shift-marked slider id (`@free`) sets the free scope for the provider.
- `sim/World/ExternalModules.cs`: `ExternalField.Stops` and `PartWindowSliderRow.Stops` (optional, last); `FreeSliderSuffix`, `FreeSliderScope`
  (a scoped static; the provider reads it), `NearestStop`; `SetEditorField` drops the kept `RESOURCE`/`ATTACHNODE` nodes the saved list replaces (cause 5).
- `modhost/Runtime/NativeModuleProvider.cs`: `StopsOf(UI_ScaleEdit)` on the float range sliders; `SnapSlider(range, value, free)` keeps a free value
  clamped only; the editor set passes `ExternalModules.FreeSlider`. Scene addons: one process-wide `once` set (`_once`), and a `once` addon's game
  object is kept across scenes (`UnityEngine.Object.DontDestroyOnLoad`).
- `sim/Presentation/PartWindowModel.cs`: the slider row carries its stops.
- `godot/Scripts/Editor/EditorScene.cs`: `SetGhost` and `SetGhostRigid` take per-part sizes; a ghost is drawn with `Instance(..., sizeRatio)` and is
  reused only at the same size (meta `size`); `SizeRatioOf` is public.
- `godot/Scripts/Editor/EditorPlacementController.cs`: `ShowGhost` builds the size list (the picked-up root's `HandSize`, each branch entry's size, each
  symmetry copy at the root's size); `AppendBranch` takes it.
- `godot/Scripts/Ui/PartWindow.cs`: a slider with stops has continuous steps; its handler snaps to the nearest stop unless Shift is held (then the id
  carries `@free` and the value is kept). The refresh keeps the same rule.
- Harness: `editor-part-mods -mods-tweakscale-attach` (`godot/Scripts/Harness/Editor/EditorCheck.TweakScale.cs`, `AddTweakScaleAttachScript`): pod
  root, two fuel tanks stacked through the draft API, slider to 2.3 with Shift held (free), released and set to 2.3 (snap to 2.5), gaps before and
  after, a grab (`PickOff`) with the held model's scale, a cancel, and a Return to the space centre. `EditorCheck.cs` `NodeWorld` now reads the node
  as the entry's kept nodes bind it (it read the stock node, which is wrong for any rescaled part).

## Outcome

Build: `godot/Periapsis.Godot.csproj` 0 warnings, 0 errors (with the harness output folder `godot/.godot/mono/temp/bin/Debug`).
Quick tier (`--filter "Tier!=Install&Tier!=Slow"`): three `Passed!` lines: ModHost native 113 of 113, Data 1326 of 1326, Sim 6187 of 6188 (1 skipped,
not this plan's). 0 failed, 0 build warnings.

Harness run (`-mods-tweakscale-attach`, all of TweakScale, `PERIAPSIS_TWEAKSCALE_VALUE` 2.5, final build; run folder deleted, pictures in
`C:\tmp\tsat-shots`):

- Stack before the set: pod bottom to tank top gap 0, tank bottom to tank 2 top gap 0.
- Set to 2.5 (item 2): pod to tank gap 5.6e-17 (was 0.98 before the fix), tank to tank gap 0 (was 0.91). The tank's pose moved from -1.387 to
  -2.368 (its attach node stays at -0.405), its bound top node reads 1.963 (was 0.982), and the tank below moved to its new node (top -4.193).
  Tank mass 2.000 t.
- Held (item 1): the grabbed tank with its branch is drawn at ratio 2.0 (the same as its placed model); after Cancel the placed model is still 2.0 and the kept
  nodes hold one `MODULE:2.5`, one pair of `RESOURCE` and one pair of `ATTACHNODE` (cause 5 fixed). Placing from the hand through the UI was not
  driven (the harness cancels the grab); the placed model follows the draft entry, which keeps the size.
- Shift (item 3): with Shift held the value 2.3 is kept (window reads 2.3); released, a value of 2.3 snaps to 2.5. The free value also reaches the sim
  (`MODULE:2.3` in the kept nodes on that run, `Scale: 2.3`).
- Item 4: the harness returned to the space centre (Return) with a scaled part; `HubActive` true, the picture shows the Space Centre with no dialog.
  The harness log has no "already loaded" line and no TweakScale dialog, both with the per-scene set and with the fix. The dialog was NOT reproduced
  here, so the fix is by reading the cause (cause 4), not by a before/after run. The owner's check is the confirmation.

Pictures (`C:\tmp\tsat-shots`):
- `editor-attach-rescaled.png`: the stack after the set, 3 parts, 3.050 t dry, the FL-T400 tooltip open over the stack. The tank is drawn wider than the
  pod and the stack reaches up to the pod's base; the windows cover most of the view.
- `editor-attach-held.png`: the grabbed tank in hand, drawn translucent at the wider size, status "In hand: fuelTank. Free: not attached".
- `editor-attach-before.png`: taken too early (it shows a "Cleared." toast and "1 part"); it does not show the stack. Not a reliable before picture.
- `editor-attach-hub.png`: the Space Centre after Return, no dialog.

Not measured: the held model's size before the fix (the unfixed build was not run in the grab path); the pre-fix hub dialog.
